"""Contract baselines and exports. Set LANTERN_TEST_BUF to also run real Buf fixtures."""

import json
import os
import shutil
import subprocess
import unittest
from contextlib import chdir
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

import compatibility as check
from preview import git

PROJECT = "Leaderboard.Contracts"
TAG = "leaderboard-contracts-v"
SOURCE = """
syntax = "proto3";
package leaderboard.v1;
message Score { int32 value = 1; }
message Reply {}
service Ranking { rpc Set(Score) returns (Reply); }
"""


class CompatibilityTest(unittest.TestCase):
    def setUp(self):
        self.enterContext(chdir(self.enterContext(TemporaryDirectory())))
        git("init", "-q")
        self.proto = Path(PROJECT, "Protos", "score.proto")
        self.proto.parent.mkdir(parents=True)
        self.proto.write_text(SOURCE)
        self.project = Path(PROJECT, PROJECT + ".csproj")
        self.project.write_text(
            '<Project><Version>6.0.0</Version><Protobuf Include="Protos\\score.proto"/>'
            '<None Include="Protos/score.proto" Pack="true" PackagePath="proto"/></Project>'
        )
        self.base = self.commit()
        git("tag", TAG + "6.0.0")
        self.proto.write_text(SOURCE.replace("int32 value = 1;", "int32 value = 1; string id = 2;"))
        self.project.write_text(self.project.read_text().replace("6.0.0", "7.0.0"))
        self.head = self.commit()
        git("update-ref", "refs/remotes/origin/main", self.head)

    def commit(self):
        git("add", ".")
        git(
            "-c",
            "user.name=CI",
            "-c",
            "user.email=ci@example.org",
            "commit",
            "-qm",
            "test",
            "--no-gpg-sign",
        )
        return git("rev-parse", "HEAD").decode().strip()

    def test_pull_request_targets_and_checkout(self):
        merged = (
            git(
                "-c",
                "user.name=CI",
                "-c",
                "user.email=ci@example.org",
                "commit-tree",
                "HEAD^{tree}",
                "-p",
                self.base,
                "-p",
                self.head,
                "-m",
                "test merge",
            )
            .decode()
            .strip()
        )
        for branch in ("dev", "main"):
            event = {
                "pull_request": {
                    "base": {"sha": self.base, "ref": branch},
                    "head": {"sha": self.head},
                }
            }
            self.assertEqual(check.baseline(PROJECT, self.head, event, ""), self.base)
            self.assertEqual(check.baseline(PROJECT, merged, event, ""), self.base)
            with self.assertRaisesRegex(ValueError, "PR head"):
                check.baseline(PROJECT, self.base, event, "")

    def test_manual_preview_filters_other_tags_and_uses_latest_stable(self):
        git("tag", "v90.0.0")
        git("tag", "contracts-v50.0.0")
        git("tag", "contracts-preview-v7.0.0-preview.1")
        ref = "refs/tags/contracts-preview-v7.0.0-preview.1"
        base = check.baseline(PROJECT, self.head, {}, ref)
        self.assertEqual(base, "refs/tags/" + TAG + "6.0.0")

    def test_release_uses_previous_major_even_when_rerun_after_newer_tags(self):
        git("tag", TAG + "7.0.0")
        git("tag", TAG + "8.0.0")
        ref = "refs/tags/" + TAG
        self.assertEqual(check.baseline(PROJECT, self.head, {}, ref + "7.0.0"), ref + "6.0.0")
        with self.assertRaisesRegex(ValueError, "match"):
            check.baseline(PROJECT, self.head, {}, ref + "8.0.0")
        with self.assertRaisesRegex(ValueError, "checkout"):
            check.baseline(PROJECT, self.head, {}, ref + "6.0.0")

    def test_normal_contract_tag_and_wrong_tag_prefix(self):
        git("tag", "contracts-v6.0.0", self.base)
        Path("Reward.Contracts").mkdir()
        shutil.copy(self.project, "Reward.Contracts/Reward.Contracts.csproj")
        head = self.commit()
        git("update-ref", "refs/remotes/origin/main", head)
        git("tag", "contracts-v7.0.0")
        ref = "refs/tags/contracts-v7.0.0"
        with self.assertRaisesRegex(ValueError, "Unexpected stable"):
            check.baseline(PROJECT, head, {}, ref)
        self.assertEqual(
            check.baseline("Reward.Contracts", head, {}, ref), "refs/tags/contracts-v6.0.0"
        )

    def test_require_complete_exports_even_for_unchanged_sources(self):
        sources = check.protos(PROJECT, self.head)
        check.check_exports(PROJECT, self.head, sources)
        self.project.write_text(self.project.read_text().replace('Pack="true"', 'Pack="false"'))
        unpacked = self.commit()
        with self.assertRaisesRegex(ValueError, "Compile and pack"):
            check.check_exports(PROJECT, unpacked, sources)
        self.proto.unlink()
        missing = self.commit()
        with self.assertRaisesRegex(ValueError, "No Protobuf"):
            check.protos(PROJECT, missing)

    def test_reject_symlinks(self):
        self.proto.unlink()
        self.proto.symlink_to("../elsewhere")
        linked = self.commit()
        with self.assertRaisesRegex(ValueError, "regular Protobuf"):
            check.protos(PROJECT, linked)

    @patch("compatibility.install_buf")
    def test_unchanged_skips_tool_and_changed_uses_strict_isolated_config(self, install):
        before = check.protos(PROJECT, self.base)
        check.compare(before, before)
        install.assert_not_called()

        def fake_buf(binary):
            root = binary.parent
            config = json.loads((root / "candidate/buf.yaml").read_text())
            self.assertEqual(config["breaking"]["use"], ["FILE"])
            self.assertEqual((root / "base/score.proto").read_text(), SOURCE)
            self.assertEqual((root / "candidate/score.proto").read_bytes(), self.proto.read_bytes())
            binary.write_text('#!/bin/sh\ntest "$1" = breaking && exit 7\n')
            binary.chmod(0o700)

        install.side_effect = fake_buf
        after = check.protos(PROJECT, self.head)
        with self.assertRaises(subprocess.CalledProcessError) as error:
            check.compare(before, after)
        self.assertEqual(error.exception.returncode, 7)

    @patch("compatibility.subprocess.run")
    def test_reject_unverified_binary(self, run):
        binary = Path("buf")
        binary.write_bytes(b"unexpected response")
        with self.assertRaisesRegex(ValueError, "digest"):
            check.install_buf(binary)
        self.assertFalse(os.access(binary, os.X_OK))

    @unittest.skipUnless(os.environ.get("LANTERN_TEST_BUF"), "requires a local Buf executable")
    def test_buf_accepts_addition_and_rejects_breaking_edits(self):
        def copy_buf(path):
            shutil.copy(os.environ["LANTERN_TEST_BUF"], path)

        self.enterContext(patch("compatibility.install_buf", side_effect=copy_buf))
        before = check.protos(PROJECT, self.base)
        check.compare(before, check.protos(PROJECT, self.head))
        for old, new in [
            ("int32 value = 1;", ""),
            ("value = 1", "value = 2"),
            ("int32 value", "string value"),
            ("returns (Reply)", "returns (Score)"),
            ("rpc Set", "rpc Save"),
        ]:
            with self.subTest(change=new):
                self.proto.write_text(SOURCE.replace(old, new))
                after = check.protos(PROJECT, self.commit())
                with self.assertRaises(subprocess.CalledProcessError):
                    check.compare(before, after)
