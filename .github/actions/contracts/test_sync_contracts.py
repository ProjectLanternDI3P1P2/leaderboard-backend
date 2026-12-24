import os
import runpy
import unittest
from unittest.mock import Mock, patch

import sync_contracts as sync
from contract_versions import MANAGED_TAG

PACKAGE = "Combat.Contracts"
PREVIEW = "7.1.0-e.1"
STABLE = "8.0.0"
REPO = "ProjectLanternDI3P1P2/dungeon-backend"
PROJECT = "Dungeon.Infrastructure/Dungeon.Infrastructure.csproj"
BRANCH = "automation/contracts/combat.contracts-from-7.1.0-e.1"


def files(version):
    project = f"""<Project><ItemGroup>
        <!-- <PackageReference Include="Combat.Contracts" Version="[{version}]" /> -->
        <PackageReference Include="Combat.Contracts" Version="[{version}]" Aliases="Combat" />
        <PackageReference Include="Dungeon.Contracts" Version="[{version}]" />
    </ItemGroup></Project>"""
    docker = f"""RUN dotnet pack /combat/Combat.Contracts/Combat.Contracts.csproj \\
    -p:PackageVersion={version} --configuration Release \\
    && dotnet pack Dungeon.Contracts/Dungeon.Contracts.csproj -p:PackageVersion={version}
"""
    return {PROJECT: project, "Test/Test.csproj": project, "Dockerfile.dev": docker}


class SyncTests(unittest.TestCase):
    def test_promote_all_projects_and_only_own_pack_step(self):
        changed = sync.update(files(PREVIEW), PACKAGE, PREVIEW, STABLE)
        self.assertEqual(len(changed), 3)
        self.assertEqual(
            sync.dependencies(changed), {PACKAGE: STABLE, "Dungeon.Contracts": PREVIEW}
        )
        self.assertIn('Version="[8.0.0]" Aliases="Combat"', changed[PROJECT])
        self.assertIn(
            '<!-- <PackageReference Include="Combat.Contracts" Version="[7.1.0-e.1]"',
            changed[PROJECT],
        )
        self.assertEqual(changed["Dockerfile.dev"].count("PackageVersion"), 1)
        self.assertIn(
            f"Dungeon.Contracts.csproj -p:PackageVersion={PREVIEW}", changed["Dockerfile.dev"]
        )

    def test_explicit_preview_can_be_added_again_after_release(self):
        promoted = sync.update(files(PREVIEW), PACKAGE, PREVIEW, STABLE)
        changed = sync.update(promoted, PACKAGE, STABLE, "9.0.0-pr8.2")
        self.assertIn(
            "Combat.Contracts.csproj -p:PackageVersion=9.0.0-pr8.2", changed["Dockerfile.dev"]
        )
        self.assertEqual(sync.dependencies(changed)[PACKAGE], "9.0.0-pr8.2")

    def test_reject_docker_and_project_drift(self):
        data = files(PREVIEW)
        data["Dockerfile.dev"] = data["Dockerfile.dev"].replace(PREVIEW, "1.0.0")
        with self.assertRaises(ValueError):
            sync.update(data, PACKAGE, PREVIEW, STABLE)
        data[PROJECT] = files(STABLE)[PROJECT]
        with self.assertRaises(ValueError):
            sync.dependencies(data)

    def test_stable_does_not_opt_in_without_request(self):
        registry = Mock()
        self.assertIsNone(sync.candidate(registry, PACKAGE, STABLE))
        registry.preview.assert_not_called()
        registry.preview.return_value = "9.0.0-pr4.9"
        self.assertEqual(sync.candidate(registry, PACKAGE, STABLE, 4), "9.0.0-pr4.9")
        registry.preview.assert_called_once_with(PACKAGE, 4)

    def test_follow_the_existing_pr_until_release(self):
        registry = Mock()
        registry.stable.return_value = None
        registry.preview.return_value = "8.0.0-pr88.11"
        self.assertEqual(sync.candidate(registry, PACKAGE, "8.0.0-pr88.9"), "8.0.0-pr88.11")
        registry.preview.assert_called_once_with(PACKAGE, 88)
        self.assertIsNone(sync.candidate(registry, PACKAGE, "8.0.0-pr88.12"))
        self.assertIsNone(sync.candidate(registry, PACKAGE, PREVIEW))

    @patch.object(sync, "api")
    def test_stable_beats_a_newer_preview_when_proven(self, api):
        registry = Mock()
        registry.stable.side_effect = sync.SchemaMismatch(PACKAGE, PREVIEW, STABLE)
        registry.commit.side_effect = ["source", "release"]
        api.return_value = {"merge_base_commit": {"sha": "source"}}
        self.assertEqual(sync.candidate(registry, PACKAGE, PREVIEW), STABLE)
        registry.preview.assert_not_called()
        self.assertIn("combat-backend/compare/source...release", api.call_args.args[0])

    @patch.object(sync, "api")
    def test_rebase_requires_same_sources_including_csharp(self, api):
        registry = Mock()
        registry.stable.return_value = STABLE
        registry.commit.side_effect = lambda name, version: version
        for changed in (False, True):

            def tree(source):
                return {
                    "truncated": False,
                    "tree": [
                        {
                            "path": "Combat.Contracts/Combat.Contracts.csproj",
                            "type": "blob",
                            "sha": "project",
                        },
                        {"path": "Combat.Contracts/Validate.cs", "type": "blob", "sha": source},
                    ],
                }

            api.side_effect = [
                {"merge_base_commit": {"sha": "different"}},
                tree("before"),
                {"content": "PFZlcnNpb24+Ny4wLjA8L1ZlcnNpb24+"},
                tree("after" if changed else "before"),
                {"content": "PFZlcnNpb24+OC4wLjA8L1ZlcnNpb24+"},
            ]
            if changed:
                with self.assertRaises(ValueError):
                    sync.candidate(registry, PACKAGE, PREVIEW)
            else:
                self.assertEqual(sync.candidate(registry, PACKAGE, PREVIEW), STABLE)


@patch.dict(os.environ, {"GH_TOKEN": "test"})
class Proposals(unittest.TestCase):
    def propose(self):
        sync.propose(REPO, "devsha", PACKAGE, PREVIEW, STABLE, {PROJECT: "updated"})

    @patch.object(sync, "api")
    def test_opens_review_against_dev_without_pushing_to_dev(self, api):
        api.side_effect = [
            [],
            [],
            {"object": {"sha": "devsha"}},
            {"sha": "tree"},
            {"sha": "tip"},
            {},
            {"html_url": "PR"},
        ]
        self.propose()
        writes = [c for c in api.call_args_list if len(c.args) > 1]
        self.assertEqual([c.args[1] for c in writes], ["POST"] * 4)
        self.assertEqual(writes[-2].kwargs["ref"], "refs/heads/" + BRANCH)
        self.assertEqual(writes[-1].kwargs["base"], "dev")
        self.assertEqual(writes[-1].kwargs["head"], BRANCH)

    @patch.object(sync, "api")
    def test_repeated_run_no_op_and_preserves_human_changes(self, api):
        title = f"build(deps): update {PACKAGE} from {PREVIEW} to {STABLE}"
        pull = {
            "state": "open",
            "title": title,
            "head": {"sha": "tip", "repo": {"full_name": REPO}},
        }
        ref = {"ref": "refs/heads/" + BRANCH, "object": {"sha": "tip"}}
        commit = {
            "author": {"login": "bot"},
            "commit": {"message": title},
            "parents": [{"sha": "devsha"}],
        }
        api.side_effect = [[pull], [ref], commit, {"login": "bot"}, {"object": {"sha": "devsha"}}]
        self.propose()
        self.assertTrue(all(len(c.args) == 1 for c in api.call_args_list))
        api.side_effect = [[pull], [ref], commit, {"login": "someone-else"}]
        with self.assertRaises(ValueError):
            self.propose()

    @patch.object(sync, "api")
    def test_respect_closed_proposal_and_changed_dev(self, api):
        api.side_effect = [[{"state": "closed"}], [], [], {"object": {"sha": "moved"}}]
        self.propose()
        with self.assertRaises(ValueError):
            self.propose()
        self.assertTrue(all(len(c.args) == 1 for c in api.call_args_list))


class LocalCheckoutTests(unittest.TestCase):
    def test_promote_every_actual_consumer_in_memory(self):
        # The shared action executes in each caller's working tree.
        files = sync.consumer_files()
        pins = sync.dependencies(files)
        self.assertTrue(pins)
        for package, version in pins.items():
            with self.subTest(package=package):
                major = int(version.split(".")[0])
                if sync.STABLE.fullmatch(version):
                    major += 1
                    preview = f"{major}.0.0-pr12.3"
                    files.update(sync.update(files, package, version, preview))
                    version = preview
                elif match := MANAGED_TAG.fullmatch(version):
                    major += int(match[2].startswith("1."))
                elif not sync.PR.fullmatch(version):
                    continue
                target = f"{major}.0.0"
                files.update(sync.update(files, package, version, target))
                self.assertEqual(sync.dependencies(files)[package], target)
                self.assertNotIn(f"PackageVersion={version}", files["Dockerfile.dev"])


@patch.dict(
    os.environ,
    {
        "GITHUB_REPOSITORY": REPO,
        "GITHUB_REF": "refs/heads/dev",
        "GITHUB_SHA": "devsha",
        "DRY_RUN": "false",
        "PREVIEW": "",
    },
)
class AutomationTests(unittest.TestCase):
    @patch.object(sync.subprocess, "check_output", return_value='{"sha":"abc"}')
    def test_api_sends_json_without_credentials_in_argv(self, process):
        self.assertEqual(sync.api("ref", "PATCH", force=False), {"sha": "abc"})
        self.assertEqual(process.call_args.kwargs["input"], '{"force": false}')
        self.assertEqual(
            process.call_args.args[0], ["gh", "api", "--method", "PATCH", "ref", "--input", "-"]
        )

    @patch.object(sync, "consumer_files", return_value=files(PREVIEW))
    @patch.object(sync, "Registry")
    @patch.object(sync, "propose")
    def test_dispatch_updates_only_the_requested_dependency(self, propose, registry, _):
        os.environ["PREVIEW"] = PACKAGE + "#114"
        registry.return_value.preview.return_value = "8.0.0-pr114.1"
        sync.main()
        propose.assert_called_once()
        self.assertEqual(
            propose.call_args.args[:5], (REPO, "devsha", PACKAGE, PREVIEW, "8.0.0-pr114.1")
        )
        self.assertEqual(
            sync.dependencies(propose.call_args.args[-1])["Dungeon.Contracts"], PREVIEW
        )

    @patch.object(sync, "consumer_files", return_value=files(PREVIEW))
    @patch.object(sync, "candidate", side_effect=[STABLE, None])
    @patch.object(sync, "propose")
    def test_dry_run_never_writes(self, propose, candidate, _):
        os.environ["DRY_RUN"] = "true"
        sync.main()
        propose.assert_not_called()
        self.assertEqual(candidate.call_count, 2)

    @patch.object(sync, "consumer_files", return_value=files(PREVIEW))
    @patch.object(sync, "candidate", side_effect=[ValueError("pending"), "8.0.0"])
    @patch.object(sync, "propose")
    def test_missing_package_does_not_block_independent_proposal(self, propose, candidate, _):
        with self.assertRaisesRegex(SystemExit, "Combat.Contracts"):
            sync.main()
        self.assertEqual(candidate.call_count, 2)
        self.assertEqual(propose.call_args.args[2], "Dungeon.Contracts")

    @patch.object(sync, "consumer_files", return_value=files(PREVIEW))
    def test_cannot_dispatch_on_other_branches_or_install_new_dependencies(self, _):
        os.environ["PREVIEW"] = "Other.Contracts#123"
        with self.assertRaisesRegex(ValueError, "existing dependency"):
            sync.main()
        os.environ["GITHUB_REF"] = "refs/heads/feature"
        with self.assertRaisesRegex(ValueError, "dev branch"):
            sync.main()

    @patch.object(sync, "api")
    def test_update_refreshes_the_bot_branch_without_force_or_duplicate_pr(self, api):
        os.environ["GH_TOKEN"] = "test"
        title = f"build(deps): update {PACKAGE} from {PREVIEW} to 8.0.0-pr12.7"
        pull = {
            "number": 21,
            "state": "open",
            "title": title,
            "head": {"sha": "last", "repo": {"full_name": REPO}},
        }
        ref = {"ref": "refs/heads/" + BRANCH, "object": {"sha": "last"}}
        commit = {
            "author": {"login": "bot"},
            "commit": {"message": title},
            "parents": [{"sha": "old"}],
        }
        api.side_effect = [
            [pull],
            [ref],
            commit,
            {"login": "bot"},
            {"object": {"sha": "devsha"}},
            {"sha": "tree"},
            {"sha": "tip"},
            {},
            {},
        ]
        sync.propose(REPO, "devsha", PACKAGE, PREVIEW, STABLE, {PROJECT: "edited"})
        writes = [c for c in api.call_args_list if len(c.args) > 1]
        self.assertEqual(writes[1].kwargs["parents"], ["devsha", "last"])
        self.assertEqual(writes[2].kwargs, {"sha": "tip", "force": False})
        self.assertEqual(writes[3].args, (f"repos/{REPO}/pulls/21", "PATCH"))

    def test_unsupported_project_versions_and_pack_drift_fail_closed(self):
        data = files(PREVIEW)
        data["Dockerfile.dev"] = "RUN dotnet pack Unrelated.csproj"
        with self.assertRaises(ValueError):
            sync.update(data, PACKAGE, PREVIEW, "8.0.0-pr42.1")
        broken = files("*")
        with self.assertRaises(ValueError):
            sync.dependencies(broken)

    @patch.object(sync.subprocess, "check_output", return_value='{"truncated": true}')
    def test_incomplete_git_tree_cannot_validate_an_upgrade(self, process):
        with self.assertRaisesRegex(ValueError, "Incomplete contract tree"):
            sync.contract_tree(REPO, PACKAGE, "revision")
        self.assertIsNone(process.call_args.kwargs["input"])

    def test_malformed_proposal_cannot_replace_a_pin_or_downgrade(self):
        registry = Mock()
        registry.preview.return_value = "7.0.0-pr15.3"
        with self.assertRaisesRegex(ValueError, "No newer"):
            sync.candidate(registry, PACKAGE, STABLE, 15)
        with self.assertRaisesRegex(ValueError, "update all references"):
            sync.update({}, PACKAGE, PREVIEW, STABLE)

    @patch.object(sync, "api")
    def test_no_bot_token_and_stale_pull_head_block_writes(self, api):
        os.environ["GH_TOKEN"] = ""
        with self.assertRaisesRegex(ValueError, "BOT_TOKEN"):
            sync.propose(REPO, "devsha", PACKAGE, PREVIEW, STABLE, {})
        api.assert_not_called()
        api.return_value = []
        with self.assertRaisesRegex(ValueError, "Unexpected PR head"):
            sync.sync_branch(REPO, "base", BRANCH, "title", {}, [{"head": {"sha": "moved"}}])

    def test_cli_rejects_an_untrusted_fork(self):
        os.environ["GITHUB_REPOSITORY"] = "elsewhere/dungeon-backend"
        with self.assertRaisesRegex(ValueError, "owning repository"):
            runpy.run_path(sync.__file__, run_name="__main__")
