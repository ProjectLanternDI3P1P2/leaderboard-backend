import json
import os
import unittest
from unittest.mock import patch

import promotions as promote
from contract_versions import OWNER
from release_guard import must_restore

REPO = f"{OWNER}/combat-backend"
PROJECT = "Combat.Infrastructure/Combat.Infrastructure.csproj"
PACKAGE = "Reward.Contracts"


def files(version):
    flag = "" if "-" not in version else " -p:PackageVersion=" + version
    return {
        "contracts.json": json.dumps(
            {
                "service": "Combat",
                "dependencies": {PACKAGE: {"version": version, "projects": {"Infrastructure": {}}}},
            },
            indent=2,
        )
        + "\n",
        "Dockerfile.dev": f"RUN dotnet pack {PACKAGE}/{PACKAGE}.csproj{flag} -c Release",
        PROJECT: f'<Project><PackageReference Include="{PACKAGE}" Version="[{version}]" /></Project>',
    }


class PromotionTest(unittest.TestCase):
    def test_reject_non_commit_revisions_and_unexpected_options(self):
        with self.assertRaises(ValueError):
            promote.load_files("dev")
        with self.assertRaises(ValueError):
            promote.git("ls-tree", "--unrecognized")

    def test_release_timing(self):
        for mode in ("ci", "release"):
            self.assertFalse(must_restore(mode, "1.0.0", ["v1.0.0"]))
            self.assertTrue(must_restore(mode, "1.1.0", ["v1.0.0", "contracts-v1.1.0"]))
        self.assertTrue(must_restore("delivery", "1.0.0", ["v1.0.0"]))
        with self.assertRaises(ValueError):
            must_restore("wrong", "1.0.0", [])

    def test_promote_only_stable_versions_not_unrelated_changes(self):
        target = files("12.1.0-e.1")
        development = files("13.0.0")
        development[PROJECT] = development[PROJECT].replace(
            "<Project>", "<Project><!-- unrelated -->"
        )
        planned = promote.pin_promotion(target, development)
        self.assertEqual(target | planned.changes, files("13.0.0"))
        self.assertTrue(planned.branch.startswith("automation/promote/"))
        self.assertNotEqual(planned.title, promote.pin_promotion(target, files("14.0.0")).title)
        self.assertIsNone(promote.pin_promotion(target, target))
        self.assertIsNone(promote.pin_promotion(files("13.0.0"), files("13.0.0")))
        self.assertIsNone(promote.pin_promotion(files("13.0.0"), files("14.0.0-pr22.9")))
        self.assertIsNone(promote.pin_promotion({}, development))
        old, new = files("12.0.0"), files("13.0.0")
        with self.assertRaises(ValueError):
            promote.pin_promotion(new, old)

    def test_contract_sources_only(self):
        project = "Combat.Contracts/Combat.Contracts.csproj"
        proto = "Combat.Contracts/Protos/service.proto"
        before = {project: "<Project><Version>1.0.0</Version></Project>", proto: "old"}
        after = before | {proto: "new", "Combat.Contracts/README.md": "note"}
        plan = promote.producer_promotion("Combat", before, after)
        self.assertEqual(plan.changes, {proto: "new"})
        self.assertIsNone(promote.producer_promotion("Combat", after, after))
        after[project] = after[project].replace("1.0.0", "2.0.0")
        self.assertIsNone(promote.producer_promotion("Combat", before, after))
        with self.assertRaises(ValueError):
            promote.producer_promotion("Combat", before, {project: before[project]})

    @patch.object(promote.sync, "api")
    def test_preview_requires_one_label_on_internal_ready_pr(self, api):
        item = {
            "number": 123,
            "head": {"repo": {"full_name": f"{OWNER}/reward-backend"}},
            "draft": False,
            "labels": [{"name": "contracts:preview"}],
        }
        api.return_value = [
            item | {"draft": True},
            item | {"head": {"repo": None}},
            item | {"labels": []},
        ]
        self.assertIsNone(promote.selected_preview(PACKAGE))
        api.return_value.append(item)
        self.assertEqual(promote.selected_preview(PACKAGE), 123)
        api.return_value.append(item | {"number": 456})
        with self.assertRaises(ValueError):
            promote.selected_preview(PACKAGE)

    @patch.object(promote.sync, "reconcile")
    @patch.object(promote, "selected_preview", return_value=123)
    @patch.object(promote, "Registry")
    def test_discover_only_after_publication_and_prioritize_stable(
        self, registry, select, reconcile
    ):
        selected = registry.return_value
        selected.next_stable.return_value = "13.0.0"
        promote.discover(REPO, files("12.0.0"))
        select.assert_not_called()
        selected.next_stable.return_value = None
        selected.preview.return_value = None
        promote.discover(REPO, files("12.0.0"))
        reconcile.assert_not_called()
        selected.preview.return_value = "13.0.0-pr123.1"
        promote.discover(REPO, files("12.0.0"))
        self.assertEqual(reconcile.call_args.args[-1], 123)

    @patch.object(promote.sync, "propose_changes")
    @patch.dict(os.environ, {"DRY_RUN": "true"})
    def test_dry_runs_do_not_create_pull_requests(self, propose):
        promote.Proposal("name", "title", {"path": "content"}).open(REPO, "sha", "dev")
        propose.assert_not_called()
