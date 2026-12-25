"""Verify the public Protobuf surface before publishing a contract package."""

import hashlib
import json
import os
import re
import subprocess
from pathlib import Path
from tempfile import TemporaryDirectory
from xml.etree import ElementTree

from contract_versions import MANUAL, STABLE
from preview import TAG, git, project_for

# Public Linux x86_64 asset and its digest from
# https://api.github.com/repos/bufbuild/buf/releases/tags/v1.76.0
BUF_URL = "https://github.com/bufbuild/buf/releases/download/v1.76.0/buf-Linux-x86_64"
BUF_SHA256 = "a5207dc47826c273d84ce310b803e802c44d5de7d00e999ab3f240905696a0b8"
TAG_ROOT = "refs/tags/"


def pr_baseline(head, pr):
    base = pr["base"]
    if base["ref"] not in ("dev", "main") or not re.fullmatch("[0-9a-f]{40}", base["sha"]):
        raise ValueError("Unexpected contract PR target")
    # A preview builds the exact PR head. Ordinary CI may use GitHub's merge commit.
    if head != pr["head"]["sha"]:
        parents = git("show", "-s", "--format=%P", head).decode().split()
        if parents != [base["sha"], pr["head"]["sha"]]:
            raise ValueError("Expected the PR head or its test merge")
    return base["sha"]


def latest_stable(prefix):
    tags = git("tag", "--merged", "origin/main", "--sort=-version:refname", "-l", prefix + "*")
    for name in tags.decode().splitlines():
        if STABLE.fullmatch(name[len(prefix) :]):
            return TAG_ROOT + name
    raise ValueError("Missing stable baseline on main")


def baseline(project, head, event, ref):
    """PR target, latest stable for manual previews, preceding stable for releases."""
    if pr := event.get("pull_request"):
        return pr_baseline(head, pr)

    prefix = "leaderboard-contracts-v" if project == "Leaderboard.Contracts" else "contracts-v"
    if not ref.startswith(TAG_ROOT) or git("rev-parse", ref + "^{commit}").decode().strip() != head:
        raise ValueError("Expected checkout of the pushed contract tag")
    tag = ref.removeprefix(TAG_ROOT)
    if tag.startswith(TAG) and MANUAL.fullmatch(tag[len(TAG) :]):
        return latest_stable(prefix)

    version = tag[len(prefix) :]
    if not tag.startswith(prefix) or not STABLE.fullmatch(version):
        raise ValueError("Unexpected stable contract tag")
    git("merge-base", "--is-ancestor", head, "origin/main")
    xml = ElementTree.fromstring(git("show", f"{head}:{project}/{project}.csproj"))
    if xml.findtext(".//Version") != version:
        raise ValueError("Stable tag must match the contract project version")
    # All five projects use always-bump-major. Never compare a release with itself
    # or silently fall back to an older baseline if a tag is missing.
    previous = f"{TAG_ROOT}{prefix}{int(version.split('.')[0]) - 1}.0.0"
    git("merge-base", "--is-ancestor", previous, head)
    return previous


def protos(project, revision):
    root = f"{project}/Protos/"
    sources = {}
    for row in git("ls-tree", "-rz", revision, "--", root).split(b"\0"):
        if not row.lower().endswith(b".proto"):
            continue
        metadata, path = row.decode().split("\t", 1)
        name = path.removeprefix(root)
        if not metadata.startswith("100644 blob ") or not re.fullmatch(r"[\w.-]+\.proto", name):
            raise ValueError(f"Expected a regular Protobuf file in {root}")
        sources[name] = metadata.split()[2]
    if not sources:
        raise ValueError(f"No Protobuf sources in {revision}:{root}")
    return sources


def check_exports(project, head, sources):
    # A .proto left in Git but removed from the DLL or NuGet archive is also a deletion.
    xml = ElementTree.fromstring(git("show", f"{head}:{project}/{project}.csproj"))
    expected = {"Protos/" + name for name in sources}
    compiled = {p.get("Include", "").replace("\\", "/") for p in xml.iter("Protobuf")}
    packed = {
        p.get("Include", "").replace("\\", "/")
        for p in xml.iter("None")
        if p.get("Pack") == "true" and p.get("PackagePath") == "proto"
    }
    if compiled != expected or packed != expected:
        raise ValueError("Compile and pack exactly the public .proto files in the contract project")


def install_buf(binary):
    subprocess.run(
        [
            "curl",
            "--fail",
            "--silent",
            "--show-error",
            "--location",
            "--proto",
            "=https",
            "--proto-redir",
            "=https",
            "--retry",
            "2",
            "--max-time",
            "90",
            "-o",
            binary,
            BUF_URL,
        ],
        check=True,
    )
    with binary.open("rb") as stream:
        if hashlib.file_digest(stream, "sha256").hexdigest() != BUF_SHA256:
            raise ValueError("Unexpected Buf binary digest")
    binary.chmod(0o700)


def compare(before, after):
    if before == after:
        print("Unchanged Protobuf sources")
        return
    with TemporaryDirectory() as directory:
        root = Path(directory)
        for label, sources in (("base", before), ("candidate", after)):
            # Only materialize tracked blobs. No symlinks, PR-provided Buf config or plugins.
            folder = root / label
            folder.mkdir()
            (folder / "buf.yaml").write_text('{"version":"v2","breaking":{"use":["FILE"]}}')
            for name, blob in sources.items():
                (folder / name).write_bytes(git("cat-file", "blob", blob))
        binary = root / "buf"
        install_buf(binary)
        subprocess.run(
            [binary, "breaking", "candidate", "--against", "base", "--disable-symlinks"],
            cwd=root,
            env={"BUF_CACHE_DIR": str(root / "cache"), "HOME": str(root)},
            check=True,
            timeout=90,
        )


def main():
    project = project_for(os.environ["GITHUB_REPOSITORY"])
    head = git("rev-parse", "HEAD").decode().strip()
    event = json.loads(Path(os.environ["GITHUB_EVENT_PATH"]).read_text())
    base = baseline(project, head, event, os.environ["GITHUB_REF"])
    print(f"Checking {project} at {head} against {base}", flush=True)
    sources = protos(project, head)
    check_exports(project, head, sources)
    compare(protos(project, base), sources)


if __name__ == "__main__":
    main()
