"""Offline publication tests with real Git history and an in-memory NuGet feed."""

import json
import os
import runpy
import unittest
from contextlib import chdir
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import Mock, patch

import preview
from contract_versions import OWNER, PRODUCERS, Registry
from test_contract_versions import PACKAGE, PREVIEW, SOURCE, archive, package_path

REPOSITORY = f"{OWNER}/{PRODUCERS[PACKAGE]}"
PROJECT = Path(PACKAGE)
VERSION = "6.0.0-pr94.12"


class PreviewTest(unittest.TestCase):
    def setUp(self):
        self.enterContext(chdir(self.enterContext(TemporaryDirectory())))
        preview.git("init", "-q")
        (PROJECT / "Protos").mkdir(parents=True)
        (PROJECT / f"{PACKAGE}.csproj").write_text("<Project><Version>5.0.0</Version></Project>")
        self.proto = PROJECT / "Protos/score.proto"
        self.proto.write_bytes(b"old")
        self.base = self.commit()
        self.pr = {"number": 94, "base": {"sha": self.base, "ref": "dev"}}
        self.proto.write_bytes(SOURCE)
        self.head = self.commit()
        self.digest = preview.fingerprint(PACKAGE, self.head)
        self.feed = {PACKAGE.lower() + "/index.json": b'{"versions":[]}'}

    def commit(self):
        preview.git("add", ".")
        preview.git(
            "-c",
            "user.name=CI",
            "-c",
            "user.email=ci@example.org",
            "commit",
            "-qm",
            "test",
            "--no-gpg-sign",
        )
        return preview.git("rev-parse", "HEAD").decode().strip()

    def registry(self):
        registry = Registry()
        registry._get = Mock(side_effect=self.feed.__getitem__)
        return registry

    def publish(self, version, commit=None, notes=None):
        self.feed[PACKAGE.lower() + "/index.json"] = json.dumps({"versions": [version]}).encode()
        self.feed[package_path(PACKAGE, version)] = archive(
            version=version,
            commit=commit or self.head,
            notes=notes if notes is not None else "sources-sha256:" + self.digest,
        )

    def plan(self, run=12, tag=None):
        return preview.plan(self.registry(), PACKAGE, self.head, None if tag else self.pr, run, tag)

    def test_only_known_producer_repositories(self):
        for package, repo in PRODUCERS.items():
            self.assertEqual(preview.project_for(f"{OWNER}/{repo}"), package)
        for repo in ["fork/leaderboard-backend", REPOSITORY + "-other"]:
            with self.assertRaises(ValueError):
                preview.project_for(repo)

    def test_ci_only_pr_and_reverted_change_skip_without_registry_access(self):
        self.feed.clear()
        Path("preview.py").touch()
        (PROJECT / "README.md").touch()
        self.proto.write_bytes(b"old")
        self.head = self.commit()
        self.assertIsNone(self.plan())

    def test_earlier_unpublished_change_survives_workflow_only_push(self):
        Path("preview.py").touch()
        self.head = self.commit()
        self.assertEqual(self.plan(), preview.Plan(VERSION, self.digest))

    def test_real_contract_edits_require_another_version(self):
        self.publish(VERSION)
        for ext in ["cs", "csproj", "props", "targets", "proto"]:
            path = PROJECT / f"extra.{ext}"
            path.touch()
            self.head = self.commit()
            self.assertEqual(self.plan(13).version, "6.0.0-pr94.13")
            path.unlink()
        self.proto.unlink()
        self.head = self.commit()
        self.assertFalse(self.plan(13).published)

    def test_reuse_published_manual_tag_only_when_ancestor_sources_match(self):
        preview.git("tag", preview.TAG + PREVIEW)
        original = self.head
        Path("preview.py").touch()
        self.head = self.commit()
        self.assertFalse(self.plan().published)  # Tag exists, no matching package.
        self.publish(PREVIEW, commit=original, notes="")
        self.assertEqual(self.plan(), preview.Plan(PREVIEW, self.digest, original))
        self.proto.write_bytes(b"new")
        self.head = self.commit()
        self.assertEqual(self.plan().version, VERSION)

    def test_manual_tags_remain_supported_but_pr_versions_are_reserved(self):
        for version in [PREVIEW, "5.5.1-rc-test.2"]:
            tag = preview.TAG + version
            self.assertEqual(self.plan(tag=tag).version, version)
            self.publish(version, notes="")
            self.assertEqual(self.plan(tag=tag).published, self.head)
        for version in [VERSION, "1.0.0-pr9.1", "5.0.0", "1.0.0-rc.0"]:
            with self.assertRaises(ValueError):
                self.plan(tag=preview.TAG + version)

    def test_rerun_unchanged_sources_and_superseded_workflow(self):
        self.publish(VERSION)
        self.assertEqual(self.plan().published, self.head)
        self.assertIsNone(self.plan(11))
        original = self.head
        (PROJECT / "README.md").touch()
        self.head = self.commit()
        self.assertEqual(self.plan(13), preview.Plan(VERSION, self.digest, original))
        self.assertRaises(ValueError, self.plan)  # Same version against a different commit.

    def test_other_pr_is_not_a_preview_for_this_one(self):
        self.publish("6.0.0-pr940.99")
        self.assertEqual(self.plan(), preview.Plan(VERSION, self.digest))

    def test_refuse_to_guess_next_major_from_an_invalid_stable_version(self):
        (PROJECT / f"{PACKAGE}.csproj").write_text("<Project><Version>preview</Version></Project>")
        self.pr["base"]["sha"] = self.commit()
        self.proto.write_bytes(b"changed")
        self.head = self.commit()
        with self.assertRaisesRegex(ValueError, "Missing stable"):
            self.plan()

    def workflow(self):
        self.pr.update(
            head={"sha": self.head, "repo": {"full_name": REPOSITORY}},
            user={"type": "User"},
            state="open",
        )
        self.event = {"pull_request": self.pr, "sender": {"type": "User"}}
        Path("event").write_text(json.dumps(self.event))
        env = {
            "GITHUB_REPOSITORY": REPOSITORY,
            "GITHUB_EVENT_PATH": "event",
            "RUNNER_TEMP": ".",
            "GITHUB_RUN_NUMBER": "12",
            "GITHUB_REF_NAME": "94/merge",
            "GITHUB_OUTPUT": "out",
            "GITHUB_TOKEN": "offline",
        }
        self.enterContext(patch.dict(os.environ, env))
        self.enterContext(patch("preview.Registry", side_effect=self.registry))

    def test_manual_tag_cli_and_wrong_checkout(self):
        self.workflow()
        Path("event").write_text("{}")
        os.environ.update(
            GITHUB_EVENT_NAME="push", GITHUB_REF_NAME=preview.TAG + PREVIEW, GITHUB_SHA=self.base
        )
        self.assertRaises(ValueError, preview.main, "plan")
        os.environ["GITHUB_SHA"] = self.head
        self.assertRaises(ValueError, preview.main, "comment")
        with (
            patch("contract_versions.Registry", side_effect=self.registry),
            patch("sys.argv", [preview.__file__, "plan"]),
        ):
            runpy.run_path(preview.__file__, run_name="__main__")
        self.assertIn(f"version={PREVIEW}", Path("out").read_text())

    @patch("preview.api")
    def test_plan_propagates_published_commit_and_skips_superseded_workflows(self, api):
        original = self.head
        self.publish(VERSION)
        Path("ci.yaml").touch()
        self.head = self.commit()
        self.workflow()
        api.return_value = self.pr
        os.environ["GITHUB_RUN_NUMBER"] = "11"
        preview.main("plan")
        self.assertFalse(Path("out").exists())
        os.environ["GITHUB_RUN_NUMBER"] = "13"
        preview.main("plan")
        self.assertEqual(
            Path("out").read_text().splitlines(),
            [
                f"project={PACKAGE}",
                f"version={VERSION}",
                f"digest={self.digest}",
                "build=false",
                f"commit={original}",
            ],
        )

    @patch("preview.api")
    @patch("preview.subprocess.call")
    def test_publish_refuses_bad_artifacts_and_writes_outputs_only_on_success(self, push, api):
        self.workflow()
        api.return_value = self.pr
        Path("preview").mkdir()
        path = Path("preview", f"{PACKAGE}.{VERSION}.nupkg")
        valid = {"version": VERSION, "commit": self.head, "notes": "sources-sha256:" + self.digest}
        for bad in [
            {"sources": {"proto/score.proto": b"wrong"}},
            {"notes": ""},
            {"commit": self.base},
        ]:
            path.write_bytes(archive(**(valid | bad)))
            self.assertRaises(ValueError, preview.main, "publish")
        push.assert_not_called()
        path.write_bytes(archive(**valid))
        push.return_value = 1
        self.assertRaises(SystemExit, preview.main, "publish")
        self.assertFalse(Path("out").exists())
        push.reset_mock()
        push.return_value = 0
        preview.main("publish")
        self.assertIn(f"commit={self.head}", Path("out").read_text())
        self.publish(VERSION)
        preview.main("publish")
        push.assert_called_once_with(
            [
                "dotnet",
                "nuget",
                "push",
                str(path),
                "--source",
                preview.FEED,
                "--api-key",
                "offline",
            ],
            cwd=".",
        )

    @patch("preview.api")
    @patch("preview.plan")
    def test_stale_closed_retargeted_or_untrusted_pr_never_reaches_plan(self, plan, api):
        self.workflow()
        for change in [
            {"state": "closed"},
            {"base": {"ref": "main"}},
            {"head": {"sha": self.base}},
        ]:
            api.return_value = self.pr | change
            preview.main("publish")
        for field in [self.pr["user"], self.event["sender"]]:
            field["type"] = "Bot"
            Path("event").write_text(json.dumps(self.event))
            self.assertRaises(ValueError, preview.main, "publish")
            field["type"] = "User"
        self.pr["head"]["repo"]["full_name"] = "fork/leaderboard-backend"
        Path("event").write_text(json.dumps(self.event))
        self.assertRaises(ValueError, preview.main, "publish")
        plan.assert_not_called()

    @patch("preview.subprocess.check_output")
    @patch("preview.git")
    def test_comment_cli_posts_only_on_current_pr_and_links_original_source(self, git, gh):
        self.workflow()
        os.environ.update(VERSION=VERSION, COMMIT=self.base)
        git.return_value = self.head.encode()
        gh.side_effect = [json.dumps(self.pr), "[[]]", "{}"]
        preview.main("comment")
        command = gh.call_args.args[0]
        self.assertEqual(
            command[:5], ["gh", "api", f"repos/{REPOSITORY}/issues/94/comments", "-X", "POST"]
        )
        self.assertIn(f"/commit/{self.base}", command[-1])
        self.assertIn(f'Include="{PACKAGE}" Version="[{VERSION}]"', command[-1])
        self.assertNotIn(self.head, command[-1])

    @patch("preview.api")
    def test_comment_only_updates_our_own_marker_across_pages(self, api):
        user = {"id": 1, "user": {"login": "contributor"}, "body": preview.MARKER}
        bot = {"id": 2, "user": {"login": "github-actions[bot]"}, "body": "Other workflow"}
        args = REPOSITORY, PACKAGE, 94, VERSION, self.head
        api.side_effect = [[[user, bot]], {}]
        preview.comment(*args)
        self.assertIn("POST", api.call_args.args)
        body = api.call_args.args[-1].removeprefix("body=")
        self.assertIn(f'Version="[{VERSION}]"', body)
        bot["body"] = preview.MARKER + " old"
        api.side_effect = [[[user], [bot]], {}]
        preview.comment(*args)
        self.assertIn("PATCH", api.call_args.args)
        self.assertTrue(api.call_args.args[0].endswith("/comments/2"))
        bot["body"] = body
        api.side_effect = [[[bot]]]
        preview.comment(*args)  # Already current, no write.


if __name__ == "__main__":
    unittest.main()
