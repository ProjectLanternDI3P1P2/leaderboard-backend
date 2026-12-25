"""Offline NuGet fixtures. Run python3 -B -m unittest discover -s .github/actions/contracts."""

import io
import json
import os
import secrets
import unittest
import zipfile
from unittest.mock import Mock, patch
from urllib.error import HTTPError

import contract_versions
from contract_versions import (
    BASE,
    MANAGED_TAG,
    MANUAL,
    OWNER,
    PR,
    PRODUCERS,
    Registry,
    RegistryError,
    SchemaMismatch,
    _HttpsRedirects,
    inspect_package,
)

PACKAGE = "Leaderboard.Contracts"
PREVIEW = "5.1.0-e.3"
STABLE = "6.0.0"
SOURCE = b'syntax = "proto3";\nmessage Score {}\n'
SHA = "a" * 40


def archive(package=PACKAGE, version=PREVIEW, **overrides):
    """Build the same manifest, library and proto layout as dotnet pack."""
    repo = f"https://github.com/{OWNER}/{PRODUCERS[package]}.git"
    manifest = f"""
    <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
      <metadata>
        <id>{overrides.get("id", package)}</id>
        <version>{overrides.get("version_id", version)}</version>
        <releaseNotes>{overrides.get("notes", "")}</releaseNotes>
        <repository type="git" url="{overrides.get("url", repo)}"
                    commit="{overrides.get("commit", SHA)}" />
      </metadata>
    </package>"""
    result = io.BytesIO()
    with zipfile.ZipFile(result, "w", compression=zipfile.ZIP_DEFLATED) as data:
        data.writestr(
            overrides.get("filename", package + ".nuspec"),
            overrides.get("xml", manifest),
        )
        if overrides.get("library", True):
            data.writestr(f"lib/net10.0/{package}.dll", overrides.get("dll", b"MZfixture"))
        for path, body in overrides.get("sources", {"proto/score.proto": SOURCE}).items():
            data.writestr(path, body)
    return result.getvalue()


def package_path(package, version):
    slug = package.lower()
    return f"{slug}/{version}/{slug}.{version}.nupkg"


class VersionsTest(unittest.TestCase):
    def setUp(self):
        self.feed = {}
        self.registry = Registry()
        self.registry._get = Mock(side_effect=self.feed.__getitem__)

    def publish(self, versions, package=PACKAGE):
        self.feed[f"{package.lower()}/index.json"] = json.dumps({"versions": versions}).encode()
        for version in versions:
            self.feed[package_path(package, version)] = archive(package, version)

    def test_manual_tags_exclude_reserved_pr_labels_and_auto_promotion(self):
        manual = "2.3.1-review.8"
        self.assertIsNotNone(MANUAL.fullmatch(manual))
        self.assertIsNone(MANUAL.fullmatch("2.3.1-pr94.8"))
        self.assertIsNone(self.registry.stable(PACKAGE, manual))
        package = inspect_package(archive(version=manual, notes="test"), PACKAGE, manual)
        self.assertEqual(package.release_notes, "test")
        self.assertEqual(package.sources, {"proto/score.proto": SOURCE})

    def test_manual_preview_tag_conventions(self):
        for version in ("5.1.0-preview.2", "6.0.0-preview.1"):
            self.publish([version, STABLE])
            self.registry._indexes.clear()
            self.assertEqual(self.registry.stable(PACKAGE, version), STABLE)

    def test_only_ascii_digits_are_accepted_in_nuget_versions_and_github_numbers(self):
        for pattern, version in (
            (MANAGED_TAG, "5.1.0-e.1\u0660"),
            (MANAGED_TAG, "6.0.0-preview.2\uff11"),
            (MANUAL, "2.3\u0664.1-review.8"),
            (PR, "6.0.0-pr9\u0664.4"),
            (PR, "6.0.0-pr94.4\uff10"),
            (contract_versions.STABLE, "6\u0660.0.0"),
        ):
            with self.subTest(version=version):
                self.assertIsNone(pattern.fullmatch(version))
                self.assertIsNone(self.registry.stable(PACKAGE, version))
                with self.assertRaises(RegistryError):
                    self.registry.package(PACKAGE, version)
        self.registry._get.assert_not_called()

    def test_oversized_pin_is_rejected_before_fetching_the_registry(self):
        pin = "6.0.0-pr94." + "9" * 128
        with self.assertRaises(RegistryError):
            self.registry.stable(PACKAGE, pin)
        self.registry._get.assert_not_called()

    def test_archive_and_uncompressed_content_have_independent_size_limits(self):
        packed = archive(sources={"proto/large.proto": b"x" * 4096})
        with (
            patch.object(contract_versions, "MAX_BYTES", len(packed) - 1),
            self.assertRaisesRegex(RegistryError, "Oversized NuGet package"),
        ):
            inspect_package(packed, PACKAGE, PREVIEW)
        with (
            patch.object(contract_versions, "MAX_BYTES", len(packed)),
            self.assertRaisesRegex(RegistryError, "oversized NuGet archive"),
        ):
            inspect_package(packed, PACKAGE, PREVIEW)

    def test_manifest_and_repository_must_be_present_and_unambiguous(self):
        identity = f"<id>{PACKAGE}</id><version>{PREVIEW}</version>"
        for manifest in (
            "<package/>",
            "<package><metadata/><metadata/></package>",
            f"<package><metadata>{identity}</metadata></package>",
            f"<package><metadata>{identity}<repository/><repository/></metadata></package>",
        ):
            with self.subTest(xml=manifest), self.assertRaises(RegistryError):
                inspect_package(archive(xml=manifest), PACKAGE, PREVIEW)

    def test_existing_lot_and_pr_previews_target_the_same_stable_major(self):
        pr = "6.0.0-pr94.4"
        self.publish(["5.0.0", "7.0.0", pr, STABLE, PREVIEW])
        self.assertEqual(self.registry.stable(PACKAGE, PREVIEW), STABLE)
        self.assertEqual(self.registry.stable(PACKAGE, pr), STABLE)
        self.assertEqual(self.registry.commit(PACKAGE, STABLE), SHA)
        # One index plus three verified archives even when checking provenance again.
        self.assertEqual(self.registry._get.call_count, 4)

    def test_each_contract_requires_its_own_repository(self):
        for package in PRODUCERS:
            with self.subTest(package=package):
                self.publish([PREVIEW, STABLE], package)
                self.feed[package_path(package, STABLE)] = archive(
                    package,
                    STABLE,
                    url=f"https://github.com/{OWNER}/{PRODUCERS[package]}",
                )
                self.assertEqual(self.registry.stable(package, PREVIEW), STABLE)

    def test_never_skip_an_unreleased_major_or_substitute_another_pr(self):
        self.publish(["7.0.0", "6.0.1", "6.0.0-pr941.10", PREVIEW])
        self.assertIsNone(self.registry.stable(PACKAGE, PREVIEW))
        self.assertIsNone(self.registry.stable(PACKAGE, "6.0.0-pr94.4"))
        self.assertIsNone(self.registry.preview(PACKAGE, 94))
        self.registry._get.assert_called_once_with("leaderboard.contracts/index.json")

    def test_next_stable_advances_exactly_one_major_and_verifies_the_package(self):
        self.publish(["8.0.0", "10.0.0-pr88.8", "10.0.0", "11.0.0", "10.1.0-e.1"])
        self.assertIsNone(self.registry.next_stable(PACKAGE, "8.0.0"))
        self.assertEqual(self.registry.next_stable(PACKAGE, "9.0.0"), "10.0.0")
        self.registry._get.assert_called_with(package_path(PACKAGE, "10.0.0"))
        self.assertIsNone(self.registry.next_stable(PACKAGE, "11.0.0"))
        self.feed[package_path(PACKAGE, "11.0.0")] = archive(version="11.0.0", library=False)
        with self.assertRaises(RegistryError):
            self.registry.next_stable(PACKAGE, "10.0.0")
        with self.assertRaises(RegistryError):
            self.registry.next_stable(PACKAGE, PREVIEW)

    def test_stable_and_unrelated_versions_are_not_promotion_requests(self):
        for version in (
            STABLE,
            "5.0.0-e.1",
            "6.0.0-beta.3",
            "6.0.0-pr94.0",
            "6.0.0-pr94.2+local",
        ):
            self.assertIsNone(self.registry.stable(PACKAGE, version))
        for invalid in (0, -1, True):
            with self.assertRaises(RegistryError):
                self.registry.preview(PACKAGE, invalid)
        with self.assertRaises(RegistryError):
            self.registry.preview("../Other.Contracts", 94)
        with self.assertRaises(RegistryError):
            self.registry.commit(PACKAGE, "../other")
        self.registry._get.assert_not_called()

    def test_explicit_opt_in_selects_latest_numeric_build_in_requested_pr(self):
        expected = "10.0.0-pr94.10"
        self.publish(["9.0.0-pr94.99", expected, "10.0.0-pr94.9", "10.0.0-pr940.11", PREVIEW])
        self.assertEqual(self.registry.preview(PACKAGE, 94), expected)
        self.registry._get.assert_called_with(package_path(PACKAGE, expected))

    def test_newest_invalid_preview_cannot_fall_back_to_an_older_build(self):
        newer = "6.0.0-pr94.2"
        self.publish(["6.0.0-pr94.1", newer])
        self.feed[package_path(PACKAGE, newer)] = archive(version=newer, commit="bad")
        with self.assertRaises(RegistryError):
            self.registry.preview(PACKAGE, 94)

    def test_additions_removals_and_byte_changes_require_a_separate_decision(self):
        for sources in (
            {"proto/score.proto": SOURCE, "proto/new.proto": SOURCE},
            {"proto/replaced.proto": SOURCE},
            {"proto/score.proto": SOURCE + b"\n"},
        ):
            with self.subTest(files=list(sources)):
                self.setUp()
                self.publish([PREVIEW, STABLE, "7.0.0"])
                self.feed[package_path(PACKAGE, STABLE)] = archive(
                    version=STABLE, sources=sources, commit="b" * 40
                )
                with self.assertRaises(SchemaMismatch) as mismatch:
                    self.registry.stable(PACKAGE, PREVIEW)
                self.assertEqual(mismatch.exception.version, STABLE)
                self.assertEqual(self.registry.commit(PACKAGE, STABLE), "b" * 40)

    def test_malformed_packages_never_trigger_schema_fallback(self):
        self.publish([PREVIEW, STABLE])
        for invalid in (
            b"not a package",
            archive(filename="Other.Contracts.nuspec"),
            archive(id="Other.Contracts"),
            archive(version_id="5.1.0-e.1"),
            archive(url="https://github.com/other/leaderboard-backend.git"),
            archive(url=f"https://github.com/{OWNER}/combat-backend"),
            archive(commit=""),
            archive(commit="0" * 40),
            archive(library=False),
            archive(dll=b"not an assembly"),
            archive(sources={}),
            archive(sources={"proto/score.proto": b""}),
            archive(sources={"../score.proto": SOURCE}),
            archive(sources={"other/score.proto": SOURCE}),
            archive(sources={"proto/a.proto": SOURCE, "proto/A.proto": SOURCE}),
        ):
            self.feed[package_path(PACKAGE, PREVIEW)] = invalid
            with self.assertRaises(RegistryError) as failure:
                self.registry.stable(PACKAGE, PREVIEW)
            self.assertNotIsInstance(failure.exception, SchemaMismatch)

    def test_invalid_index_is_distinct_from_an_unreleased_version(self):
        for payload in (
            b"{}",
            b"html",
            b'{"versions":"6.0.0"}',
            b'{"versions":[null]}',
        ):
            self.feed["leaderboard.contracts/index.json"] = payload
            with self.assertRaises(RegistryError):
                self.registry.stable(PACKAGE, PREVIEW)


class TransportTest(unittest.TestCase):
    def test_network_failure_does_not_disclose_the_signed_redirect(self):
        registry = Registry()
        registry._opener.open = Mock(side_effect=TimeoutError("temporary signed download URL"))
        with (
            patch.dict(os.environ, GITHUB_TOKEN=secrets.token_urlsafe()),
            self.assertRaises(RegistryError) as failure,
        ):
            registry.versions(PACKAGE)
        self.assertEqual(str(failure.exception), "NuGet request failed.")

    def test_response_size_limit_is_enforced_before_decoding(self):
        registry = Registry()
        registry._opener.open = Mock(return_value=io.BytesIO(b'{"versions":[]}'))
        with (
            patch.dict(os.environ, GITHUB_TOKEN=secrets.token_urlsafe()),
            patch.object(contract_versions, "MAX_BYTES", 10),
            self.assertRaisesRegex(RegistryError, "response exceeds"),
        ):
            registry.versions(PACKAGE)

    def test_only_the_initial_request_is_authenticated(self):
        registry = Registry()
        registry._opener.open = Mock(return_value=io.BytesIO(b'{"versions":[]}'))
        with patch.dict(os.environ, GITHUB_TOKEN=secrets.token_urlsafe()):
            self.assertIsNone(registry.preview(PACKAGE, 94))
        request = registry._opener.open.call_args.args[0]
        self.assertEqual(request.full_url, BASE + "/leaderboard.contracts/index.json")
        self.assertTrue(request.has_header("Authorization"))
        redirects = _HttpsRedirects()
        redirected = redirects.redirect_request(
            request, None, 302, "", {}, "https://objects.githubusercontent.com/file"
        )
        self.assertFalse(redirected.has_header("Authorization"))
        with self.assertRaises(RegistryError):
            redirects.redirect_request(request, None, 302, "", {}, "http://example.test/")

    def test_missing_access_is_reported_without_credentials_or_signed_urls(self):
        registry = Registry()
        value = secrets.token_urlsafe()
        registry._opener.open = Mock(
            side_effect=HTTPError(f"https://example.test/{value}", 403, value, {}, None)
        )
        with patch.dict(os.environ, GITHUB_TOKEN=""):
            with self.assertRaises(RegistryError):
                registry.stable(PACKAGE, PREVIEW)
            registry._opener.open.assert_not_called()
        with (
            patch.dict(os.environ, GITHUB_TOKEN=value),
            self.assertRaises(RegistryError) as failure,
        ):
            registry.stable(PACKAGE, PREVIEW)
        self.assertEqual(str(failure.exception), "NuGet request failed (HTTP 403).")


if __name__ == "__main__":
    unittest.main()
