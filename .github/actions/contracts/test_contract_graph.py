"""Verify the generator, its consumers and its agreement with the PR updater."""

import json
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from xml.etree import ElementTree

import contract_graph as graph
import sync_contracts as sync
from contract_versions import PRODUCERS


class ConsumerTests(unittest.TestCase):
    def test_checked_in_manifests_and_generated_files_agree(self):
        # CI checks out one caller. A full local workspace also checks all five
        # services against the same frontend-game Compose build contexts.
        root = Path.cwd()
        workspace = root.parent if (root / graph.MANIFEST).is_file() else root
        siblings = [workspace / repo for repo in PRODUCERS.values()]
        compose = workspace / "frontend-game" / graph.COMPOSE
        coupled = compose.is_file() and all((p / graph.MANIFEST).is_file() for p in siblings)
        for consumer in siblings if coupled else [root]:
            with self.subTest(consumer=consumer.name):
                graph.generate(consumer, compose if coupled else None)
                data = graph.parse((consumer / graph.MANIFEST).read_text())
                projects = {str(p): p.read_text() for p in consumer.glob("*/*.csproj")}
                expected = {p: d["version"] for p, d in data["dependencies"].items()}
                self.assertEqual(sync.dependencies(projects), expected)


class GenerationTests(unittest.TestCase):
    def setUp(self):
        self.root = Path(self.enterContext(TemporaryDirectory()))
        (self.root / "Dungeon.Presentation.slnx").touch()
        self.manifest = self.root / graph.MANIFEST
        self.docker = self.root / "Dockerfile.dev"
        self.docker.write_text(
            f"FROM sdk AS contracts\n{graph.START}\n{graph.END}\nFROM sdk AS build\n"
        )
        self.compose = self.root / graph.COMPOSE
        self.compose.write_text(
            "services:\n"
            "  dungeon:\n"
            "    build:\n"
            "      context: ../dungeon-backend\n"
            "      additional_contexts:\n"
            "        reward-contracts: ../reward-backend\n"
            "  combat:\n"
            "    build:\n"
            "      additional_contexts:\n"
            "        reward-contracts: ../reward-backend\n"
        )
        self.projects = {}
        for name in ("Infrastructure", "Application", "Test"):
            project = self.root / f"Dungeon.{name}" / f"Dungeon.{name}.csproj"
            project.parent.mkdir()
            project.write_text(
                "<Project>\n  <ItemGroup>\n"
                '    <PackageReference Include="Other" Version="1.0.0" PrivateAssets="all" />\n'
                "  </ItemGroup>\n</Project>\n"
            )
            self.projects[name] = project
        self.deps = {
            "Player.Contracts": {
                "version": "9.0.0",
                "projects": {
                    "Infrastructure": {"Aliases": "PlayerContracts", "PrivateAssets": "compile"},
                    "Test": {"Aliases": "PlayerContracts"},
                },
            }
        }
        self.generate()

    def generate(self):
        data = {"service": "Dungeon", "dependencies": self.deps}
        self.manifest.write_text(json.dumps(data, indent=2) + "\n")
        graph.generate(self.root, self.compose, write=True)
        graph.generate(self.root, self.compose)

    def snapshot(self):
        return {
            str(p.relative_to(self.root)): p.read_text()
            for p in [self.manifest, self.docker, *self.projects.values()]
        }

    def test_add_and_remove_dependency_without_touching_other_projects_or_services(self):
        initial, compose = self.snapshot(), self.compose.read_text()
        self.deps["Combat.Contracts"] = {"version": "8.0.0", "projects": {"Application": {}}}
        self.generate()
        project = self.projects["Application"].read_text()
        self.assertIn('Include="Combat.Contracts" Version="[8.0.0]"', project)
        self.assertIn('Include="Other" Version="1.0.0" PrivateAssets="all"', project)
        self.assertIn(
            "COPY --from=combat-contracts Combat.Contracts Combat.Contracts",
            self.docker.read_text(),
        )
        self.assertEqual(self.docker.read_text().count("RUN dotnet pack"), 2)
        self.assertIn("        combat-contracts: ../combat-backend\n", self.compose.read_text())
        self.assertEqual(self.compose.read_text().count("reward-contracts:"), 1)
        self.assertEqual(
            self.compose.read_text().split("  combat:\n")[1], compose.split("  combat:\n")[1]
        )
        del self.deps["Combat.Contracts"]
        self.generate()
        self.assertEqual(self.snapshot(), initial)
        self.assertEqual(self.compose.read_text(), compose)

    def test_bot_and_generator_agree_on_preview_and_stable_across_all_projects(self):
        current = "9.0.0"
        for target in ("10.0.0-pr22.1", "10.0.0-pr111.123", "10.0.0", "11.0.0"):
            with self.subTest(target=target):
                files = self.snapshot()
                edits = sync.update(files, "Player.Contracts", current, target)
                self.deps["Player.Contracts"]["version"] = target
                self.generate()
                self.assertEqual(self.snapshot(), files | edits)
                test = self.projects["Test"].read_text()
                self.assertEqual('      Include="Player.Contracts"' in test, "-pr" in target)
                self.assertTrue(all(len(line) <= 100 for line in test.splitlines()))
                docker = self.docker.read_text()
                self.assertEqual(docker.count("RUN dotnet pack"), 1)
                self.assertTrue(all(len(line) <= 120 for line in docker.splitlines()))
                if "-pr" in target:
                    self.assertIn(f"-p:PackageVersion={target} ", docker)
                    self.assertIn("Player.Contracts.csproj \\\n    ", docker)
                else:
                    self.assertNotIn("-p:PackageVersion", docker)
                    self.assertIn("Player.Contracts.csproj --configuration", docker)
                for name in ("Infrastructure", "Test"):
                    root = ElementTree.parse(self.projects[name])
                    ref = root.find(".//PackageReference[@Include='Player.Contracts']")
                    self.assertEqual(ref.get("Version"), f"[{target}]")
                    self.assertEqual(ref.get("Aliases"), "PlayerContracts")
                    assets = "compile" if name == "Infrastructure" else None
                    self.assertEqual(ref.get("PrivateAssets"), assets)
                current = target

    def test_drift_detection_never_writes_and_regeneration_is_idempotent(self):
        for path, old, new in [
            (self.docker, "dotnet pack", "missing pack"),
            (self.projects["Test"], "[9.0.0]", "[8.0.0]"),
            (self.compose, "../player-backend", "../wrong-backend"),
        ]:
            with self.subTest(path=path):
                original = path.read_text()
                drift = original.replace(old, new)
                path.write_text(drift)
                with self.assertRaisesRegex(ValueError, "Regenerate"):
                    graph.generate(self.root, self.compose)
                self.assertEqual(path.read_text(), drift)
                graph.generate(self.root, self.compose, write=True)
                self.assertEqual(path.read_text(), original)
                graph.generate(self.root, self.compose)

    def test_invalid_destinations_do_not_partially_rewrite_the_checkout(self):
        before = self.snapshot()
        self.deps["Player.Contracts"]["projects"]["Missing"] = {}
        with self.assertRaisesRegex(ValueError, "Missing projects"):
            self.generate()
        self.assertEqual(self.snapshot() | {graph.MANIFEST: before[graph.MANIFEST]}, before)
        data = graph.parse(before[graph.MANIFEST])
        for compose in ("services:\n", self.compose.read_text() * 2):
            with self.assertRaises(ValueError):
                graph.render_compose(compose, data)
        for docker in ("", graph.END + graph.START, self.docker.read_text() * 2):
            with self.assertRaises(ValueError):
                graph.render_docker(docker, self.deps)
        manual = '<Project><PackageReference Include="Combat.Contracts" /></Project>'
        with self.assertRaisesRegex(ValueError, "Unmanaged"):
            graph.render_project(manual, "Application", self.deps)

    def test_refuse_symlinks_and_partial_context_lists(self):
        data = graph.parse(self.manifest.read_text())
        text = self.compose.read_text()
        ambiguous = text.replace(
            "        player-contracts:", "        # manual entry\n        player-contracts:"
        )
        with self.assertRaisesRegex(ValueError, "Unexpected entry"):
            graph.render_compose(ambiguous, data)
        link = self.root / "linked"
        link.symlink_to(self.compose)
        with self.assertRaisesRegex(ValueError, "regular checkout file"):
            graph.local_file(self.root, "linked")

    def test_reject_duplicate_self_unknown_and_unsafe_declarations(self):
        original = self.manifest.read_text()
        for old, new in [
            ('"service":', '"service":"Dungeon","service":'),
            ('"Dungeon"', "null"),
            ('"9.0.0"', "9"),
            ('"PlayerContracts"', "false"),
            ("Player.Contracts", "Dungeon.Contracts"),
            ("Player.Contracts", "ThirdParty.Contracts"),
            ("9.0.0", "*"),
            ("Test", "../Test"),
            ("PlayerContracts", "invalid value"),
            ("PrivateAssets", "Condition"),
        ]:
            malformed = original.replace(old, new)
            with self.subTest(new=new), self.assertRaises(ValueError):
                graph.parse(malformed)
