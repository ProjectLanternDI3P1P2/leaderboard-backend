import json
import os
import unittest
from contextlib import chdir
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

import promotions as promote
from contract_versions import OWNER
from preview import git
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
            promote.object_id("--unrecognized")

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


class ProducerPromotionTest(unittest.TestCase):
    contract = "Reward.Contracts/Reward.Contracts.csproj"
    application = "Reward.Application/Reward.Application.csproj"
    infrastructure = "Reward.Infrastructure/Reward.Infrastructure.csproj"
    presentation = "Reward.Presentation/Reward.Presentation.csproj"
    tests = "Reward.Test/Reward.Test.csproj"
    proto = "Reward.Contracts/Protos/reward.proto"

    def setUp(self):
        project = (
            '\ufeff<Project>\r\n  <ItemGroup>\r\n'
            '    <!-- <PackageReference Include="Google.Protobuf" Version="3.37.0" /> -->\r\n'
            '    <PackageReference Include="Google.Protobuf" '
            'Version="3.37.0" Aliases="Proto" />\r\n'
            '    <PackageReference Include="Other" Version="1.0.0" />\r\n'
            '  </ItemGroup>\r\n</Project>\r\n'
        )
        self.before = {
            self.contract: '<Project><Version>15.0.0</Version><ItemGroup>'
            '<PackageReference Include="Google.Protobuf" Version="3.37.0" />'
            '<PackageReference Include="Grpc.Core.Api" Version="2.85.0" />'
            '</ItemGroup></Project>',
            self.application: project,
            self.infrastructure: project,
            self.presentation: project.replace(
                'Version="3.37.0" Aliases', 'Version="3.38.0" Aliases'
            ),
            self.tests: '<Project><PackageReference Include="Other" Version="1.0.0" /></Project>',
            self.proto: 'syntax = "proto3";',
        }
        self.after = {
            path: text.replace('Version="3.37.0"', 'Version="3.37.1"')
            .replace('Version="1.0.0"', 'Version="2.0.0"')
            for path, text in self.before.items()
        }
        self.expected = {self.contract: self.after[self.contract]}
        for path in (self.application, self.infrastructure):
            self.expected[path] = self.before[path].replace(
                'Version="3.37.0" Aliases', 'Version="3.37.1" Aliases'
            )

    def test_reward_138_keeps_main_projects_and_only_aligns_shared_dependencies(self):
        self.after["Reward.Application/Feature.cs"] = "unrelated application feature"
        self.after["Reward.New/Reward.New.csproj"] = self.after[self.application]
        self.after[self.proto] += "\nmessage Reward {}"
        self.expected[self.proto] = self.after[self.proto]
        plan = promote.producer_promotion("Reward", self.before, self.after)
        self.assertEqual(plan.changes, self.expected)
        self.assertEqual(plan.branch, "automation/promote/reward-contracts-from-15.0.0")
        self.assertIsNone(promote.producer_promotion("Reward", self.after, self.after))

    def test_align_new_contract_dependencies_only_where_already_referenced(self):
        self.before[self.application] = self.before[self.application].replace(
            "Other", "New.Package"
        )
        self.after[self.contract] = self.after[self.contract].replace(
            "</ItemGroup>", '<PackageReference Include="New.Package" Version="2.0.0" /></ItemGroup>'
        )
        self.expected[self.contract] = self.after[self.contract]
        self.expected[self.application] = self.before[self.application].replace(
            'Version="3.37.0" Aliases', 'Version="3.37.1" Aliases'
        ).replace('Version="1.0.0"', 'Version="2.0.0"')
        plan = promote.producer_promotion("Reward", self.before, self.after)
        self.assertEqual(plan.changes, self.expected)

    def test_do_not_promote_application_only_dependency_changes(self):
        self.after[self.contract] = self.before[self.contract]
        self.assertIsNone(promote.producer_promotion("Reward", self.before, self.after))

    def test_literal_versions_compare_numerically_and_preserve_reference_metadata(self):
        required = {"google.protobuf": "3.10.0"}
        for old, new in (
            ("3.9.9", "3.10.0"),
            ("[3.9.9]", "[3.10.0]"),
            ("3.10", "3.10"),
            ("3.10.0.1", "3.10.0.1"),
        ):
            with self.subTest(version=old):
                text = (
                    "<Project><PackageReference\n  Include='google.protobuf'\n"
                    f"  Version = '{old}' PrivateAssets='all'></PackageReference></Project>"
                )
                self.assertEqual(
                    promote.align_dependencies(text, required),
                    text.replace(f"Version = '{old}'", f"Version = '{new}'"),
                )

    def test_ambiguous_related_versions_require_manual_alignment(self):
        for value in ("$(ProtobufVersion)", "[3.0,4.0)", "3.*", "3.37.1-preview.1", ""):
            with self.subTest(version=value):
                text = (
                    '<Project><PackageReference Include="Google.Protobuf" '
                    f'Version="{value}" /></Project>'
                )
                with self.assertRaisesRegex(ValueError, "literal stable version"):
                    promote.align_dependencies(text, {"google.protobuf": "3.37.1"})
                with self.assertRaises(ValueError):
                    promote.contract_dependencies(text)
        text = '<Project><PackageReference Include="Other" Version="$(OtherVersion)" /></Project>'
        self.assertEqual(promote.align_dependencies(text, {"google.protobuf": "3.37.1"}), text)

    def test_refuse_version_overrides_conflicts_and_incompatible_exact_pins(self):
        text = (
            '<Project><PackageReference Include="Google.Protobuf" Version="3.37.0" '
            'VersionOverride="3.37.0" /></Project>'
        )
        for project in (
            text,
            text.replace(
                'VersionOverride="3.37.0" />',
                '><VersionOverride>3.37.0</VersionOverride></PackageReference>',
            ),
        ):
            with self.subTest(project=project):
                with self.assertRaises(ValueError):
                    promote.align_dependencies(project, {"google.protobuf": "3.37.1"})
                with self.assertRaises(ValueError):
                    promote.contract_dependencies(project)
        with self.assertRaises(ValueError):
            promote.align_dependencies(
                self.before[self.presentation], {"google.protobuf": "[3.37.1]"}
            )
        duplicate = self.before[self.contract].replace(
            "</ItemGroup>",
            '<PackageReference Include="Google.Protobuf" Version="3.38.0" /></ItemGroup>',
        )
        with self.assertRaises(ValueError):
            promote.contract_dependencies(duplicate)

    def test_main_proposal_reads_consumer_projects_from_real_git_history(self):
        self.enterContext(chdir(self.enterContext(TemporaryDirectory())))
        git("init", "-q")

        def commit(files):
            for name, text in files.items():
                path = Path(name)
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(text.encode())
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

        main = commit(self.before)
        head = commit(self.after)
        plan = promote.main_proposal("Reward", head, main)
        self.assertEqual(plan.changes, self.expected)
        self.assertEqual(
            promote.main_proposal("Reward", head, main).title,
            plan.title,
        )
