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
MANIFEST = "contracts.json"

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


def update_pack_step(text, package, current, target, declarations):
    if not any(Path(match[1]).name == f"{package}.csproj" for match in PACK.finditer(text)):
        raise ValueError(f"Cannot identify the local pack command for {package}")
    updated = PACK.sub(lambda match: pack(match, package, current, target), text)
    if declarations is not None:
        import contract_graph as graph

        if graph.START in text or graph.END in text:
            return graph.render_docker(updated, declarations)
    return updated


def update(files, package, current, target):
    """Update all consumer projects and the same project's local Compose pack step."""

    if dependencies(files).get(package) != current:
        raise ValueError(f"Could not update all references to {package} from {current}")
    result = {}
    declarations = None
    if MANIFEST in files:
        import contract_graph as graph

        manifest = graph.update_manifest(files[MANIFEST], package, current, target)
        declarations = graph.parse(manifest)["dependencies"]
    for path, text in files.items():
        if path == MANIFEST:
            updated = manifest
        elif path == DOCKERFILE:
            updated = update_pack_step(text, package, current, target, declarations)
        elif declarations is not None and graph.GROUP in text:
            project = Path(path).parent.name.split(".")[-1]
            updated = graph.render_project(text, project, declarations)
        else:
            updated = REFERENCE.sub(lambda m: edit(m, package, current, target), text)
        if updated != text:
            result[path] = updated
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


def stable_commit(package, version):
    """Resolve the producer's release tag, including annotated tags, on main."""
    if package not in PRODUCERS or not STABLE.fullmatch(version):
        raise ValueError("Invalid contract release")
    root = f"repos/{OWNER}/{PRODUCERS[package]}"
    prefix = "leaderboard-contracts" if package == "Leaderboard.Contracts" else "contracts"
    obj = api(f"{root}/git/ref/tags/{prefix}-v{version}")["object"]
    if obj["type"] == "tag":
        obj = api(f"{root}/git/tags/{obj['sha']}")["object"]
    if obj["type"] != "commit" or not re.fullmatch(r"[a-f0-9]{40}", obj["sha"]):
        raise ValueError("Contract tag does not resolve to a commit")
    sha = obj["sha"]
    if api(f"{root}/compare/{sha}...main?per_page=1")["merge_base_commit"]["sha"] != sha:
        raise ValueError(f"{package} {version} release is not on main")
    return sha


def stable_candidate(registry, package, current):
    """Validate the producer tag and prove lineage when replacing a preview."""
    stable_pin = STABLE.fullmatch(current)
    if stable_pin:
        version = registry.next_stable(package, current)
    else:
        try:
            version = registry.stable(package, current)
        except SchemaMismatch as mismatch:
            # A descendant still needs a CI-tested PR when the schema changed.
            version = mismatch.version
            print(mismatch)

    if not version:
        return None
    release = registry.commit(package, version)
    if release != stable_commit(package, version):
        raise ValueError(f"{package} {version} package commit differs from the release tag")
    if stable_pin:
        return version
    source = registry.commit(package, current)
    repo = f"repos/{OWNER}/{PRODUCERS[package]}"
    comparison = api(f"{repo}/compare/{source}...{release}?per_page=1")
    if comparison["merge_base_commit"]["sha"] != source and (
        contract_tree(repo, package, source) != contract_tree(repo, package, release)
    ):
        raise ValueError(f"{package} {version} does not contain the preview commit")
    return version


def requested_preview(registry, package, current, requested_pr):
    """Keep the selected producer and reject a lower major or build number."""
    version = registry.preview(package, requested_pr)
    selected = PR.fullmatch(version or "")
    match = PR.fullmatch(current)
    minimum = int(current.split(".")[0]) + (1 if STABLE.fullmatch(current) else 0)
    if (
        not selected
        or selected[2] != str(requested_pr)
        or int(selected[1]) < minimum
        or (match and match[2] != selected[2])
        or (match and match[1] == selected[1] and int(selected[3]) < int(match[3]))
    ):
        raise ValueError("No newer published preview for that producer PR")
    return version


def candidate(registry, package, current, requested_pr=None):
    """Prefer a verified release, even if a preview was requested concurrently."""
    if version := stable_candidate(registry, package, current):
        return version
    if requested_pr:
        return requested_preview(registry, package, current, requested_pr)
    if match := PR.fullmatch(current):
        latest = registry.preview(package, int(match[2]))
        build = PR.fullmatch(latest or "")
        if build and build[1] == match[1] and int(build[3]) > int(match[3]):
            return latest
    return None


def find_pull(repo, base, branch):
    """Look up open and declined proposals. REST head=owner:branch can miss slash refs."""
    owner, name = repo.split("/")
    query = """
      query($owner:String!, $name:String!, $base:String!, $head:String!) {
        repository(owner:$owner, name:$name) {
          pullRequests(first:100, baseRefName:$base, headRefName:$head,
                       states:[OPEN,CLOSED,MERGED], orderBy:{field:CREATED_AT,direction:DESC}) {
            pageInfo { hasNextPage }
            nodes {
              number title state author { login }
              headRepository { nameWithOwner } headRefOid headRefName baseRefName
            }
          }
        }
      }
    """
    response = api(
        "graphql",
        "POST",
        query=query,
        variables={"owner": owner, "name": name, "base": base, "head": branch},
    )
    if response.get("errors") or not (response.get("data") or {}).get("repository"):
        raise ValueError("Could not verify existing PRs")
    result = response["data"]["repository"]["pullRequests"]
    if result["pageInfo"]["hasNextPage"]:
        raise ValueError("Incomplete PR history")
    matches = [
        row
        for row in result["nodes"]
        if (row["headRepository"] or {}).get("nameWithOwner") == repo
        and row["baseRefName"] == base
        and row["headRefName"] == branch
    ]
    if not matches:
        return None
    opened = [row for row in matches if row["state"] == "OPEN"]
    if len(opened) > 1:
        raise ValueError("Ambiguous PR history")
    row = (opened or matches)[0]
    return {
        "number": row["number"],
        "title": row["title"],
        "state": "open" if opened else "closed",
        "merged": row["state"] == "MERGED",
        "user": row["author"] or {},
        "head": {"sha": row["headRefOid"], "repo": {"full_name": repo}},
    }


def verify_bot_commit(branch, title, pulls, commit):
    """A bot-owned preview can only advance within the selected producer PR."""
    prefix = title.rsplit(" to ", 1)[0] + " to "
    message = commit["commit"]["message"]
    bot = api("user")["login"]
    if (
        (commit.get("author") or {}).get("login") != bot
        or (pulls and pulls[0]["user"].get("login") != bot)
        or not message.startswith(prefix)
    ):
        raise ValueError(f"Refusing to overwrite edits on {branch}")
    selected = PR.fullmatch(title.removeprefix(prefix))
    if not pulls or not selected:
        return
    pending = PR.fullmatch(message.removeprefix(prefix))
    if (
        not pending
        or pending[2] != selected[2]
        or (int(pending[1]), int(pending[3])) > (int(selected[1]), int(selected[3]))
    ):
        raise ValueError(f"Refusing to replace a different or newer proposal on {branch}")


def sync_branch(repo, base, branch, title, changes, pulls, base_ref="dev"):
    root = f"repos/{repo}"
    heads = api(f"{root}/git/matching-refs/heads/{branch}")
    previous = next((h["object"]["sha"] for h in heads if h["ref"] == f"refs/heads/{branch}"), None)
    if pulls and (
        pulls[0]["head"]["sha"] != previous or pulls[0]["head"]["repo"]["full_name"] != repo
    ):
        raise ValueError("Unexpected PR head")
    if previous:
        commit = api(f"{root}/commits/{previous}")
        verify_bot_commit(branch, title, pulls, commit)

    if api(f"{root}/git/ref/heads/{base_ref}")["object"]["sha"] != base:
        raise ValueError(f"{base_ref} moved during resolution, retry on the next run")
    if not previous or commit["commit"]["message"] != title or commit["parents"][0]["sha"] != base:
        return publish_commit(root, branch, base, previous, title, changes)
    return previous


def publish_commit(root, branch, base, previous, title, changes):
    tree = api(
        f"{root}/git/trees",
        "POST",
        base_tree=api(f"{root}/git/commits/{base}")["tree"]["sha"],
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
    return tip


def dependency_branch(package, current):
    return f"automation/contracts/{package.lower()}-from-{current}"


def propose(repo, base, package, current, target, changes):
    branch = dependency_branch(package, current)
    title = f"build(deps): update {package} from {current} to {target}"
    body = (
        f"Passage de `{package}` de `{current}` à `{target}` depuis GitHub Packages.\n\n"
        "Vérifier la CI et les changements du contrat avant fusion dans `dev`. "
        "Les règles de revue habituelles s’appliquent."
    )
    return propose_changes(repo, base, branch, title, body, changes)


def propose_changes(repo, base, branch, title, body, changes, base_ref="dev"):
    """Create or refresh only bot-owned proposals. Use the remote repository's base tree."""
    if not os.environ.get("GH_TOKEN"):
        raise ValueError("BOT_TOKEN is required to trigger CI on dependency PRs")
    if (
        repo not in {f"{OWNER}/{r}" for r in (*PRODUCERS.values(), "frontend-game")}
        or base_ref not in {"dev", "main"}
        or not re.fullmatch(r"automation/[a-zA-Z0-9._/-]+", branch)
        or ".." in branch
        or " to " not in title
        or not changes
        or any(
            not isinstance(content, str)
            or "\\" in path
            or any(part.lower() in {"", ".", "..", ".git", ".github"} for part in path.split("/"))
            for path, content in changes.items()
        )
    ):
        raise ValueError("Unexpected automation destination or file")
    root = f"repos/{repo}"
    pull = find_pull(repo, base_ref, branch)
    if pull and pull["state"] != "open":
        print(f"{branch}: proposal already closed")
        return

    tip = sync_branch(repo, base, branch, title, changes, [pull] if pull else [], base_ref)
    if pull:
        if pull["title"] != title:
            api(f"{root}/pulls/{pull['number']}", "PATCH", title=title, body=body)
        return tip
    try:
        created = api(f"{root}/pulls", "POST", title=title, body=body, head=branch, base=base_ref)
        print(created["html_url"])
    except subprocess.CalledProcessError:
        # A concurrent request can win the race (HTTP 422). Suppress the error
        # only if the bot's exact proposal now exists at the expected commit.
        concurrent = find_pull(repo, base_ref, branch)
        if (
            not concurrent
            or concurrent["state"] != "open"
            or concurrent["title"] != title
            or concurrent["head"]["sha"] != tip
            or concurrent["user"].get("login") != api("user")["login"]
        ):
            raise
        print(f"{branch}: proposal already open #{concurrent['number']}")
    return tip


def consumer_files():
    files = [*Path(".").glob("*/*.csproj"), Path(DOCKERFILE)]
    if Path(MANIFEST).is_file():
        files.append(Path(MANIFEST))
    return {str(p): p.read_bytes().decode() for p in files}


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


def pending_preview(repo, package, current):
    """Keep the original opt-in while its dependency PR awaits reviews or a fresh dev."""
    pull = find_pull(repo, "dev", dependency_branch(package, current))
    if not pull or pull["state"] != "open":
        return None
    prefix = f"build(deps): update {package} from {current} to "
    # sync_branch checks the bot author and producer number on the actual commit again.
    if (
        pull["title"].startswith(prefix)
        and (match := PR.fullmatch(pull["title"][len(prefix) :]))
        and pull["user"].get("login") == api("user")["login"]
    ):
        return int(match[2])
    return None


def reconcile(repo, files, pins, requested_pr):
    registry = Registry()
    failures = []
    for name, current in pins.items():
        try:
            target = candidate(registry, name, current, requested_pr)
            if (
                not target
                and not requested_pr
                and STABLE.fullmatch(current)
                and (number := pending_preview(repo, name, current))
            ):
                target = candidate(registry, name, current, number)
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
