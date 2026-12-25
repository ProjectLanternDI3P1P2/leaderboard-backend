import json
import os
import unittest
from unittest.mock import patch

import merge_contracts as merge
from test_promotions import PACKAGE, PROJECT, files

REPO = "ProjectLanternDI3P1P2/reward-backend"
TIP = "a" * 40
DEV = "b" * 40


def proposal(base="dev"):
    names = merge.CHECKS.copy()
    if base == "dev":
        names.update(
            {
                "preview / build",
                "preview / tests",
                "SonarCloud Code Analysis",
                "SonarQube Cloud scan",
            }
        )
    checks = [{"name": n, "conclusion": "SUCCESS"} for n in names]
    checks.append({"name": "preview / comment", "conclusion": "SKIPPED"})
    commit = {
        "oid": TIP,
        "author": {"user": {"login": merge.BOT}},
        "statusCheckRollup": {
            "state": "SUCCESS",
            "contexts": {"nodes": checks, "pageInfo": {"hasNextPage": False}},
        },
    }
    return {
        "state": "OPEN",
        "headRefOid": TIP,
        "isDraft": False,
        "author": {"login": merge.BOT},
        "reviewDecision": "APPROVED",
        "mergeStateStatus": "CLEAN",
        "mergeable": "MERGEABLE",
        "baseRefName": base,
        "headRepository": {"nameWithOwner": REPO},
        "baseRef": {"target": {"oid": DEV}},
        "commits": {"nodes": [{"commit": commit}]},
        "headRefName": "automation/contracts/reward.contracts-from-12.0.0",
        "title": "build(deps): update Reward.Contracts from 12.0.0 to 13.0.0",
    }


class MergeTests(unittest.TestCase):
    def test_require_approved_fresh_clean_full_checks(self):
        pull = proposal()
        self.assertTrue(merge.reviewed(REPO, pull))
        self.assertTrue(merge.reviewed(REPO, proposal("main")))
        for key, value in {
            "reviewDecision": "REVIEW_REQUIRED",
            "state": "CLOSED",
            "mergeStateStatus": "BLOCKED",
            "author": {"login": "contributor"},
            "headRepository": None,
            "isDraft": True,
            "headRefOid": DEV,
            "mergeable": "UNKNOWN",
        }.items():
            with self.subTest(key=key):
                self.assertFalse(merge.reviewed(REPO, pull | {key: value}))
        contexts = pull["commits"]["nodes"][0]["commit"]["statusCheckRollup"]["contexts"]
        contexts["pageInfo"]["hasNextPage"] = True
        self.assertFalse(merge.reviewed(REPO, pull))
        contexts["pageInfo"]["hasNextPage"] = False
        for result in ("FAILURE", "SKIPPED", "CANCELLED", None):
            contexts["nodes"][0]["conclusion"] = result
            self.assertFalse(merge.reviewed(REPO, pull))
        contexts["nodes"].pop(0)
        self.assertFalse(merge.reviewed(REPO, pull))

    @patch.object(merge.sync, "candidate", return_value="13.0.0")
    @patch.object(merge, "load_files")
    def test_reconstruct_update_from_base(self, load, candidate):
        load.side_effect = lambda revision: files("12.0.0" if revision == DEV else "13.0.0")
        pull = proposal()
        expected = merge.dependency_edits(pull, DEV, TIP)
        self.assertEqual(files("12.0.0") | expected, files("13.0.0"))
        self.assertIn(PROJECT, expected)
        self.assertFalse(merge.dependency_edits(pull | {"title": "other"}, DEV, TIP))
        candidate.return_value = None
        self.assertFalse(merge.dependency_edits(pull, DEV, TIP))

    @patch.object(merge, "read_file")
    def test_only_contract_release_and_no_additional_files(self, git):
        branch = "release-please--branches--main--components--"
        self.assertFalse(
            merge.release_edits("Reward", branch + "dotnet-backend-template", DEV, TIP)
        )
        git.side_effect = [
            json.dumps({PACKAGE: "12.0.0"}),
            json.dumps({PACKAGE: "13.0.0"}),
            "## [13.0.0]\n## [12.0.0]",
            "## [12.0.0]",
            "<Version>12.0.0</Version>",
        ]
        edits = merge.release_edits("Reward", branch + "contracts", DEV, TIP)
        self.assertEqual(len(edits), 3)
        with patch.object(merge, "tree", side_effect=[{}, {**edits, "unexpected-file": "blob"}]):
            self.assertFalse(merge.same_tree(DEV, TIP, edits))

    @patch.dict(os.environ, {"GITHUB_REF": "refs/heads/dev", "DRY_RUN": "false"})
    @patch.object(merge, "checkout_sha", return_value=DEV)
    @patch.object(merge, "reproducible", return_value=True)
    @patch.object(merge, "snapshot")
    @patch.object(merge.sync, "api")
    def test_recheck_before_one_sha_bound_merge(self, api, snapshot, reproduce, git):
        item = {
            "number": 123,
            "user": {"login": merge.BOT},
            "head": {"ref": proposal()["headRefName"]},
        }
        start = [{"login": merge.BOT}, [item, item], {"object": {"sha": DEV}}]
        api.side_effect = start + [{"merged": True, "sha": "merged"}]
        snapshot.side_effect = [proposal(), proposal()]
        merge.run(REPO, "Reward", DEV)
        api.assert_called_with(
            f"repos/{REPO}/pulls/123/merge", "PUT", sha=TIP, merge_method="merge"
        )
        self.assertEqual(api.call_count, 4)
        api.reset_mock()
        api.side_effect = start
        snapshot.side_effect = [proposal(), proposal() | {"reviewDecision": "CHANGES_REQUESTED"}]
        merge.run(REPO, "Reward", DEV)
        self.assertEqual(api.call_count, 3)
        with patch.dict(os.environ, {"DRY_RUN": "true"}), self.assertRaises(ValueError):
            merge.run(REPO, "Reward", DEV)
