"""Audit one repository's NuGet previews. Only --apply permits a version deletion."""

import argparse
import base64
import datetime as dt
import http.client
import io
import json
import os
import re
import subprocess
import tempfile
import xml.etree.ElementTree as ET
from pathlib import Path

ORG = "ProjectLanternDI3P1P2"
PACKAGES = {
    f"{ORG}/{app.lower()}-backend": f"{app}.Contracts"
    for app in ("Leaderboard", "Player", "Dungeon", "Combat", "Reward")
}
AUTO = re.compile(r"([1-9]\d*)\.0\.0-pr([1-9]\d*)\.[1-9]\d*", re.ASCII)
LOT_E = re.compile(r"([1-9]\d*)\.1\.0-e\.[1-9]\d*", re.ASCII)
REFERENCE = re.compile(rb"(?<!\d)[1-9]\d*\.(?:0\.0-pr[1-9]\d*|1\.0-e)\.[1-9]\d*")
SHA = re.compile(rb"[0-9a-f]{40}")
MAX_DELETIONS = 5
MAX_PR_CHECKS = 20
MAX_REQUESTS = 80
MAX_BYTES = 256 * 1024 * 1024


class Incomplete(Exception):
    """Only raise with fixed messages safe for the Actions log."""


def require(condition, reason):
    if not condition:
        raise Incomplete(reason)


def number(value):
    require(type(value) is int and value > 0, "Invalid GitHub identifier")
    return value


def timestamp(raw):
    value = dt.datetime.fromisoformat(raw)
    require(value.tzinfo is not None, "Unknown timestamp timezone")
    return value


class GitHub:
    """Fixed API origin, no redirects. Never use the read token to mutate packages."""

    def __init__(self, repository, package_token, read_token):
        require(repository in PACKAGES, "Unexpected package owner")
        require(package_token and read_token, "Missing package or read token")
        self.repository = repository
        self.package = PACKAGES[repository]
        self.path = f"/orgs/{ORG}/packages/nuget/{self.package.lower()}"
        self.package_token = package_token
        self.read_token = read_token
        self.remaining = MAX_REQUESTS

    def request(self, path, *, delete=False):
        self.remaining -= 1
        require(self.remaining >= 0, "REST request budget reached")
        package = path == self.path or path.startswith(self.path + "/versions")
        if delete:
            require(
                re.fullmatch(re.escape(self.path) + r"/versions/[1-9]\d*", path, re.ASCII),
                "Unexpected deletion target",
            )
        token = self.package_token if package else self.read_token
        connection = http.client.HTTPSConnection("api.github.com", timeout=20)
        try:
            connection.request(
                "DELETE" if delete else "GET",
                path,
                headers={
                    "User-Agent": "lantern-contracts-retention",
                    "Accept": "application/vnd.github+json",
                    "X-GitHub-Api-Version": "2022-11-28",
                    "Authorization": "Bearer " + token,
                },
            )
            response = connection.getresponse()
            require(
                response.status == (204 if delete else 200),
                f"GitHub API unavailable or permission denied (HTTP {response.status})",
            )
            if not delete:
                return json.load(response)
        finally:
            connection.close()

    def pages(self, path):
        for page in range(1, 21):
            items = self.request(f"{path}&per_page=100&page={page}")
            require(isinstance(items, list) and len(items) <= 100, "Unexpected pagination")
            yield from items
            if len(items) < 100:
                return
        raise Incomplete("Pagination limit reached")

    def versions(self):
        package = self.request(self.path)
        require(
            package["name"].lower() == self.package.lower()
            and package["package_type"] == "nuget"
            and package["repository"]["full_name"] == self.repository,
            "Unverified NuGet package ownership",
        )
        versions = {}
        ids = set()
        for row in self.pages(self.path + "/versions?state=active"):
            name, key = row["name"], number(row["id"])
            require(
                row.get("state", "active") == "active" and not row.get("deleted_at"),
                "Unverified active package version",
            )
            require(name not in versions and key not in ids, "Unstable version listing")
            ids.add(key)
            versions[name] = (key, max(timestamp(row["created_at"]), timestamp(row["updated_at"])))
        return versions

    def open_heads(self, repository):
        heads = {}
        for pull in self.pages(f"/repos/{repository}/pulls?state=open"):
            ref = f"refs/pull/{number(pull['number'])}/head"
            sha = pull["head"]["sha"].encode("ascii")
            require(
                pull["state"] == "open"
                and pull["base"]["repo"]["full_name"] == repository
                and ref not in heads
                and SHA.fullmatch(sha),
                "Unverified open PR",
            )
            heads[ref] = sha
        return heads

    def retired(self, pr, cutoff):
        pull = self.request(f"/repos/{self.repository}/pulls/{number(pr)}")
        require(
            pull["number"] == pr and pull["base"]["repo"]["full_name"] == self.repository,
            "Unverified preview PR",
        )
        return pull["state"] == "closed" and timestamp(pull["closed_at"]) <= cutoff


def candidates(versions, cutoff):
    """The E contract promotion increments the major. Automatic previews keep their base."""
    for name in sorted(versions, key=lambda version: versions[version][1]):
        auto = AUTO.fullmatch(name)
        lot = LOT_E.fullmatch(name)
        if auto:
            stable, pr = auto[1] + ".0.0", int(auto[2])
        elif lot:
            stable, pr = f"{int(lot[1]) + 1}.0.0", None
        else:
            continue
        if stable in versions and max(versions[name][1], versions[stable][1]) <= cutoff:
            yield name, pr


def git(directory, *args, token=None, data=None):
    # Bare repos only. No checkout, helpers, hooks, user configuration or secrets in argv/URLs.
    env = {
        "PATH": os.defpath,
        "GIT_CONFIG_NOSYSTEM": "1",
        "GIT_CONFIG_GLOBAL": os.devnull,
        "GIT_TERMINAL_PROMPT": "0",
        "GIT_ALLOW_PROTOCOL": "https",
    }
    if token:
        auth = base64.b64encode(("x-access-token:" + token).encode()).decode("ascii")
        env.update(
            GIT_CONFIG_COUNT="2",
            GIT_CONFIG_KEY_0="http.https://github.com/.extraHeader",
            GIT_CONFIG_VALUE_0="Authorization: Basic " + auth,
            GIT_CONFIG_KEY_1="http.followRedirects",
            GIT_CONFIG_VALUE_1="false",
        )
    return subprocess.run(
        ["git", *args],
        cwd=directory,
        env=env,
        input=data,
        timeout=90,
        stdout=subprocess.PIPE,
        stderr=subprocess.DEVNULL,
        check=True,
    ).stdout


def snapshot(api, repository, directory, *, refresh=False):
    # Pull refs on the base repo also cover forks, bots and drafts. Verify the API head hashes.
    require(repository in PACKAGES, "Unknown source repository")
    pulls = api.open_heads(repository)
    patterns = ["refs/heads/*", "refs/tags/*", *pulls]
    url = f"https://github.com/{repository}.git"
    if refresh:
        listing = git(directory, "ls-remote", "--refs", url, *patterns, token=api.read_token)
    else:
        git(directory, "init", "--bare", "--template=")
        specs = [f"+{ref}:{ref}" for ref in patterns]
        git(
            directory,
            "fetch",
            "--no-tags",
            "--depth=1",
            "--no-recurse-submodules",
            url,
            *specs,
            token=api.read_token,
        )
        listing = git(directory, "for-each-ref", "--format=%(objectname)%09%(refname)")
    refs = {}
    for line in listing.splitlines():
        sha, ref = line.split(b"\t")
        key = ref.decode()
        require(SHA.fullmatch(sha) and key not in refs, "Invalid Git reference")
        refs[key] = sha
    require(
        "refs/heads/main" in refs
        and "refs/heads/dev" in refs
        and any(ref.startswith("refs/tags/") for ref in refs),
        "Incomplete branches or tags",
    )
    require(all(refs.get(ref) == sha for ref, sha in pulls.items()), "Missing or stale PR head")
    require(len(refs) <= 1000, "Reference budget reached")
    return refs


def manifest_kind(repository, path):
    if (
        repository == f"{ORG}/leaderboard-backend"
        and path == b"scripts/contracts/Consumer/Consumer.csproj"
    ):
        return "local-check"
    if path.lower().endswith((b"proj", b".props", b".targets", b".nuspec", b"packages.config")):
        return "manifest"
    return "file"


def blobs(directory, repository, refs):
    # Deduplicate identical files across branches. Never materialize paths from a fork.
    files = {}
    for sha in set(refs.values()):
        tree = git(directory, "ls-tree", "-r", "-z", sha.decode("ascii"))
        for entry in tree.rstrip(b"\0").split(b"\0"):
            metadata, path = entry.split(b"\t", 1)
            mode, kind, oid = metadata.split()
            require(
                kind == b"blob" and mode in (b"100644", b"100755") and SHA.fullmatch(oid),
                "Submodule or unsupported file",
            )
            files.setdefault(oid, set()).add(manifest_kind(repository, path))
    require(files and len(files) <= 50000, "File budget exceeded or empty repository")
    request = b"".join(sha + b"\n" for sha in files)
    sizes = git(directory, "cat-file", "--batch-check=%(objectsize)", data=request).splitlines()
    require(
        len(sizes) == len(files) and sum(map(int, sizes)) <= MAX_BYTES, "Content budget exceeded"
    )
    contents = io.BytesIO(git(directory, "cat-file", "--batch", data=request))
    for sha, kinds in files.items():
        oid, kind, size = contents.readline().split()
        require(oid == sha and kind == b"blob", "Missing Git object")
        data = contents.read(int(size))
        require(contents.read(1) == b"\n", "Truncated Git object")
        yield kinds, data


def check_manifest(data, package, local_check):
    # Literal matches are retained across *all* files, including private assets,
    # lock files and build scripts. Reject ambiguous indirect/floating dependencies.
    for node in ET.fromstring(data).iter():
        if node.tag.rsplit("}", 1)[-1].lower() not in {
            "packagereference",
            "packageversion",
            "packagedownload",
            "dependency",
            "package",
        }:
            continue
        fields = {k.lower(): v for k, v in node.attrib.items()}
        fields.update({child.tag.rsplit("}", 1)[-1].lower(): child.text for child in node})
        name = fields.get("include") or fields.get("update") or fields.get("id") or ""
        require("$(" not in name, "Unresolved NuGet package id")
        if package.lower() not in name.lower():
            continue
        version = fields.get("versionoverride") or fields.get("version") or ""
        # This isolated verifier packs its own .nupkg and restores it from a local-only
        # source. The verifier script and all its version literals are still scanned.
        if (
            local_check
            and package == "Leaderboard.Contracts"
            and version == "[$(ContractsVersion)]"
        ):
            continue
        require(
            re.fullmatch(r"\[?\d+(?:\.\d+){1,3}(?:-[a-zA-Z0-9.-]+)?\]?", version, re.ASCII),
            "Unresolved, floating or ranged NuGet dependency",
        )
        yield version.strip("[]").lower()


def protect(directory, repository, refs, package, remaining):
    for kinds, data in blobs(directory, repository, refs):
        require(
            not data.startswith(b"version https://git-lfs.github.com/spec/"), "Unresolved LFS file"
        )
        if kinds != {"file"}:
            remaining.difference_update(check_manifest(data, package, "manifest" not in kinds))
        text = data.replace(b"\0", b"").lower()
        remaining.difference_update(match[0].decode("ascii") for match in REFERENCE.finditer(text))


def cleanup(api, now, days=60, apply=False):
    require(days >= 60, "Minimum retention is 60 days")
    cutoff = now - dt.timedelta(days=days)
    versions = api.versions()
    previews = dict(candidates(versions, cutoff))
    if not previews:
        print("No mature previews with a matching stable release.")
        return
    unused = set(previews)
    with tempfile.TemporaryDirectory(prefix="lantern-package-audit-") as root:
        inventories = {}
        for repo in PACKAGES:
            directory = Path(root) / repo.split("/")[1]
            directory.mkdir()
            refs = snapshot(api, repo, directory)
            inventories[repo] = directory, refs
            protect(directory, repo, refs, api.package, unused)
        print(
            f"Mature previews: {len(previews)}, retained by Git references: {len(previews) - len(unused)}"
        )
        selected = select(api, previews, unused, cutoff)
        for name in selected:
            print(f"Candidate {api.package} {name}")
        if not apply or not selected:
            print("No deletion requested or eligible.")
            return

        # Do not mutate until all repositories and the owning package have been rechecked.
        for repo, (directory, refs) in inventories.items():
            require(snapshot(api, repo, directory, refresh=True) == refs, "Git references changed")
        require(versions == api.versions(), "Package inventory changed")
        for name in selected:
            pr = previews[name]
            require(pr is None or api.retired(pr, cutoff), "PR changed during the audit")
        require(api.remaining >= len(selected), "Insufficient request budget")
        for name in selected:
            key = number(versions[name][0])
            api.request(f"{api.path}/versions/{key}", delete=True)
            print(f"Deleted {api.package} {name}")


def select(api, previews, unused, cutoff):
    selected, closed = [], {}
    for name, pr in previews.items():
        if name not in unused:
            continue
        if pr is not None and pr not in closed:
            if len(closed) == MAX_PR_CHECKS:
                print("PR check budget reached, other previews retained.")
                break
            closed[pr] = api.retired(pr, cutoff)
        if pr is None or closed[pr]:
            selected.append(name)
        if len(selected) == MAX_DELETIONS:
            break
    return selected


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument(
        "--apply", action="store_true", help="Delete up to five verified unused versions"
    )
    parser.add_argument("--grace-days", default=60, type=int)
    args = parser.parse_args()
    print("Apply requested" if args.apply else "Report only")
    try:
        api = GitHub(
            os.getenv("GITHUB_REPOSITORY"), os.getenv("GITHUB_TOKEN"), os.getenv("BOT_TOKEN")
        )
        cleanup(api, dt.datetime.now(dt.UTC), args.grace_days, args.apply)
    except Incomplete as exc:
        print(f"::warning::Cleanup stopped. {exc}")
        return 2 if args.apply else 0
    except (
        OSError,
        ValueError,
        TypeError,
        KeyError,
        AttributeError,
        OverflowError,
        subprocess.SubprocessError,
        http.client.HTTPException,
        ET.ParseError,
    ) as exc:
        # Never echo HTTP bodies, remote output, paths, command arguments or environment.
        print(f"::warning::Cleanup stopped. Incomplete verification ({type(exc).__name__})")
        return 2 if args.apply else 0
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
