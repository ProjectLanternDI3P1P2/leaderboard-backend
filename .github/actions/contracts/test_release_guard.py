import hashlib
import json
import tempfile
import unittest
from pathlib import Path

from release_guard import expected_contracts


class ReleaseGuardTest(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.owner = self.project(
            "Reward.Contracts", "<PropertyGroup><Version>13.0.0</Version></PropertyGroup>"
        )
        self.app = self.project(
            "Reward.Presentation",
            '<ItemGroup><PackageReference Include="Dungeon.Contracts" '
            'Version="[14.0.0]" Aliases="DungeonContracts"/></ItemGroup>',
        )
        self.project(
            "Reward.Test",
            '<ItemGroup><PackageReference Include="Player.Contracts" Version="9.0.0"/></ItemGroup>',
        )
        path = "dungeon.contracts/14.0.0"
        runtime = "lib/net10.0/Dungeon.Contracts.dll"
        self.dll = self.root / "cache" / path / runtime
        self.dll.parent.mkdir(parents=True)
        self.dll.write_bytes(b"restored DLL")
        self.target = {
            "Reward.Contracts/13.0.0": {"type": "project"},
            "Dungeon.Contracts/14.0.0": {"type": "package", "runtime": {runtime: {}}},
            "MediatR.Contracts/2.0.1": {"type": "package"},
        }
        self.assets = {
            "targets": {"net10.0": self.target},
            "libraries": {
                "Reward.Contracts/13.0.0": {"type": "project"},
                "Dungeon.Contracts/14.0.0": {"type": "package", "path": path},
            },
            "packageFolders": {str(self.root / "cache"): {}},
        }
        (self.app.parent / "obj").mkdir()

    def project(self, name, content):
        folder = self.root / name
        folder.mkdir(exist_ok=True)
        project = folder / f"{name}.csproj"
        project.write_text(f"<Project>{content}</Project>")
        return project

    def verify(self):
        (self.app.parent / "obj/project.assets.json").write_text(json.dumps(self.assets))
        return expected_contracts(self.root)

    def test_hashes_restored_runtime_dll_and_excludes_test_and_third_party_contracts(self):
        self.assertEqual(
            self.verify(),
            {
                "Reward.Contracts": {"version": "13.0.0"},
                "Dungeon.Contracts": {
                    "version": "14.0.0",
                    "sha256": hashlib.sha256(self.dll.read_bytes()).hexdigest(),
                },
            },
        )

    def test_preview_reference_is_blocked_even_if_assets_are_stable(self):
        for preview in ["13.1.0-e.1", "14.0.0-pr87.42"]:
            with self.subTest(preview=preview):
                self.project(
                    "Reward.Presentation",
                    f'<PackageReference Include="Dungeon.Contracts" Version="[{preview}]"/>',
                )
                with self.assertRaisesRegex(ValueError, "require stable"):
                    self.verify()

    def test_preview_in_owner_project_is_blocked(self):
        self.owner.write_text(self.owner.read_text().replace("13.0.0", "13.0.0-pr87.1"))
        with self.assertRaisesRegex(ValueError, "require stable"):
            self.verify()

    def test_mismatched_runtime_graph_is_blocked(self):
        for version in ["15.0.0", "14.0.0-pr1.1"]:
            with self.subTest(version=version):
                self.assets["targets"]["net10.0"] = {
                    **self.target,
                    f"Dungeon.Contracts/{version}": {"type": "package"},
                }
                with self.assertRaisesRegex(ValueError, "resolved"):
                    self.verify()

    def test_undeclared_transitive_preview_is_blocked(self):
        self.target["Combat.Contracts/8.0.0-pr1.1"] = {"type": "package"}
        with self.assertRaisesRegex(ValueError, "resolved"):
            self.verify()

    def test_missing_dependency_is_blocked(self):
        del self.target["Dungeon.Contracts/14.0.0"]
        with self.assertRaisesRegex(ValueError, "missing runtime"):
            self.verify()

    def test_project_substitution_for_package_is_blocked(self):
        self.target["Dungeon.Contracts/14.0.0"]["type"] = "project"
        with self.assertRaisesRegex(ValueError, "must be a package"):
            self.verify()

    def test_package_without_runtime_dll_is_blocked(self):
        self.dll.unlink()
        with self.assertRaisesRegex(ValueError, "Missing restored DLL"):
            self.verify()
