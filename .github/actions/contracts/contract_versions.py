"""Resolve verified Lantern contract packages from GitHub's NuGet v3 feed."""

import base64
import io
import json
import os
import re
import zipfile
import zlib
from http.client import HTTPException
from typing import NamedTuple
from urllib.error import HTTPError
from urllib.parse import urlsplit
from urllib.request import HTTPRedirectHandler, Request, build_opener
from xml.etree import ElementTree

OWNER = "ProjectLanternDI3P1P2"
# PackageBaseAddress/3.0.0 of the organization's GitHub NuGet feed.
BASE = f"https://nuget.pkg.github.com/{OWNER}/download"
PRODUCERS = {
    f"{service}.Contracts": f"{service.lower()}-backend"
    for service in ("Combat", "Dungeon", "Leaderboard", "Player", "Reward")
}

# NuGet version numbers and GitHub identifiers contain only ASCII digits.
MANAGED_TAG = re.compile(r"([1-9]\d*)\.(1\.0-(?:e|preview)|0\.0-preview)\.[1-9]\d*", re.ASCII)
PR = re.compile(r"([1-9]\d*)\.0\.0-pr([1-9]\d*)\.([1-9]\d*)", re.ASCII)
# Explicit preview tags accept the existing non-PR labels. Only the documented preview conventions and
# generated PR labels participate in automatic promotion.
MANUAL = re.compile(
    r"(?:0|[1-9]\d*)\.(?:0|[1-9]\d*)\.(?:0|[1-9]\d*)-"
    r"(?!pr\d+\.)[a-z][a-z0-9-]*\.[1-9]\d*",
    re.ASCII,
)
STABLE = re.compile(r"[1-9]\d*\.0\.0", re.ASCII)
MAX_BYTES = 16 * 1024 * 1024


class RegistryError(RuntimeError):
    """The registry or its package could not be verified."""


class SchemaMismatch(RegistryError):
    """A stable release exists but requires an independent compatibility check."""

    def __init__(self, package: str, current: str, version: str):
        self.version = version
        super().__init__(
            f"{package} {version} has different .proto sources from {current}. "
            "Verify compatibility before promotion."
        )


class Package(NamedTuple):
    commit: str
    sources: dict[str, bytes]
    release_notes: str = ""


class _HttpsRedirects(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        target = urlsplit(newurl)
        if target.scheme != "https" or not target.hostname or target.username is not None:
            raise RegistryError("Refusing an unsafe NuGet redirect.")
        return super().redirect_request(req, fp, code, msg, headers, newurl)


def _require_package(package: str) -> None:
    if package not in PRODUCERS:
        raise RegistryError("Unsupported contract package.")


def _require_version(version: str) -> None:
    if len(version) > 128 or not any(fmt.fullmatch(version) for fmt in (MANUAL, PR, STABLE)):
        raise RegistryError("Unsupported contract version.")


def _metadata(xml: bytes, package: str, version: str) -> tuple[str, str]:
    root = ElementTree.fromstring(xml)
    metadata = root.findall("{*}metadata")
    if root.tag.split("}")[-1] != "package" or len(metadata) != 1:
        raise RegistryError("Invalid NuGet manifest.")
    for key, expected in (("id", package), ("version", version)):
        fields = metadata[0].findall("{*}" + key)
        if len(fields) != 1 or fields[0].text != expected:
            raise RegistryError(f"Unexpected {key} for {package} {version}.")

    repos = metadata[0].findall("{*}repository")
    if len(repos) != 1:
        raise RegistryError("Expected one producer repository.")
    repo = repos[0]
    expected = f"https://github.com/{OWNER}/{PRODUCERS[package]}"
    commit = repo.get("commit", "")
    if (
        repo.get("type") != "git"
        or repo.get("url", "").removesuffix(".git") != expected
        or not re.fullmatch(r"[a-f0-9]{40}", commit)
        or commit == "0" * 40
    ):
        raise RegistryError(f"Invalid producer metadata for {package} {version}.")
    return commit, metadata[0].findtext("{*}releaseNotes", "")


def inspect_package(data: bytes, package: str, version: str) -> Package:
    """Verify a local build or registry archive without extracting files to disk."""
    _require_package(package)
    _require_version(version)
    if len(data) > MAX_BYTES:
        raise RegistryError("Oversized NuGet package.")
    try:
        with zipfile.ZipFile(io.BytesIO(data)) as archive:
            names = archive.namelist()
            if (
                len({name.casefold() for name in names}) != len(names)
                or sum(item.file_size for item in archive.infolist()) > MAX_BYTES
                or any(
                    "\\" in name or name.startswith("/") or ".." in name.split("/")
                    for name in names
                )
            ):
                raise RegistryError("Invalid or oversized NuGet archive.")
            manifests = [name for name in names if name.lower().endswith(".nuspec")]
            if manifests != [f"{package}.nuspec"]:
                raise RegistryError("Expected a single matching NuGet manifest.")
            commit, notes = _metadata(archive.read(manifests[0]), package, version)
            if not archive.read(f"lib/net10.0/{package}.dll").startswith(b"MZ"):
                raise RegistryError("Invalid contract assembly.")
            sources = {}
            for name in names:
                if not name.lower().endswith(".proto"):
                    continue
                if not re.fullmatch(r"proto/[^/]+\.proto", name):
                    raise RegistryError("Unexpected contract source path.")
                sources[name] = archive.read(name)
            if not sources or not all(body.strip() for body in sources.values()):
                raise RegistryError("Missing or empty Protobuf sources.")
            return Package(commit, sources, notes)
    except RegistryError:
        raise
    except (
        zipfile.BadZipFile,
        LookupError,
        ElementTree.ParseError,
        OSError,
        ValueError,
        RuntimeError,
        EOFError,
        zlib.error,
    ):
        raise RegistryError(f"Invalid NuGet package for {package} {version}.") from None


class Registry:
    """One verification session. Cache only the version indexes and verified sources."""

    def __init__(self):
        self._opener = build_opener(_HttpsRedirects())
        self._indexes: dict[str, set[str]] = {}
        self._packages: dict[tuple[str, str], Package] = {}

    def _get(self, path: str) -> bytes:
        token = os.environ.get("GITHUB_TOKEN")
        if not token:
            raise RegistryError("GITHUB_TOKEN is required to read GitHub Packages.")
        actor = os.environ.get("GITHUB_ACTOR") or "github-actions"
        credentials = base64.b64encode(f"{actor}:{token}".encode()).decode("ascii")
        request = Request(f"{BASE}/{path}")
        # A package download can redirect to a signed storage URL. Authenticate
        # only the initial request and never print a URL or response body.
        request.add_unredirected_header("Authorization", "Basic " + credentials)
        try:
            with self._opener.open(request, timeout=30) as response:
                data = response.read(MAX_BYTES + 1)
        except HTTPError as error:
            raise RegistryError(f"NuGet request failed (HTTP {error.code}).") from None
        except (HTTPException, OSError, ValueError):
            raise RegistryError("NuGet request failed.") from None
        if len(data) > MAX_BYTES:
            raise RegistryError("NuGet response exceeds the size limit.")
        return data

    def versions(self, package: str) -> set[str]:
        _require_package(package)
        if package not in self._indexes:
            try:
                versions = json.loads(self._get(f"{package.lower()}/index.json"))["versions"]
            except (ValueError, KeyError, TypeError):
                raise RegistryError("Invalid NuGet version index.") from None
            if not isinstance(versions, list) or not all(
                isinstance(v, str) and len(v) <= 128 for v in versions
            ):
                raise RegistryError("Invalid NuGet version list.")
            self._indexes[package] = set(versions)
        return self._indexes[package].copy()

    def package(self, package: str, version: str) -> Package:
        _require_package(package)
        _require_version(version)
        key = (package, version)
        if key not in self._packages:
            slug = package.lower()
            data = self._get(f"{slug}/{version}/{slug}.{version}.nupkg")
            self._packages[key] = inspect_package(data, package, version)
        return self._packages[key]

    def commit(self, package: str, version: str) -> str:
        """Return the producer commit declared by a verified package."""
        return self.package(package, version).commit

    def next_stable(self, package: str, current: str) -> str | None:
        """Release Please increments contract majors. Review each step independently."""
        _require_package(package)
        if len(current) > 128 or not STABLE.fullmatch(current):
            raise RegistryError("Expected an existing stable pin.")
        target = f"{int(current.split('.')[0]) + 1}.0.0"
        if target not in self.versions(package):
            return None
        self.package(package, target)
        return target

    def stable(self, package: str, current: str) -> str | None:
        """Promote only to the release-please major targeted by this preview."""
        _require_package(package)
        if len(current) > 128:
            raise RegistryError("Invalid contract pin.")
        if match := MANAGED_TAG.fullmatch(current):
            major = int(match[1]) + int(match[2].startswith("1."))
        elif match := PR.fullmatch(current):
            major = int(match[1])
        else:
            return None
        version = f"{major}.0.0"
        if version not in self.versions(package):
            return None
        if self.package(package, current).sources != self.package(package, version).sources:
            raise SchemaMismatch(package, current, version)
        return version

    def preview(self, package: str, pr: int) -> str | None:
        """Select the highest numeric major and run number for this producer PR only."""
        if type(pr) is not int or pr <= 0:
            raise RegistryError("Expected a positive pull request number.")
        candidates = [
            (int(match[1]), int(match[3]), version)
            for version in self.versions(package)
            if (match := PR.fullmatch(version)) and match[2] == str(pr)
        ]
        if not candidates:
            return None
        version = max(candidates)[2]
        self.package(package, version)
        return version
