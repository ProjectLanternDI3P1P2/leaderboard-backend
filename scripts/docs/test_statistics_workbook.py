"""Regression checks for the documentation workbook exporter (standard library only)."""

import argparse
from contextlib import redirect_stderr
from datetime import date
import importlib.util
from io import BytesIO, StringIO
import json
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
import xml.etree.ElementTree as ET
from zipfile import ZipFile


SCRIPT = Path(__file__).with_name("update-statistics-workbook.py")
SPEC = importlib.util.spec_from_file_location("statistics_workbook", SCRIPT)
WORKBOOK = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(WORKBOOK)
AS_OF = date(2026, 12, 30)


class SeedParsingTests(unittest.TestCase):
    def test_literal_rows_preserve_quotes_delimiters_and_null(self):
        sql = "VALUES ('O''Brien', 3, 'a,b)'), -- next row\n('test', -2, NULL);"
        rows, _ = WORKBOOK.values_rows(sql)
        self.assertEqual([["O'Brien", 3, "a,b)"], ["test", -2, None]], rows)

    def test_reads_separate_blocks_using_the_returned_offset(self):
        sql = "VALUES (1); INSERT INTO another VALUES (2);"
        first, offset = WORKBOOK.values_rows(sql)
        second, _ = WORKBOOK.values_rows(sql, offset)
        self.assertEqual([[1]], first)
        self.assertEqual([[2]], second)

    def test_handles_a_trailing_comment_without_newline(self):
        self.assertEqual([[1]], WORKBOOK.values_rows("VALUES (1) -- end")[0])

    def test_rejects_expressions_and_malformed_blocks(self):
        for sql in ["VALUES (now());", "VALUES ('unfinished)", "SELECT 1;", "VALUES ;"]:
            with self.subTest(sql=sql), self.assertRaises(ValueError):
                WORKBOOK.values_rows(sql)

    def test_requires_support_for_new_rule_seeds(self):
        with TemporaryDirectory() as directory:
            root = Path(directory)
            migrations = root / WORKBOOK.BASE / "Migrations"
            migrations.mkdir(parents=True)
            (migrations / "NewRules.sql").write_text("INSERT INTO warehouse_ranking_rules VALUES ('new');")
            with patch.object(WORKBOOK, "ROOT", root), self.assertRaisesRegex(ValueError, "New rule seed"):
                WORKBOOK.validate_rule_seeds()


class WorkbookPathTests(unittest.TestCase):
    def test_accepts_normalized_workbook_paths_inside_docs(self):
        candidate = WORKBOOK.DOCS / "nested" / ".." / "future.xlsx"
        self.assertEqual(WORKBOOK.DOCS / "future.xlsx", WORKBOOK.workbook_path(candidate))

    def test_rejects_traversal_prefix_collisions_and_other_extensions(self):
        candidates = [WORKBOOK.DOCS / ".." / "outside.xlsx",
                      WORKBOOK.ROOT / "docs-other" / "outside.xlsx",
                      WORKBOOK.DOCS / "wrong.md", WORKBOOK.DOCS]
        for candidate in candidates:
            with self.subTest(path=candidate), self.assertRaises(argparse.ArgumentTypeError):
                WORKBOOK.workbook_path(candidate)

    def test_rejects_symlinked_files_and_parents_that_escape_docs(self):
        with TemporaryDirectory(dir=WORKBOOK.DOCS) as inside, TemporaryDirectory() as outside:
            file_link = Path(inside) / "file.xlsx"
            file_link.symlink_to(Path(outside) / "destination.xlsx")
            parent_link = Path(inside) / "parent"
            parent_link.symlink_to(outside, target_is_directory=True)
            for candidate in [file_link, parent_link / "destination.xlsx"]:
                with self.subTest(path=candidate), self.assertRaises(argparse.ArgumentTypeError):
                    WORKBOOK.workbook_path(candidate)

    def test_cli_rejects_external_input_and_output_before_writing(self):
        with TemporaryDirectory() as directory:
            destination = Path(directory) / "outside.xlsx"
            for option in ["--input", "--output"]:
                with self.subTest(option=option), redirect_stderr(StringIO()):
                    with patch.object(sys, "argv", [str(SCRIPT), option, str(destination)]):
                        with self.assertRaises(SystemExit) as result:
                            WORKBOOK.main()
                    self.assertEqual(2, result.exception.code)
            self.assertFalse(destination.exists())


class WorkbookContentTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.content, cls.summary = WORKBOOK.generate(WORKBOOK.DEFAULT, AS_OF)

    def test_preserves_business_definitions_and_initial_identifiers(self):
        initial = WORKBOOK.business_reference(WORKBOOK.DEFAULT)
        regenerated = WORKBOOK.business_reference(BytesIO(self.content))
        self.assertEqual(initial, regenerated)
        self.assertEqual(330, len(regenerated))
        self.assertEqual(set(range(1, 331)), {row["number"] for row in regenerated})

    def test_exposed_rows_match_the_api_catalogue(self):
        catalogue = json.loads((WORKBOOK.ROOT / WORKBOOK.CODE_SOURCES[0]).read_text())
        expected = {metric["key"]: metric["label"] for family in catalogue for metric in family["metrics"]}
        rows = WORKBOOK.workbook_rows(BytesIO(self.content), "Catalogue")[4:]
        exposed = {row["D"]: row["I"] for row in rows if row["G"] == WORKBOOK.EXPOSED}
        self.assertEqual(expected, exposed)
        self.assertEqual(18, sum(row["G"] == WORKBOOK.RESERVED for row in rows))

    def test_active_rules_exclude_retired_achievements(self):
        rows = WORKBOOK.workbook_rows(BytesIO(self.content), "Succès")[4:]
        ids = {row["A"] for row in rows}
        retired = {"secondary_bosses_killed", "max_kills_one_action", "emergency_heals", "ally_healing"}
        self.assertEqual(100, len(rows))
        self.assertEqual(len(rows), len(ids))
        self.assertTrue(ids.isdisjoint(retired))
        self.assertEqual(40, sum(row["B"] == "Compte" for row in rows))

    def test_valid_ooxml_and_reproducible_archive(self):
        with ZipFile(BytesIO(self.content)) as archive:
            self.assertIsNone(archive.testzip())
            for name in archive.namelist():
                ET.fromstring(archive.read(name))
        repeated, summary = WORKBOOK.generate(BytesIO(self.content), AS_OF)
        self.assertEqual(self.content, repeated)
        self.assertEqual(self.summary, summary)


if __name__ == "__main__":
    unittest.main()
