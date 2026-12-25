"""Plan, verify and announce a repository's NuGet contracts preview."""

import hashlib
import json
import os
import re
import subprocess
import sys
from pathlib import Path
from typing import NamedTuple
from xml.etree import ElementTree

from contract_versions import MANUAL, OWNER, PR, PRODUCERS, Registry, inspect_package

FEED = f"https://nuget.pkg.github.com/{OWNER}/index.json"
TAG = "contracts-preview-v"
MARKER = "<!-- lantern-contracts-preview -->"


class Plan(NamedTuple):
    version: str
    digest: str
    # A commit means the registry already contains a matching package.
    published: str = ""


def project_for(repository):
    for package, repo in PRODUCERS.items():
        if repository == f"{OWNER}/{repo}":
            return package
    raise ValueError("Unexpected repository")


def git(*args):
    return subprocess.check_output(["git", *args])


def fingerprint(project, revision):
    # Object IDs and paths include deletions and renames, independent of commit
    # metadata. Ignore README, workflow edits and untracked build outputs.
    entries = git("ls-tree", "-rz", revision, "--", project).split(b"\0")
    extensions = (b".proto", b".cs", b".csproj", b".props", b".targets")
    sources = [entry for entry in entries if entry.lower().endswith(extensions)]
    return hashlib.sha256(b"\0".join(sources)).hexdigest()


def verify(package, project, commit=None, digest=None):
    if commit and package.commit != commit:
        raise ValueError("Unexpected package source commit")
    if digest and package.release_notes != "sources-sha256:" + digest:
        raise ValueError("Unexpected source fingerprint")
    protos = Path(project, "Protos").glob("*.proto")
    if package.sources != {"proto/" + path.name: path.read_bytes() for path in protos}:
        raise ValueError("Wrong Protobuf sources")


def manual_preview(registry, project, head, digest):
    # A tag alone proves no upload. Verify the actual package against its
    # original commit, not the later revision that introduced this workflow.
    tags = git("tag", "--merged", head, "--sort=-version:refname", "-l", TAG + "*-*")
    for ref in tags.decode().splitlines():
        version = ref.removeprefix(TAG)
        if not MANUAL.fullmatch(version) or version not in registry.versions(project):
            continue
        ref = "refs/tags/" + ref
        if fingerprint(project, ref) == digest:
            commit = git("rev-parse", ref + "^{commit}").decode().strip()
            verify(registry.package(project, version), project, commit)
            return Plan(version, digest, commit)
    return None


def plan(registry, project, head, pr, run, tag):
    digest = fingerprint(project, head)
    if not pr:
        version = tag.removeprefix(TAG)
        if not tag.startswith(TAG) or not MANUAL.fullmatch(version):
            raise ValueError("Invalid manual preview tag or reserved PR version")
        if version in registry.versions(project):
            verify(registry.package(project, version), project, head)
            return Plan(version, digest, head)
        return Plan(version, digest)

    base = pr["base"]["sha"]
    ancestor = git("merge-base", base, head).decode().strip()
    if digest == fingerprint(project, ancestor):
        return None

    xml = git("show", f"{base}:{project}/{project}.csproj")
    stable = ElementTree.fromstring(xml).findtext(".//Version")
    if not re.fullmatch(r"\d+\.\d+\.\d+", stable or ""):
        raise ValueError("Missing stable contracts version on dev")
    major = int(stable.split(".")[0]) + 1
    version = f"{major}.0.0-pr{pr['number']}.{run}"
    latest = registry.preview(project, pr["number"])
    if not latest:
        return manual_preview(registry, project, head, digest) or Plan(version, digest)
    if int(PR.fullmatch(latest)[3]) > int(run):
        return None  # Rerunning an older workflow must not replace a newer preview.

    previous = registry.package(project, latest)
    if latest == version:
        verify(previous, project, head, digest)
        return Plan(version, digest, head)
    # The published manifest survives lost comments and rebased commits.
    if previous.release_notes == "sources-sha256:" + digest:
        verify(previous, project)
        return Plan(latest, digest, previous.commit)
    return Plan(version, digest)


def api(path, *args):
    return json.loads(subprocess.check_output(["gh", "api", path, *args]))


def comment(repository, project, number, version, commit):
    path = f"repos/{repository}/issues"
    pages = api(f"{path}/{number}/comments?per_page=100", "--paginate", "--slurp")
    ours = (
        item
        for page in pages
        for item in page
        if (item.get("user") or {}).get("login") == "github-actions[bot]"
        and item["body"].startswith(MARKER)
    )
    old = next(ours, None)
    body = f"""{MARKER}
### Préversion de `{project}`

La version `{version}` est disponible sur [GitHub Packages]({FEED}).
Elle a été publiée depuis le commit [`{commit[:10]}`](https://github.com/{repository}/commit/{commit}).

```xml
<PackageReference Include="{project}" Version="[{version}]" />
```"""
    if not old:
        api(f"{path}/{number}/comments", "-X", "POST", "-f", "body=" + body)
    elif old["body"] != body:
        api(f"{path}/comments/{old['id']}", "-X", "PATCH", "-f", "body=" + body)


def current_checkout(event, repository, head):
    """Reject untrusted inputs and quietly skip superseded workflow runs."""
    pr = event.get("pull_request")
    if not pr:
        if os.environ["GITHUB_EVENT_NAME"] != "push" or os.environ["GITHUB_SHA"] != head:
            raise ValueError("Expected checkout of the pushed tag")
        return True
    if (
        pr["head"]["repo"]["full_name"] != repository
        or pr["base"]["ref"] != "dev"
        or pr["user"]["type"] != "User"
        or event["sender"]["type"] != "User"
    ):
        raise ValueError("Expected a human-authored internal PR to dev")
    current = api(f"repos/{repository}/pulls/{pr['number']}")
    return (
        current["state"] == "open"
        and current["base"]["ref"] == "dev"
        and current["head"]["sha"] == head == pr["head"]["sha"]
    )


def publish(project, head, result):
    env = os.environ
    package = Path(env["RUNNER_TEMP"], "preview", f"{project}.{result.version}.nupkg")
    verified = inspect_package(package.read_bytes(), project, result.version)
    verify(verified, project, head, result.digest)
    status = subprocess.call(
        [
            "dotnet",
            "nuget",
            "push",
            str(package),
            "--source",
            FEED,
            "--api-key",
            env["GITHUB_TOKEN"],
        ],
        cwd=env["RUNNER_TEMP"],
    )
    if status:
        raise SystemExit("Failed to publish the contracts preview")


def main(action):
    env = os.environ
    repository = env["GITHUB_REPOSITORY"]
    project = project_for(repository)
    event = json.loads(Path(env["GITHUB_EVENT_PATH"]).read_text())
    head = git("rev-parse", "HEAD").decode().strip()
    if not current_checkout(event, repository, head):
        return
    pr = event.get("pull_request")
    if action == "comment":
        if not pr:
            raise ValueError("Cannot comment without a PR")
        comment(repository, project, pr["number"], env["VERSION"], env["COMMIT"])
        return

    result = plan(
        Registry(), project, head, pr, int(env["GITHUB_RUN_NUMBER"]), env["GITHUB_REF_NAME"]
    )
    if not result:
        print("No contracts preview needed.")
        return
    if action == "publish" and not result.published:
        publish(project, head, result)

    with open(env["GITHUB_OUTPUT"], "a") as output:
        print(
            f"project={project}",
            f"version={result.version}",
            f"digest={result.digest}",
            f"build={str(not result.published).lower()}",
            f"commit={result.published or head}",
            sep="\n",
            file=output,
        )


if __name__ == "__main__":
    main(sys.argv[1])
