import json
import os
import runpy
import subprocess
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
TITLE = f"build(deps): update {PACKAGE} from {PREVIEW} to {STABLE}"
SHA = "a" * 40


def proposal(**overrides):
    return {
        "number": 21,
        "title": TITLE,
        "state": "OPEN",
        "headRefName": BRANCH,
        "headRepository": {"nameWithOwner": REPO},
        "headRefOid": "tip",
        "baseRefName": "dev",
        "author": {"login": "bot"},
        **overrides,
    }


def lookup(*rows, truncated=False):
    pulls = {"pageInfo": {"hasNextPage": truncated}, "nodes": rows}
    return {"data": {"repository": {"pullRequests": pulls}}}


def writes_to_github(api):
    return [c for c in api.call_args_list if len(c.args) > 1 and c.args[0] != "graphql"]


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
        registry.next_stable.return_value = None
        self.assertIsNone(sync.candidate(registry, PACKAGE, STABLE))
        registry.preview.assert_not_called()
        registry.preview.return_value = "9.0.0-pr4.9"
        self.assertEqual(sync.candidate(registry, PACKAGE, STABLE, 4), "9.0.0-pr4.9")
        registry.preview.assert_called_once_with(PACKAGE, 4)

    def test_explicit_preview_cannot_downgrade_or_substitute_the_producer(self):
        registry = Mock()
        registry.stable.return_value = None
        for version in ("7.0.0-pr4.13", "8.0.0-pr4.2", "8.0.0-pr5.8", "invalid"):
            registry.preview.return_value = version
            with self.subTest(version=version), self.assertRaisesRegex(ValueError, "No newer"):
                sync.candidate(registry, PACKAGE, "8.0.0-pr4.11", 4)

    @patch.object(sync, "api")
    def test_next_stable_requires_the_published_tag_on_main(self, api):
        registry = Mock()
        registry.next_stable.return_value = "9.0.0"
        registry.commit.return_value = SHA
        tag = {"object": {"type": "commit", "sha": SHA}}
        on_main = {"merge_base_commit": {"sha": SHA}}
        api.side_effect = [tag, on_main]
        self.assertEqual(sync.candidate(registry, PACKAGE, STABLE, 95), "9.0.0")
        self.assertIn("combat-backend/git/ref/tags/contracts-v9.0.0", api.call_args_list[0].args[0])
        self.assertIn(f"compare/{SHA}...main", api.call_args.args[0])
        registry.preview.assert_not_called()
        registry.commit.return_value = "b" * 40
        api.side_effect = [tag, on_main]
        with self.assertRaisesRegex(ValueError, "differs from the release tag"):
            sync.candidate(registry, PACKAGE, STABLE)
        api.side_effect = [tag, {"merge_base_commit": {"sha": "c" * 40}}]
        with self.assertRaisesRegex(ValueError, "not on main"):
            sync.candidate(registry, PACKAGE, STABLE)

    @patch.object(sync, "api")
    def test_annotated_leaderboard_tag_uses_the_component_prefix(self, api):
        api.side_effect = [
            {"object": {"type": "tag", "sha": "d" * 40}},
            {"object": {"type": "commit", "sha": SHA}},
            {"merge_base_commit": {"sha": SHA}},
        ]
        self.assertEqual(sync.stable_commit("Leaderboard.Contracts", "6.0.0"), SHA)
        self.assertIn("/git/ref/tags/leaderboard-contracts-v6.0.0", api.call_args_list[0].args[0])

    def test_stable_upgrade_does_not_force_the_local_pack_version(self):
        original = files(PREVIEW)
        stable = original | sync.update(original, PACKAGE, PREVIEW, STABLE)
        edits = sync.update(stable, PACKAGE, STABLE, "9.0.0")
        self.assertNotIn("Dockerfile.dev", edits)
        self.assertEqual(sync.dependencies(edits)[PACKAGE], "9.0.0")
        stable["Dockerfile.dev"] = "RUN dotnet pack Unrelated.csproj"
        with self.assertRaisesRegex(ValueError, "local pack command"):
            sync.update(stable, PACKAGE, STABLE, "9.0.0")

    def test_change_manifest_together_with_references_and_reject_drift(self):
        data = files(PREVIEW)
        settings = {"version": PREVIEW, "projects": {"Infrastructure": {"Aliases": "Combat"}}}
        data["contracts.json"] = json.dumps(
            {"service": "Dungeon", "dependencies": {PACKAGE: settings}}
        )
        change = sync.update(data, PACKAGE, PREVIEW, STABLE)
        self.assertEqual(
            json.loads(change["contracts.json"])["dependencies"][PACKAGE],
            {**settings, "version": STABLE},
        )
        data["contracts.json"] = change["contracts.json"]
        with self.assertRaisesRegex(ValueError, "Manifest disagrees"):
            sync.update(data, PACKAGE, PREVIEW, STABLE)

    def test_follow_the_existing_pr_until_release(self):
        registry = Mock()
        registry.stable.return_value = None
        registry.preview.return_value = "8.0.0-pr88.11"
        self.assertEqual(sync.candidate(registry, PACKAGE, "8.0.0-pr88.9"), "8.0.0-pr88.11")
        registry.preview.assert_called_once_with(PACKAGE, 88)
        self.assertIsNone(sync.candidate(registry, PACKAGE, "8.0.0-pr88.12"))
        self.assertIsNone(sync.candidate(registry, PACKAGE, PREVIEW))

    @patch.object(sync, "stable_commit", return_value="release")
    @patch.object(sync, "api")
    def test_stable_beats_a_newer_preview_when_proven(self, api, stable_commit):
        registry = Mock()
        registry.stable.side_effect = sync.SchemaMismatch(PACKAGE, PREVIEW, STABLE)
        registry.commit.side_effect = ["release", "source"]
        api.return_value = {"merge_base_commit": {"sha": "source"}}
        self.assertEqual(sync.candidate(registry, PACKAGE, PREVIEW), STABLE)
        stable_commit.assert_called_once_with(PACKAGE, STABLE)
        registry.preview.assert_not_called()
        self.assertIn("combat-backend/compare/source...release", api.call_args.args[0])

    @patch.object(sync, "stable_commit", return_value=STABLE)
    @patch.object(sync, "api")
    def test_rebase_requires_same_sources_including_csharp(self, api, stable_commit):
        registry = Mock()
        registry.stable.return_value = STABLE
        for changed in (False, True):
            registry.commit.side_effect = [STABLE, PREVIEW]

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
        self.assertEqual(stable_commit.call_count, 2)


@patch.dict(os.environ, {"GH_TOKEN": "test"})
class Proposals(unittest.TestCase):
    def propose(self):
        sync.propose(REPO, "devsha", PACKAGE, PREVIEW, STABLE, {PROJECT: "updated"})

    @patch.object(sync, "api")
    def test_opens_review_against_dev_without_pushing_to_dev(self, api):
        api.side_effect = [
            lookup(),
            [],
            {"object": {"sha": "devsha"}},
            {"tree": {"sha": "devtree"}},
            {"sha": "tree"},
            {"sha": "tip"},
            {},
            {"html_url": "PR"},
        ]
        self.propose()
        writes = writes_to_github(api)
        self.assertEqual([c.args[1] for c in writes], ["POST"] * 4)
        self.assertEqual(writes[-2].kwargs["ref"], "refs/heads/" + BRANCH)
        self.assertEqual(writes[-1].kwargs["base"], "dev")
        self.assertEqual(writes[-1].kwargs["head"], BRANCH)

    @patch.object(sync, "api")
    def test_promotions_and_compose_use_the_remote_tree_and_explicit_base(self, api):
        frontend = "ProjectLanternDI3P1P2/frontend-game"
        for repo, base in ((REPO, "main"), (frontend, "dev")):
            with self.subTest(repo=repo):
                api.reset_mock()
                api.side_effect = [
                    lookup(),
                    [],
                    {"object": {"sha": "base"}},
                    {"tree": {"sha": "remote-tree"}},
                    {"sha": "tree"},
                    {"sha": "tip"},
                    {},
                    {"html_url": "PR"},
                ]
                sha = sync.propose_changes(
                    repo,
                    "base",
                    "automation/test",
                    "build: sync to new",
                    "description",
                    {"file.yml": "content"},
                    base_ref=base,
                )
                self.assertEqual(sha, "tip")
                self.assertEqual(
                    api.call_args_list[2].args, (f"repos/{repo}/git/ref/heads/{base}",)
                )
                self.assertEqual(api.call_args_list[3].args, (f"repos/{repo}/git/commits/base",))
                writes = writes_to_github(api)
                self.assertEqual(writes[0].kwargs["base_tree"], "remote-tree")
                self.assertEqual(writes[-1].kwargs["base"], base)

    @patch.object(sync, "api")
    def test_protected_branches_and_workflows_cannot_be_automation_destinations(self, api):
        for branch, path in (
            ("dev", PROJECT),
            ("main", PROJECT),
            ("automation/../main", PROJECT),
            ("automation/test", ".github/workflows/test.yml"),
            ("automation/test", "../project"),
        ):
            with self.subTest(branch=branch, path=path), self.assertRaises(ValueError):
                sync.propose_changes(REPO, "base", branch, TITLE, "body", {path: "text"})
        api.assert_not_called()

    @patch.object(sync, "api")
    def test_second_producer_pr_cannot_hijack_an_open_preview(self, api):
        prefix = TITLE.removesuffix(STABLE)
        pending = prefix + "8.0.0-pr18.1"
        api.side_effect = [
            lookup(proposal(title=pending)),
            [{"ref": "refs/heads/" + BRANCH, "object": {"sha": "tip"}}],
            {"author": {"login": "bot"}, "commit": {"message": pending}},
            {"login": "bot"},
        ]
        with self.assertRaisesRegex(ValueError, "different or newer proposal"):
            sync.propose(REPO, "devsha", PACKAGE, PREVIEW, "8.0.0-pr19.3", {PROJECT: "content"})
        self.assertEqual(writes_to_github(api), [])

    @patch.object(sync, "api")
    def test_repeated_run_no_op_and_preserves_human_changes(self, api):
        pull = lookup(proposal())
        ref = {"ref": "refs/heads/" + BRANCH, "object": {"sha": "tip"}}
        commit = {
            "author": {"login": "bot"},
            "commit": {"message": TITLE},
            "parents": [{"sha": "devsha"}],
        }
        api.side_effect = [pull, [ref], commit, {"login": "bot"}, {"object": {"sha": "devsha"}}]
        self.propose()
        self.assertEqual(writes_to_github(api), [])
        api.side_effect = [pull, [ref], commit, {"login": "someone-else"}]
        with self.assertRaises(ValueError):
            self.propose()

    @patch.object(sync, "api")
    def test_respect_closed_proposal_and_changed_dev(self, api):
        api.side_effect = [
            lookup(proposal(state="CLOSED")),
            lookup(proposal(state="MERGED")),
            lookup(),
            [],
            {"object": {"sha": "moved"}},
        ]
        self.propose()
        self.propose()
        with self.assertRaises(ValueError):
            self.propose()
        self.assertEqual(writes_to_github(api), [])

    @patch.object(sync, "api")
    def test_exact_lookup_filters_forks_and_keeps_slashes_in_head_ref(self, api):
        api.return_value = lookup(
            proposal(number=2, headRepository={"nameWithOwner": "external/fork"}),
            proposal(number=3, baseRefName="main"),
            proposal(number=4, headRefName="other"),
            proposal(number=5, state="CLOSED"),
            proposal(),
        )
        self.assertEqual(sync.find_pull(REPO, "dev", BRANCH)["number"], 21)
        self.assertEqual(api.call_args.args, ("graphql", "POST"))
        self.assertEqual(api.call_args.kwargs["variables"]["head"], BRANCH)
        self.assertIn("headRefName:$head", api.call_args.kwargs["query"])

    @patch.object(sync, "api")
    def test_uncertain_pr_history_blocks_writes(self, api):
        for result in (lookup(truncated=True), lookup(proposal(), proposal()), {"errors": [{}]}):
            api.return_value = result
            with self.assertRaises(ValueError):
                self.propose()
            self.assertEqual(writes_to_github(api), [])

    @patch.object(sync, "sync_branch", return_value="tip")
    @patch.object(sync, "api")
    def test_concurrent_pr_creation_requires_an_identical_bot_proposal(self, api, branch):
        failed = subprocess.CalledProcessError(1, ["gh", "api"], output="HTTP 422")
        api.side_effect = [lookup(), failed, lookup(proposal()), {"login": "bot"}]
        self.propose()
        for other in (
            lookup(),
            lookup(proposal(headRefOid="different")),
            lookup(proposal(state="CLOSED")),
            lookup(proposal(author={"login": "other"})),
        ):
            api.side_effect = [lookup(), failed, other, {"login": "bot"}]
            with self.assertRaises(subprocess.CalledProcessError):
                self.propose()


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
        registry.return_value.stable.return_value = None
        registry.return_value.preview.return_value = "8.0.0-pr114.1"
        sync.main()
        propose.assert_called_once()
        self.assertEqual(
            propose.call_args.args[:5], (REPO, "devsha", PACKAGE, PREVIEW, "8.0.0-pr114.1")
        )
        self.assertEqual(
            sync.dependencies(propose.call_args.args[-1])["Dungeon.Contracts"], PREVIEW
        )

    @patch.object(sync, "Registry")
    @patch.object(sync, "propose")
    @patch.object(sync, "api")
    def test_push_refreshes_an_open_manual_preview_after_dev_moved(self, api, propose, registry):
        active = "9.0.0-pr12.5"
        title = f"build(deps): update {PACKAGE} from {STABLE} to {active}"
        api.side_effect = [
            lookup(proposal(title=title, headRefName=sync.dependency_branch(PACKAGE, STABLE))),
            {"login": "bot"},
        ]
        registry.return_value.next_stable.return_value = None
        registry.return_value.preview.return_value = active
        original = files(PREVIEW)
        stable = original | sync.update(original, PACKAGE, PREVIEW, STABLE)
        sync.reconcile(REPO, stable, {PACKAGE: STABLE}, None)
        self.assertEqual(propose.call_args.args[:5], (REPO, "devsha", PACKAGE, STABLE, active))
        registry.return_value.preview.assert_called_once_with(PACKAGE, 12)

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
        pull = lookup(proposal(title=title, headRefOid="last"))
        ref = {"ref": "refs/heads/" + BRANCH, "object": {"sha": "last"}}
        commit = {
            "author": {"login": "bot"},
            "commit": {"message": title},
            "parents": [{"sha": "old"}],
        }
        api.side_effect = [
            pull,
            [ref],
            commit,
            {"login": "bot"},
            {"object": {"sha": "devsha"}},
            {"tree": {"sha": "devtree"}},
            {"sha": "tree"},
            {"sha": "tip"},
            {},
            {},
        ]
        sync.propose(REPO, "devsha", PACKAGE, PREVIEW, STABLE, {PROJECT: "edited"})
        writes = writes_to_github(api)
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
        registry.next_stable.return_value = None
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
