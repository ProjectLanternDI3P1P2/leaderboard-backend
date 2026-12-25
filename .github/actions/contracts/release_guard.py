"""Verify the restored application graph and describe the DLLs expected in its image."""

import hashlib
import json
import os
import re
import subprocess
import sys
from pathlib import Path
from xml.etree import ElementTree

from contract_versions import PRODUCERS, STABLE
from sync_contracts import dependencies


def declared_versions(root):
    projects = {
        str(path): path.read_text(encoding="utf-8-sig")
        for path in root.glob("*/*.csproj")
        if not path.stem.endswith(".Test")
    }
    pins = dependencies(projects)
    owners = [Path(p).stem for p in projects if Path(p).stem in PRODUCERS]
    if len(owners) != 1 or owners[0] in pins:
        raise ValueError("Expected one local contract project and external NuGet dependencies")
    owner = owners[0]
    project = ElementTree.fromstring(projects[str(root / owner / f"{owner}.csproj")])
    pins[owner] = project.findtext("PropertyGroup/Version", "")
    for package, version in pins.items():
        if not STABLE.fullmatch(version):
            raise ValueError(f"{package} {version}: application releases require stable contracts")
    return owner, pins


def dll_digest(assets, library, name, version, runtime):
    # Hash the actual NuGet runtime asset, never a reference assembly or a test output.
    directory = f"{name.lower()}/{version}"
    if library["path"] != directory:
        raise ValueError(f"Unexpected NuGet path for {name}")
    paths = [path for path in runtime if path.endswith(f"/{name}.dll")]
    if len(paths) != 1 or Path(paths[0]).is_absolute() or ".." in Path(paths[0]).parts:
        raise ValueError(f"Expected one runtime DLL for {name}")
    for folder in assets["packageFolders"]:
        dll = Path(folder) / directory / paths[0]
        if dll.is_file() and dll.stat().st_size:
            return hashlib.sha256(dll.read_bytes()).hexdigest()
    raise ValueError(f"Missing restored DLL for {name} {version}")


def expected_contracts(root):
    owner, pins = declared_versions(root)
    app = owner.removesuffix(".Contracts") + ".Presentation"
    assets = json.loads((root / app / "obj/project.assets.json").read_text(encoding="utf-8-sig"))
    if len(assets["targets"]) != 1:
        raise ValueError(f"{app}: expected one deployment target")
    target = next(iter(assets["targets"].values()))
    expected = {}
    for key, entry in target.items():
        name, _, version = key.partition("/")
        if name not in PRODUCERS:
            continue
        if name in expected or pins.get(name) != version:
            raise ValueError(f"{app}: resolved {key}, expected {pins.get(name, 'no dependency')}")
        library = assets["libraries"][key]
        kind = "project" if name == owner else "package"
        if entry["type"] != kind or library["type"] != kind:
            raise ValueError(f"{name} must be a {kind}")
        # The local contract is compiled inside Docker, so its bytes do not exist at restore.
        contract = {"version": version}
        if name != owner:
            contract["sha256"] = dll_digest(assets, library, name, version, entry["runtime"])
        expected[name] = contract
    if pins.keys() != expected.keys():
        raise ValueError(
            f"{app}: missing runtime contracts {sorted(pins.keys() - expected.keys())}"
        )
    return expected


def must_restore(mode, version, tags):
    if mode not in {"ci", "release", "delivery"} or not re.fullmatch(r"\d+\.\d+\.\d+", version):
        raise ValueError("Invalid application version or delivery phase")
    # Contract-only promotions may need preview pins. The application version changes
    # only in its Release Please PR. Until its tag exists, require a clean restore.
    return mode == "delivery" or f"v{version}" not in tags


def require_published_sources(root):
    """Do not ship code that still calls itself the previous contract version."""
    owner, pins = declared_versions(root)
    prefix = "leaderboard-contracts" if owner == "Leaderboard.Contracts" else "contracts"
    tag = f"refs/tags/{prefix}-v{pins[owner]}"
    subprocess.run(["git", "merge-base", "--is-ancestor", tag, "HEAD"], check=True)
    files = subprocess.check_output(
        ["git", "diff", "--name-only", tag, "HEAD", "--", owner], text=True
    ).splitlines()
    if any(not f.lower().endswith(".md") for f in files):
        raise ValueError(
            f"{owner} differs from {tag}. Publish the contract before the application."
        )


if __name__ == "__main__" and sys.argv[1:] == ["--plan"]:
    version = json.loads(Path(".release-please-manifest.json").read_text())["."]
    tags = subprocess.check_output(["git", "tag", "--merged", "HEAD", "-l", "v*"], text=True)
    restore = must_restore(os.environ["CONTRACT_PHASE"], version, tags.splitlines())
    if restore:
        require_published_sources(Path.cwd())
    with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as stream:
        print(f"restore={str(restore).lower()}", file=stream)
elif __name__ == "__main__":
    result = json.dumps(expected_contracts(Path.cwd()), sort_keys=True, separators=(",", ":"))
    print(f"Verified application contracts: {result}")
    if output := os.environ.get("GITHUB_OUTPUT"):
        with open(output, "a", encoding="utf-8") as stream:
            print(f"expected_contracts={result}", file=stream)
