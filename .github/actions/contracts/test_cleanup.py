"""Retention policy tests with synthetic GitHub metadata and no external network."""

import datetime as dt
import io
import os
import subprocess
import unittest
from contextlib import redirect_stdout
from pathlib import Path
from unittest.mock import patch

import cleanup as c

NOW = dt.datetime(2027, 1, 1, tzinfo=dt.UTC)
OLD = NOW - dt.timedelta(days=61)
FRESH = NOW - dt.timedelta(days=59)
REPO = f"{c.ORG}/leaderboard-backend"
AUTO = "6.0.0-pr72.245"
LOT = "5.1.0-e.4"
STABLE = "6.0.0"
VERSIONS = {AUTO: (101, OLD), LOT: (102, OLD), STABLE: (103, OLD)}
HEAD = b"a" * 40
REFS = {
    "refs/heads/dev": HEAD,
    "refs/heads/main": HEAD,
    "refs/tags/v1.0.0": HEAD,
    "refs/pull/42/head": HEAD,
}


class PolicyTests(unittest.TestCase):
    def test_only_exact_preview_series_with_matching_stable_and_grace_period(self):
        for other in (
            "6.0.0",
            "6.0.0-rc.3",
            "6.1.0-pr72.245",
            "6.0.0-pr0.1",
            "6.0.0-pr72.245+xyz",
            "5.1.0-e.04",
            "5.1.0-E.4",
            "5.1.0",
        ):
            versions = {**VERSIONS, other: (110, OLD)}
            self.assertEqual(dict(c.candidates(versions, FRESH)), {AUTO: 72, LOT: None})
        for altered in ({STABLE: (103, FRESH)}, {STABLE: (103, FRESH + dt.timedelta(seconds=1))}):
            self.assertFalse(
                dict(c.candidates({**VERSIONS, **altered}, NOW - dt.timedelta(days=60)))
            )
        self.assertFalse(dict(c.candidates({LOT: (101, OLD), "5.1.0": (102, OLD)}, NOW)))
        self.assertEqual(dict(c.candidates({**VERSIONS, LOT: (102, NOW)}, OLD)), {AUTO: 72})

    def test_private_project_and_script_references_are_preserved(self):
        manifest = b'<Project><PackageReference Include="Leaderboard.Contracts" PrivateAssets="all" Version="[5.1.0-e.&#52;]"/></Project>'
        for file in (
            b"dotnet pack /p:PackageVersion=" + AUTO.encode(),
            AUTO.upper().encode("utf-16"),
        ):
            unused = {LOT, AUTO, "7.0.0-pr1.1"}
            with patch.object(
                c, "blobs", return_value=[({"manifest"}, manifest), ({"file"}, file)]
            ):
                c.protect(Path("."), REPO, REFS, "Leaderboard.Contracts", unused)
            self.assertEqual(unused, {"7.0.0-pr1.1"})

    def test_indirect_references_block_except_the_isolated_local_pack_check(self):
        template = (
            '<Project><PackageReference Include="Leaderboard.Contracts" Version="{}" /></Project>'
        )
        local = template.format("[$(ContractsVersion)]").encode()
        with self.assertRaises(c.Incomplete):
            list(c.check_manifest(local, "Leaderboard.Contracts", False))
        self.assertEqual([], list(c.check_manifest(local, "Leaderboard.Contracts", True)))
        for unresolved in ("$(OtherVersion)", "6.*", "[5.0.0,7.0.0)", ""):
            with self.assertRaises(c.Incomplete):
                list(
                    c.check_manifest(
                        template.format(unresolved).encode(), "Leaderboard.Contracts", True
                    )
                )
        path = b"scripts/contracts/Consumer/Consumer.csproj"
        self.assertEqual("local-check", c.manifest_kind(REPO, path))
        self.assertEqual("manifest", c.manifest_kind(f"{c.ORG}/player-backend", path))

    def test_neither_missing_tokens_nor_unknown_owner_can_authorize_changes(self):
        for env in (
            {},
            {"GITHUB_REPOSITORY": "other/repo", "GITHUB_TOKEN": "fixture", "BOT_TOKEN": "fixture"},
        ):
            with (
                patch.dict(os.environ, env, clear=True),
                patch("sys.argv", ["cleanup.py", "--apply"]),
                patch.object(c.http.client, "HTTPSConnection") as remote,
                redirect_stdout(io.StringIO()),
            ):
                self.assertEqual(2, c.main())
                remote.assert_not_called()


class ApiTests(unittest.TestCase):
    def setUp(self):
        self.api = c.GitHub(REPO, "package-fixture", "read-fixture")

    def test_active_package_inventory_checks_linked_repository_and_timestamps(self):
        package = {
            "name": self.api.package,
            "package_type": "nuget",
            "repository": {"full_name": REPO},
        }
        row = {"name": LOT, "id": 12, "created_at": OLD.isoformat(), "updated_at": NOW.isoformat()}
        with patch.object(self.api, "request", side_effect=[package, [row]]) as request:
            self.assertEqual({LOT: (12, NOW)}, self.api.versions())
            self.assertIn("state=active", request.call_args.args[0])
        package["repository"]["full_name"] = "elsewhere/leaderboard-backend"
        with (
            patch.object(self.api, "request", return_value=package),
            self.assertRaises(c.Incomplete),
        ):
            self.api.versions()

    def test_inactive_or_duplicate_versions_do_not_count_as_a_published_replacement(self):
        package = {
            "name": self.api.package,
            "package_type": "nuget",
            "repository": {"full_name": REPO},
        }
        row = {
            "name": STABLE,
            "id": 12,
            "created_at": OLD.isoformat(),
            "updated_at": NOW.isoformat(),
        }
        for records in ([row, row], [{**row, "state": "deleted"}]):
            with (
                patch.object(self.api, "request", side_effect=[package, records]),
                self.assertRaises(c.Incomplete),
            ):
                self.api.versions()

    def test_pagination_is_bounded(self):
        with patch.object(self.api, "request", side_effect=[list(range(100)), [100]]) as request:
            self.assertEqual(list(range(101)), list(self.api.pages("/x?state=open")))
            self.assertIn("&page=2", request.call_args.args[0])
        with (
            patch.object(self.api, "request", return_value=list(range(100))),
            self.assertRaises(c.Incomplete),
        ):
            list(self.api.pages("/x?state=open"))

    def test_closed_and_merged_pr_or_open_and_recent(self):
        for state, closed, expected in (
            ("open", None, False),
            ("closed", OLD, True),
            ("closed", NOW, False),
        ):
            pr = {
                "state": state,
                "number": 72,
                "base": {"repo": {"full_name": REPO}},
                "closed_at": closed.isoformat() if closed else None,
            }
            with patch.object(self.api, "request", return_value=pr):
                self.assertEqual(expected, self.api.retired(72, FRESH))

    @patch("cleanup.http.client.HTTPSConnection")
    def test_no_redirect_or_permission_fallback_and_no_bot_writes(self, connection):
        transport = connection.return_value
        for code in (302, 401, 403, 404, 429, 500):
            transport.getresponse.return_value.status = code
            with self.assertRaises(c.Incomplete):
                self.api.request("/repos/" + REPO)
        self.assertEqual(
            "Bearer read-fixture", transport.request.call_args.kwargs["headers"]["Authorization"]
        )
        with self.assertRaises(c.Incomplete):
            self.api.request(self.api.path, delete=True)
        transport.getresponse.return_value.status = 204
        self.api.request(self.api.path + "/versions/12", delete=True)
        self.assertEqual(
            "Bearer package-fixture", transport.request.call_args.kwargs["headers"]["Authorization"]
        )
        self.assertEqual("DELETE", transport.request.call_args.args[0])

    @patch("cleanup.subprocess.run")
    def test_git_uses_private_environment_without_persisting_credentials(self, run):
        c.git(Path("."), "fetch", "https://github.com/" + REPO, token="read-fixture")
        args, kwargs = run.call_args
        self.assertNotIn("read-fixture", repr(args))
        self.assertNotIn("Authorization", repr(args))
        self.assertEqual("0", kwargs["env"]["GIT_TERMINAL_PROMPT"])
        self.assertEqual("false", kwargs["env"]["GIT_CONFIG_VALUE_1"])
        self.assertNotIn("GITHUB_TOKEN", kwargs["env"])
        self.assertEqual(subprocess.DEVNULL, kwargs["stderr"])

    @patch("cleanup.git")
    def test_fork_and_bot_heads_are_fetched_and_verified(self, git):
        pull = {
            "state": "open",
            "number": 42,
            "user": {"type": "Bot"},
            "base": {"repo": {"full_name": REPO}},
            "head": {"repo": {"full_name": "fork/repo"}, "sha": HEAD.decode()},
        }
        listing = b"".join(sha + b"\t" + ref.encode() + b"\n" for ref, sha in REFS.items())
        git.side_effect = [b"", b"", listing, listing.replace(b"refs/pull/42", b"refs/pull/43")]
        with patch.object(self.api, "pages", return_value=[pull]):
            self.assertEqual(REFS, c.snapshot(self.api, REPO, Path(".")))
            self.assertIn("+refs/pull/42/head:refs/pull/42/head", git.call_args_list[1].args)
            with self.assertRaises(c.Incomplete):
                c.snapshot(self.api, REPO, Path("."), refresh=True)

    @patch("cleanup.git")
    def test_blob_reader_deduplicates_heads_and_rejects_submodules(self, git):
        tree = b"100644 blob " + HEAD + b"\tDirectory.Packages.props\0"
        git.side_effect = [
            tree,
            b"4\n",
            HEAD + b" blob 4\ntest\n",
            tree.replace(b"100644", b"160000"),
        ]
        self.assertEqual([({"manifest"}, b"test")], list(c.blobs(Path("."), REPO, REFS)))
        with self.assertRaises(c.Incomplete):
            list(c.blobs(Path("."), REPO, REFS))


class RunTests(unittest.TestCase):
    def setUp(self):
        self.api = c.GitHub(REPO, "package-fixture", "read-fixture")
        self.request = self.enterContext(patch.object(self.api, "request"))
        self.versions = self.enterContext(patch.object(self.api, "versions", return_value=VERSIONS))
        self.retired = self.enterContext(patch.object(self.api, "retired", return_value=True))
        self.snapshot = self.enterContext(patch.object(c, "snapshot", return_value=REFS))
        self.blobs = self.enterContext(patch.object(c, "blobs", return_value=[]))
        self.enterContext(redirect_stdout(io.StringIO()))

    def test_default_dry_run_and_incomplete_inventories_never_delete(self):
        c.cleanup(self.api, NOW)
        self.assertEqual(list(c.PACKAGES), [call.args[1] for call in self.snapshot.call_args_list])
        with self.assertRaises(c.Incomplete):
            c.cleanup(self.api, NOW, days=59, apply=True)
        self.snapshot.side_effect = [REFS] * 5 + [{}]
        with self.assertRaises(c.Incomplete):
            c.cleanup(self.api, NOW, apply=True)
        self.request.assert_not_called()

    def test_package_change_or_reopened_pull_keeps_all_candidates(self):
        self.versions.side_effect = [VERSIONS, {}]
        with self.assertRaises(c.Incomplete):
            c.cleanup(self.api, NOW, apply=True)
        self.versions.side_effect = None
        self.retired.side_effect = [True, False]
        with self.assertRaises(c.Incomplete):
            c.cleanup(self.api, NOW, apply=True)
        self.request.assert_not_called()

    def test_apply_only_removes_the_verified_unused_version_by_id(self):
        self.blobs.side_effect = [[], [], [], [], [({"file"}, LOT.encode())]]
        c.cleanup(self.api, NOW, apply=True)
        self.request.assert_called_once_with(self.api.path + "/versions/101", delete=True)
        self.assertEqual(10, self.snapshot.call_count)
        self.assertEqual(2, self.versions.call_count)

    def test_active_pr_and_shared_release_tag_keep_both_versions(self):
        self.retired.return_value = False
        self.blobs.return_value = [({"file"}, LOT.encode())]
        c.cleanup(self.api, NOW, apply=True)
        self.request.assert_not_called()

    def test_batch_and_request_budgets_are_hard_limits(self):
        previews = {f"6.0.0-pr72.{i}": 72 for i in range(1, 200)}
        self.assertEqual(c.MAX_DELETIONS, len(c.select(self.api, previews, set(previews), NOW)))
        self.retired.assert_called_once()
        self.api.remaining = 1
        with self.assertRaises(c.Incomplete):
            c.cleanup(self.api, NOW, apply=True)
        self.request.assert_not_called()


if __name__ == "__main__":
    unittest.main()
