"""Propose isolated contract changes. Never promote unrelated dev work to main."""

import base64
import hashlib
import json
import os
import re
import subprocess
from dataclasses import dataclass
from functools import lru_cache
from pathlib import Path
from xml.etree import ElementTree

import contract_graph as graph
import sync_contracts as sync
from contract_versions import OWNER, PRODUCERS, STABLE, Registry

VERSION_ATTRIBUTE = re.compile(r"(\bVersion\s*=\s*)([\"'])(.*?)\2", re.DOTALL)


def literal_version(value):
    """Compare literal NuGet versions without guessing properties or version ranges."""
    exact = value.startswith("[") and value.endswith("]")
    version = value[1:-1] if exact else value
    if not re.fullmatch(r"[0-9]+(?:\.[0-9]+){0,3}", version):
        raise ValueError(f"Dependency alignment needs a literal stable version: {value!r}")
    parts = tuple(map(int, version.split(".")))
    return parts + (0,) * (4 - len(parts)), version, exact


def reference_version(ref):
    if ref.get("VersionOverride") is not None or any(
        child.tag.rsplit("}", 1)[-1] in {"Version", "VersionOverride"} for child in ref
    ):
        raise ValueError("Dependency alignment needs a single Version attribute")
    return ref.get("Version", "")


def contract_dependencies(text):
    versions = {}
    for ref in ElementTree.fromstring(text).iter():
        if ref.tag.rsplit("}", 1)[-1] != "PackageReference":
            continue
        name, value = ref.get("Include"), reference_version(ref)
        if not name or not re.fullmatch(r"[A-Za-z0-9_.-]+", name):
            raise ValueError("Contract dependencies need literal Include and Version attributes")
        literal_version(value)
        name = name.lower()
        if versions.setdefault(name, value) != value:
            raise ValueError(f"Conflicting contract dependency versions for {name}")
    return versions


def align_dependencies(text, required):
    """Raise existing direct references to the contract's minimum, preserving project bytes."""

    def align(match):
        tag = match[0]
        if tag.startswith("<!--"):
            return tag
        ref = ElementTree.fromstring(tag if tag.endswith("/>") else tag[:-1] + "/>")
        name = (ref.get("Include") or ref.get("Update") or "").lower()
        if name not in required:
            return tag
        current, _, pinned = literal_version(ref.get("Version", ""))
        target, version, _ = literal_version(required[name])
        if current >= target:
            return tag
        value = f"[{version}]" if pinned else version
        return VERSION_ATTRIBUTE.sub(lambda m: m[1] + m[2] + value + m[2], tag, count=1)

    updated = sync.REFERENCE.sub(align, text)
    # Verify complete elements too: an override or an unsupported XML layout must stop promotion.
    for ref in ElementTree.fromstring(updated).iter():
        name = (ref.get("Include") or ref.get("Update") or "").lower()
        if ref.tag.rsplit("}", 1)[-1] == "PackageReference" and name in required:
            current, _, _ = literal_version(reference_version(ref))
            target, _, exact = literal_version(required[name])
            if current < target or (exact and current != target):
                raise ValueError(f"Cannot automatically align {name} with {required[name]}")
    return updated


def checkout_sha():
    return subprocess.check_output(["git", "rev-parse", "HEAD"], text=True).strip()


def object_id(value):
    if not re.fullmatch(r"[a-f0-9]{40}", value):
        raise ValueError("Expected a complete Git object id")
    return value


@lru_cache(maxsize=8)
def tree(revision):
    """List a commit by full SHA. No branch names or paths enter the command."""
    raw = subprocess.check_output(
        ["git", "ls-tree", "-rz", "--end-of-options", object_id(revision)]
    )
    entries = {}
    for entry in raw.decode().split("\0"):
        if entry:
            attributes, path = entry.split("\t", 1)
            entries[path] = attributes
    return entries


def read_file(revision, path):
    # Use the path only for dictionary lookup. Send just the blob id on stdin.
    attributes = tree(revision)[path]
    if not attributes.startswith("100644 blob "):
        raise ValueError(f"Expected a regular contract file at {path}")
    blob = object_id(attributes.split()[2])
    raw = subprocess.check_output(["git", "cat-file", "--batch"], input=(blob + "\n").encode())
    header, _, content = raw.partition(b"\n")
    if header != f"{blob} blob {len(content) - 1}".encode():
        raise ValueError("Incomplete Git blob")
    return content[:-1].decode()


def load_files(rev, folder=""):
    """Read blobs only. No checkout or execution of the proposed branch."""
    if folder and folder not in PRODUCERS:
        raise ValueError("Expected an official contract project")
    if folder:
        paths = [path for path in tree(rev) if path.startswith(folder + "/")]
    else:
        paths = [
            path
            for path in tree(rev)
            if path in (graph.MANIFEST, sync.DOCKERFILE)
            or (path.count("/") == 1 and path.endswith(".csproj"))
        ]
    return {path: read_file(rev, path) for path in paths}


@dataclass
class Proposal:
    branch: str
    title: str
    changes: dict

    def __post_init__(self):
        # A second producer commit can change the proposal without moving its main base.
        revision = hashlib.sha256(json.dumps(self.changes, sort_keys=True).encode()).hexdigest()[
            :10
        ]
        self.title += f" ({revision})"

    def open(self, repo, base, base_ref):
        print(f"{repo}: {self.title} ({sorted(self.changes)})")
        if os.environ.get("DRY_RUN") != "true":
            sync.propose_changes(
                repo,
                base,
                self.branch,
                self.title,
                "Mise à jour générée depuis les déclarations de contrats validées sur dev. "
                "La CI et les revues habituelles restent requises.",
                self.changes,
                base_ref=base_ref,
            )


def producer_promotion(service, released, development):
    """Promote contract sources and the minimum dependency edits needed by main's projects."""
    folder = service + ".Contracts"
    project = f"{folder}/{folder}.csproj"

    def version(files):
        return ElementTree.fromstring(files[project]).findtext(".//Version")

    if version(released) != version(development):
        print("Waiting for the release back-merge")
        return None
    changed = {
        path: content
        for path, content in development.items()
        if path.startswith(folder + "/")
        and path.endswith((".csproj", ".cs", ".proto", ".props", ".targets"))
        and released.get(path) != content
    }
    if any(path.startswith(folder + "/") for path in released.keys() - development.keys()):
        raise ValueError("Contract deletions need a reviewed manual promotion")
    if not changed:
        return None
    required = contract_dependencies(development[project])
    for path, text in released.items():
        if path.endswith(".csproj") and not path.startswith(folder + "/"):
            updated = align_dependencies(text, required)
            if updated != text:
                changed[path] = updated
    return Proposal(
        f"automation/promote/{service.lower()}-contracts-from-{version(released)}",
        f"feat(contracts): promote {folder} to main",
        changed,
    )


def pin_promotion(released, development):
    # Reapply only version edits to the target files. Do not copy entire projects from dev.
    if graph.MANIFEST not in released:
        print("Waiting for the first promotion of the workflow and contracts.json to main")
        return None
    current, wanted = sync.dependencies(released), sync.dependencies(development)
    if not all(STABLE.fullmatch(v) for v in wanted.values()):
        print("Wait for stable versions of all dev dependencies")
        return None
    files = released.copy()
    for package, version in sorted(current.items()):
        target = wanted.get(package)
        if not target or target == version:
            continue
        if int(target.split(".")[0]) < int(version.split(".")[0]):
            raise ValueError("Refusing to downgrade a main dependency")
        files.update(sync.update(files, package, version, target))
    edits = {p: new for p, new in files.items() if new != released[p]}
    if not edits or not all(STABLE.fullmatch(v) for v in sync.dependencies(files).values()):
        return None
    # Keep one branch for all promotions from this set of pins, even if dev advances.
    digest = hashlib.sha256(json.dumps(current, sort_keys=True).encode()).hexdigest()[:12]
    return Proposal(
        f"automation/promote/stable-contracts-{digest}",
        "fix(deps): promote stable contracts to main",
        edits,
    )


def main_proposal(service, head, main):
    folder = service + ".Contracts"
    ancestor = subprocess.check_output(
        ["git", "merge-base", "--end-of-options", object_id(main), object_id(head)], text=True
    ).strip()
    if ancestor != main:
        print("Waiting for dev to contain main")
        return None
    released, development = load_files(main), load_files(head)
    return producer_promotion(
        service, released | load_files(main, folder), development | load_files(head, folder)
    ) or pin_promotion(released, development)


def compose_proposal(data):
    repo = f"{OWNER}/frontend-game"
    base = sync.api(f"repos/{repo}/git/ref/heads/dev")["object"]["sha"]
    blob = sync.api(f"repos/{repo}/contents/{graph.COMPOSE}?ref={base}")
    content = base64.b64decode(blob["content"]).decode()
    updated = graph.render_compose(content, data)
    if updated != content:
        name = data["service"].lower()
        digest = hashlib.sha256(",".join(data["dependencies"]).encode()).hexdigest()[:12]
        Proposal(
            f"automation/compose/{name}-{digest}",
            f"build(contracts): align {name} contexts to dev",
            {graph.COMPOSE: updated},
        ).open(repo, base, "dev")


def selected_preview(package):
    """One explicit opt-in on the producer PR, never adopt an arbitrary development build."""
    repo = f"{OWNER}/{PRODUCERS[package]}"
    pulls = sync.api(f"repos/{repo}/pulls?state=open&base=dev&per_page=100")
    if len(pulls) == 100:
        raise ValueError("Incomplete producer PR list")
    eligible = [
        p["number"]
        for p in pulls
        if not p["draft"]
        and (p["head"]["repo"] or {}).get("full_name") == repo
        and any(label["name"] == "contracts:preview" for label in p["labels"])
    ]
    if len(eligible) > 1:
        raise ValueError(
            f"Multiple producers selected for {package}. Keep one contracts:preview label."
        )
    return eligible[0] if eligible else None


def discover(repo, files):
    registry = Registry()
    for package, version in sync.dependencies(files).items():
        if not STABLE.fullmatch(version) or registry.next_stable(package, version):
            continue
        number = selected_preview(package)
        if number and registry.preview(package, number):
            sync.reconcile(repo, files, {package: version}, number)


def main():
    repo = os.environ["GITHUB_REPOSITORY"]
    head = os.environ["GITHUB_SHA"]
    data = graph.parse(Path(graph.MANIFEST).read_text())
    service = data["service"]
    if (
        repo != f"{OWNER}/{PRODUCERS[service + '.Contracts']}"
        or os.environ["GITHUB_REF"] != "refs/heads/dev"
        or checkout_sha() != head
    ):
        raise ValueError("Expected the owning repository and its dev checkout")
    graph.generate(Path.cwd())
    sync.main()
    if os.environ.get("PREVIEW"):
        return
    base = subprocess.check_output(["git", "rev-parse", "origin/main"], text=True).strip()
    if proposal := main_proposal(service, head, base):
        proposal.open(repo, base, "main")
    compose_proposal(data)
    discover(repo, sync.consumer_files())


if __name__ == "__main__":
    main()
