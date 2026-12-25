"""Merge at most one reviewed, current, reproducible contract PR on each pass.

This job runs from dev, never from a pull request. Read candidate Git blobs as
data. Do not execute code from the candidate with the service account token.
"""

import json
import os
import re
import subprocess
from pathlib import Path

import contract_graph as graph
import sync_contracts as sync
from contract_versions import OWNER, PR, PRODUCERS, Registry
from promotions import (
    checkout_sha,
    load_files,
    main_proposal,
    object_id,
    read_file,
    tree,
)

BOT = "Diiage-Service-Account"
CHECKS = {
    "Lint / CSharpier",
    "Commitlint",
    "Build / dotnet build",
    "Test / dotnet test",
    "GitHub Actions audit",
    "Trivy Security Scan",
    "Contracts / Contract integrity",
}
QUERY = """
query($repo: String!, $number: Int!) {
  repository(owner: "ProjectLanternDI3P1P2", name: $repo) {
    pullRequest(number: $number) {
      number state isDraft title author { login } headRepository { nameWithOwner }
      headRefName headRefOid baseRefName baseRef { target { oid } }
      reviewDecision mergeable mergeStateStatus
      commits(last:1) { nodes { commit { oid author { user { login } } statusCheckRollup {
        state contexts(first:100) {
          pageInfo { hasNextPage }
          nodes {
            ... on CheckRun { name conclusion }
            ... on StatusContext { context state }
          }
        }
      } } } }
    }
  }
}
"""


def reviewed(repo, pull):
    if (
        pull["state"] != "OPEN"
        or pull["isDraft"]
        or (pull["author"] or {}).get("login") != BOT
        or (pull["headRepository"] or {}).get("nameWithOwner") != repo
        or pull["reviewDecision"] != "APPROVED"
        or pull["mergeable"] != "MERGEABLE"
        or pull["mergeStateStatus"] != "CLEAN"
    ):
        return False
    commit = pull["commits"]["nodes"][0]["commit"]
    rollup = commit["statusCheckRollup"]
    if (
        not rollup
        or commit["oid"] != pull["headRefOid"]
        or rollup["state"] != "SUCCESS"
        or ((commit["author"] or {}).get("user") or {}).get("login") != BOT
        or rollup["contexts"]["pageInfo"]["hasNextPage"]
    ):
        return False
    return valid_checks(repo, pull["baseRefName"], rollup["contexts"]["nodes"])


def valid_checks(repo, base, checks):
    required = CHECKS.copy()
    if repo.endswith("/combat-backend"):
        required.add("Build and scan image / Trivy image gate (CRITICAL)")
    if base == "dev":
        required.update(
            {
                "SonarQube Cloud scan",
                "SonarCloud Code Analysis",
                "preview / tests",
                "preview / build",
            }
        )
    for check in checks:
        name = check.get("name") or check.get("context")
        result = check.get("conclusion") or check.get("state")
        if result == "SKIPPED" and name in {"preview / comment", "preview / publish"}:
            continue
        if result != "SUCCESS":
            return False
        required.discard(name)
    return not required


def same_tree(base, head, changes):
    """Match all changed paths, modes and bytes, including names omitted by rename detection."""
    if not changes:
        return False
    before, after = tree(base), tree(head)
    paths = {p for p in before.keys() | after.keys() if before.get(p) != after.get(p)}
    if paths != set(changes) or paths - after.keys():
        return False
    return all(read_file(head, path) == text for path, text in changes.items())


def dependency_edits(pull, base, head):
    files = load_files(base)
    before = sync.dependencies(files)
    after = sync.dependencies(load_files(head))
    changes = [p for p, version in after.items() if before.get(p) != version]
    if before.keys() != after.keys() or len(changes) != 1:
        return {}
    package = changes[0]
    old, new = before[package], after[package]
    if (
        pull["headRefName"] != sync.dependency_branch(package, old)
        or pull["title"] != f"build(deps): update {package} from {old} to {new}"
    ):
        return {}
    registry = Registry()
    preview = PR.fullmatch(new)
    requested = int(preview[2]) if preview else None
    if requested:
        source = f"{OWNER}/{PRODUCERS[package]}"
        producer = sync.api(f"repos/{source}/pulls/{requested}")
        if (
            producer["base"]["ref"] != "dev"
            or (producer["head"]["repo"] or {}).get("full_name") != source
            or (producer["state"] != "open" and not producer["merged"])
            or producer["draft"]
        ):
            return {}
    if sync.candidate(registry, package, old, requested) != new:
        return {}
    return sync.update(files, package, old, new)


def release_edits(service, branch, base, head):
    """Only the contract component of Release Please. Never merge application releases."""
    component = "leaderboard-contracts" if service == "Leaderboard" else "contracts"
    if branch != f"release-please--branches--main--components--{component}":
        return {}
    package = service + ".Contracts"
    project = f"{package}/{package}.csproj"
    manifest = ".release-please-manifest.json"
    changelog = f"{package}/CHANGELOG.md"
    versions = json.loads(read_file(base, manifest))
    current = versions[package]
    target = f"{int(current.split('.')[0]) + 1}.0.0"
    new_manifest = read_file(head, manifest)
    notes = read_file(head, changelog)
    history = read_file(base, changelog).partition("## [")[2]
    if (
        json.loads(new_manifest) != versions | {package: target}
        or f"## [{target}]" not in notes
        or not history
        or not notes.rstrip().endswith("## [" + history.rstrip())
    ):
        return {}
    project_text = read_file(base, project)
    if project_text.count(f"<Version>{current}</Version>") != 1:
        return {}
    return {
        manifest: new_manifest,
        changelog: notes,
        project: project_text.replace(
            f"<Version>{current}</Version>", f"<Version>{target}</Version>"
        ),
    }


def reproducible(service, pull, dev):
    base = pull["baseRef"]["target"]["oid"]
    head = pull["headRefOid"]
    branch = pull["headRefName"]
    if not re.fullmatch(r"[a-zA-Z0-9._/-]+", branch) or ".." in branch:
        return False
    # A branch refreshed since checkout must wait for the next pass.
    refs = subprocess.check_output(
        ["git", "for-each-ref", "--format=%(objectname) %(refname)", "refs/remotes/origin/"],
        text=True,
    ).splitlines()
    parent = subprocess.check_output(
        ["git", "rev-parse", "--verify", "--end-of-options", object_id(head) + "^1"],
        text=True,
    ).strip()
    if f"{head} refs/remotes/origin/{branch}" not in refs or parent != base:
        return False
    if pull["baseRefName"] == "dev" and base == dev and branch.startswith("automation/contracts/"):
        edits = dependency_edits(pull, base, head)
    elif pull["baseRefName"] == "main":
        if branch.startswith("automation/promote/"):
            planned = main_proposal(service, dev, base)
            if not planned or branch != planned.branch or pull["title"] != planned.title:
                return False
            edits = planned.changes
        else:
            edits = release_edits(service, branch, base, head)
    else:
        return False
    return same_tree(base, head, edits)


def snapshot(repo, number):
    response = sync.api(
        "graphql", "POST", query=QUERY, variables={"repo": repo.split("/")[1], "number": number}
    )
    if response.get("errors"):
        raise ValueError("Cannot verify pull request")
    return response["data"]["repository"]["pullRequest"]


def check_context(repo, service, dev):
    if (
        repo != f"{OWNER}/{PRODUCERS[service + '.Contracts']}"
        or os.environ["GITHUB_REF"] != "refs/heads/dev"
        or os.environ.get("DRY_RUN") != "false"
        or checkout_sha() != dev
        or sync.api("user")["login"] != BOT
    ):
        raise ValueError("Expected the trusted dev checkout and release account")


def run(repo, service, dev):
    check_context(repo, service, dev)
    root = f"repos/{repo}"
    for item in sync.api(f"{root}/pulls?state=open&per_page=100"):
        if (item["user"] or {}).get("login") != BOT or not item["head"]["ref"].startswith(
            (
                "automation/contracts/",
                "automation/promote/",
                "release-please--branches--main--components--contracts",
                "release-please--branches--main--components--leaderboard-contracts",
            )
        ):
            continue
        number = item["number"]
        pull = snapshot(repo, number)
        if not reviewed(repo, pull) or not reproducible(service, pull, dev):
            continue
        head = pull["headRefOid"]
        if sync.api(f"{root}/git/ref/heads/dev")["object"]["sha"] != dev:
            return
        if snapshot(repo, number) != pull:
            return
        # A normal merge only. Never approve a PR, modify a rule or enable admin mode.
        result = sync.api(f"{root}/pulls/{number}/merge", "PUT", sha=head, merge_method="merge")
        if not result.get("merged"):
            raise ValueError(f"GitHub refused #{number}")
        print(f"Merged #{number} at {result['sha']}. Wait for checks on the next base.")
        return


if __name__ == "__main__":
    data = graph.parse(Path(graph.MANIFEST).read_text())
    run(os.environ["GITHUB_REPOSITORY"], data["service"], os.environ["GITHUB_SHA"])
