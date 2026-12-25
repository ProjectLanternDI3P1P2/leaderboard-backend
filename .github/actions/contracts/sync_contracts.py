"""Reconcile contract pins on dev through ordinary, reviewable pull requests."""

import base64
import json
import os
import re
import subprocess
from pathlib import Path
from xml.etree import ElementTree

from contract_versions import (
    MANUAL,
    OWNER,
    PR,
    PRODUCERS,
    STABLE,
    Registry,
    SchemaMismatch,
)

DOCKERFILE = "Dockerfile.dev"

# Change one literal attribute, preserving aliases, comments and project layout.
REFERENCE = re.compile(r"<!--.*?-->|<PackageReference\b[^>]*>", re.DOTALL)
PACK = re.compile(r"dotnet pack[ \t]+(\S+\.csproj)\b(?:\\\r?\n|[^&\\\r\n])*")
OVERRIDE = re.compile(r"[ \t]-p:PackageVersion=([^\s&]+)")


def api(path, method="GET", **fields):
    # gh uses GH_TOKEN (the existing release bot). Do not put credentials in argv.
    args = ["gh", "api", "--method", method, path]
    if fields:
        args += ["--input", "-"]
    return json.loads(
        subprocess.check_output(
            args, input=json.dumps(fields) if fields else None, text=True, timeout=60
        )
    )


def dependencies(files):
    pins = {}
    for path, text in files.items():
        if not path.endswith(".csproj"):
            continue
        for ref in ElementTree.fromstring(text).iter("PackageReference"):
            name = ref.get("Include")
            if name not in PRODUCERS:
                continue
            value = ref.get("Version", "")
            version = value.removeprefix("[").removesuffix("]")
            if value not in (version, f"[{version}]") or not any(
                fmt.fullmatch(version) for fmt in (PR, MANUAL, STABLE)
            ):
                raise ValueError(f"{path}: unsupported pin for {name}")
            if pins.setdefault(name, version) != version:
                raise ValueError(f"Conflicting versions of {name}")
    return pins


def edit(match, package, current, target):
    tag = match[0]
    if tag.startswith("<!--") or not re.search(rf'\bInclude="{re.escape(package)}"', tag):
        return tag
    return re.sub(
        rf'\bVersion="(?:{re.escape(current)}|\[{re.escape(current)}\])"',
        f'Version="[{target}]"',
        tag,
    )


def pack(match, package, current, target):
    if Path(match[1]).name != f"{package}.csproj":
        return match[0]
    command = match[0]
    if old := OVERRIDE.search(command):
        if old[1] != current:
            raise ValueError(f"Dockerfile.dev is out of sync for {package}")
        command = OVERRIDE.sub("", command)
    # Stable builds inherit the version from the producer's release commit.
    if not STABLE.fullmatch(target):
        command = command.replace(match[1], f"{match[1]} -p:PackageVersion={target}", 1)
    return command


def update(files, package, current, target):
    """Update all consumer projects and the same project's local Compose pack step."""

    result = {}
    for path, text in files.items():
        if path == DOCKERFILE:
            updated = PACK.sub(lambda m: pack(m, package, current, target), text)
        else:
            updated = REFERENCE.sub(lambda m: edit(m, package, current, target), text)
        if updated != text:
            result[path] = updated
    if (
        DOCKERFILE in files
        and DOCKERFILE not in result
        and (not STABLE.fullmatch(target) or current in files[DOCKERFILE])
    ):
        raise ValueError(f"Cannot identify the local pack command for {package}")
    if dependencies(files | result).get(package) != target:
        raise ValueError(f"Could not update all references to {package}")
    return result


def contract_tree(repo, package, revision):
    """Prove equivalence after a rebase, allowing only the release version to change."""
    root = api(f"{repo}/git/trees/{revision}?recursive=1")
    if root["truncated"]:
        raise ValueError("Incomplete contract tree")
    files = {
        row["path"]: row["sha"]
        for row in root["tree"]
        if row["path"].startswith(package + "/")
        and row["type"] == "blob"
        and not row["path"].lower().endswith(".md")
    }
    project = f"{package}/{package}.csproj"
    blob = api(f"{repo}/git/blobs/{files[project]}")
    xml = base64.b64decode(blob["content"])
    files[project] = re.sub(rb"<Version>\d+\.\d+\.\d+</Version>", b"<Version/>", xml)
    return files


def candidate(registry, package, current, requested_pr=None):
    """Never adopt an unrelated PR or move an existing stable pin to a preview implicitly."""
    if requested_pr:
        version = registry.preview(package, requested_pr)
        if not version or (
            STABLE.fullmatch(current) and int(version.split(".")[0]) <= int(current.split(".")[0])
        ):
            raise ValueError("No newer published preview for that producer PR")
        return version

    if STABLE.fullmatch(current):
        return None
    try:
        version = registry.stable(package, current)
    except SchemaMismatch as mismatch:
        # Even with an intervening contract change, a descendant is eligible
        # for a CI-tested upgrade PR. It still needs the normal code review.
        version = mismatch.version
        print(mismatch)

    if version:
        source = registry.commit(package, current)
        release = registry.commit(package, version)
        repo = f"repos/{OWNER}/{PRODUCERS[package]}"
        comparison = api(f"{repo}/compare/{source}...{release}?per_page=1")
        if comparison["merge_base_commit"]["sha"] != source and (
            contract_tree(repo, package, source) != contract_tree(repo, package, release)
        ):
            raise ValueError(f"{package} {version} does not contain the preview commit")
        return version

    if match := PR.fullmatch(current):
        latest = registry.preview(package, int(match[2]))
        if (
            latest
            and PR.fullmatch(latest)[1] == match[1]
            and int(PR.fullmatch(latest)[3]) > int(match[3])
        ):
            return latest
    return None


def sync_branch(repo, base, branch, title, changes, pulls):
    root = f"repos/{repo}"
    heads = api(f"{root}/git/matching-refs/heads/{branch}")
    previous = next((h["object"]["sha"] for h in heads if h["ref"] == f"refs/heads/{branch}"), None)
    if pulls and (
        pulls[0]["head"]["sha"] != previous or pulls[0]["head"]["repo"]["full_name"] != repo
    ):
        raise ValueError("Unexpected PR head")
    if previous:
        commit = api(f"{root}/commits/{previous}")
        prefix = title.rsplit(" to ", 1)[0] + " to "
        if (commit.get("author") or {}).get("login") != api("user")["login"] or not commit[
            "commit"
        ]["message"].startswith(prefix):
            raise ValueError(f"Refusing to overwrite edits on {branch}")

    if api(f"{root}/git/ref/heads/dev")["object"]["sha"] != base:
        raise ValueError("dev moved during resolution, retry on the next run")
    if not previous or commit["commit"]["message"] != title or commit["parents"][0]["sha"] != base:
        publish_commit(root, branch, base, previous, title, changes)


def publish_commit(root, branch, base, previous, title, changes):
    tree = api(
        f"{root}/git/trees",
        "POST",
        base_tree=subprocess.check_output(["git", "rev-parse", "HEAD^{tree}"], text=True).strip(),
        tree=[
            {"path": path, "mode": "100644", "type": "blob", "content": text}
            for path, text in changes.items()
        ],
    )
    tip = api(
        f"{root}/git/commits",
        "POST",
        tree=tree["sha"],
        message=title,
        parents=[base, previous] if previous else [base],
    )["sha"]
    if previous:
        api(f"{root}/git/refs/heads/{branch}", "PATCH", sha=tip, force=False)
    else:
        api(f"{root}/git/refs", "POST", ref=f"refs/heads/{branch}", sha=tip)


def propose(repo, base, package, current, target, changes):
    """One bot-owned branch per original pin. Never force-push or reopen a declined PR."""
    if not os.environ.get("GH_TOKEN"):
        raise ValueError("BOT_TOKEN is required to trigger CI on dependency PRs")
    root = f"repos/{repo}"
    branch = f"automation/contracts/{package.lower()}-from-{current}"
    title = f"build(deps): update {package} from {current} to {target}"
    body = (
        f"Passage de `{package}` de `{current}` à `{target}` depuis GitHub Packages.\n\n"
        "Vérifier la CI et les changements du contrat avant fusion dans `dev`. "
        "Les règles de revue habituelles s’appliquent."
    )
    pulls = api(f"{root}/pulls?state=all&base=dev&head={OWNER}:{branch}")
    if pulls and pulls[0]["state"] != "open":
        print(f"{branch}: proposal already closed")
        return

    sync_branch(repo, base, branch, title, changes, pulls)
    if not pulls:
        print(
            api(f"{root}/pulls", "POST", title=title, body=body, head=branch, base="dev")[
                "html_url"
            ]
        )
    elif pulls[0]["title"] != title:
        api(f"{root}/pulls/{pulls[0]['number']}", "PATCH", title=title, body=body)


def consumer_files():
    return {
        str(p): p.read_bytes().decode() for p in [*Path(".").glob("*/*.csproj"), Path(DOCKERFILE)]
    }


def main():
    repo = os.environ["GITHUB_REPOSITORY"]
    if (
        repo not in {f"{OWNER}/{r}" for r in PRODUCERS.values()}
        or os.environ["GITHUB_REF"] != "refs/heads/dev"
    ):
        raise ValueError("Run from the owning repository's dev branch")
    files = consumer_files()
    pins = dependencies(files)
    request = os.environ.get("PREVIEW", "").strip()
    package, _, number = request.partition("#")
    if request and (package not in pins or not re.fullmatch(r"[1-9]\d*", number, re.ASCII)):
        raise ValueError(
            "Use an existing dependency and producer PR number, e.g. Combat.Contracts#114"
        )
    requested_pr = int(number) if request else None
    if requested_pr:
        pins = {package: pins[package]}
    reconcile(repo, files, pins, requested_pr)


def reconcile(repo, files, pins, requested_pr):
    registry = Registry()
    failures = []
    for name, current in pins.items():
        try:
            target = candidate(registry, name, current, requested_pr)
            if target and target != current:
                edits = update(files, name, current, target)
                print(f"{name} {current} -> {target}: {sorted(edits)}")
                if os.environ.get("DRY_RUN") != "true":
                    propose(repo, os.environ["GITHUB_SHA"], name, current, target, edits)
        except (RuntimeError, ValueError, subprocess.SubprocessError) as error:
            print(f"{name} unavailable: {error}")
            failures.append(name)
    if failures:
        raise SystemExit(f"Unresolved contract updates: {failures}")


if __name__ == "__main__":
    main()
