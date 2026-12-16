"""Tests for the docs generators (generate_roadmap.py, generate_art_wishlist.py) and their shared reader.

Each test writes a small fixture catalog and gate doc into a temporary Documents/milestones/ and points
the reader at it, so the real docs never matter here.

Run: python3 -m unittest discover -s Tools -p 'test_docs_*.py'
"""

import tempfile
import textwrap
import unittest
from pathlib import Path

import catalog_tables as ct
import generate_art_wishlist as wishlist
import generate_roadmap as roadmap

HEAD = "| Id | Interaction | Tier | Slice | SS3D | Art | /tg/ | Note |\n|---|---|---|---|---|---|---|---|\n"
GATE = """\
# Gate

> Goal: Every job can do its basics.
> Roadmap: Station round: basics — Every job can do its basics
> Catalog: cat.md, stage must

## Slices

| Id | Name | Status | Player view |
|---|---|---|---|
| CAP | **Captain** | {status} | Captain: run the station |
"""


class Fixture(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.dir = Path(self._tmp.name)
        self._old = ct.MILESTONES
        ct.MILESTONES = self.dir

    def tearDown(self):
        ct.MILESTONES = self._old
        self._tmp.cleanup()

    def write(self, name, text):
        (self.dir / name).write_text(textwrap.dedent(text), encoding="utf-8")

    def catalog(self, rows, extra=""):
        self.write("cat.md", "## Jobs\n\n### Captain\n\n" + HEAD + rows + extra)

    def gate(self, status="partial", catalog_line=None):
        text = GATE.format(status=status)
        if catalog_line is not None:
            text = text.replace("> Catalog: cat.md, stage must", catalog_line)
        self.write("gate.md", text)


class ReadCatalogTest(Fixture):
    def test_reads_valid_rows(self):
        self.gate()
        self.catalog("| CAP1 | Spawn | must | CAP | done | in game | x | |\n"
                     "| CAP2 | Call evac | must | CAP | missing | none: console | x | |\n")
        rows = ct.read_catalog("cat.md")
        self.assertEqual([r["Id"] for r in rows], ["CAP1", "CAP2"])
        self.assertEqual(rows[1]["_heading"], "Captain")
        self.assertEqual(rows[1]["_status"], "missing")

    def test_unknown_status_fails(self):
        self.gate()
        self.catalog("| CAP1 | Spawn | must | CAP | dnoe | in game | x | |\n")
        with self.assertRaisesRegex(ct.CatalogError, "CAP1.*SS3D"):
            ct.read_catalog("cat.md")

    def test_unknown_tier_fails(self):
        self.gate()
        self.catalog("| CAP1 | Spawn | mustt | CAP | done | in game | x | |\n")
        with self.assertRaisesRegex(ct.CatalogError, "Tier"):
            ct.read_catalog("cat.md")

    def test_unknown_slice_fails(self):
        self.gate()
        self.catalog("| CAP1 | Spawn | must | CPA | done | in game | x | |\n")
        with self.assertRaisesRegex(ct.CatalogError, "Slice `CPA`"):
            ct.read_catalog("cat.md")

    def test_held_slices_pass(self):
        self.gate()
        self.catalog("| HOS1 | Spawn as HoS | must | MVP3 | missing | — | x | |\n")
        self.assertEqual(len(ct.read_catalog("cat.md")), 1)

    def test_stray_pipe_fails(self):
        self.gate()
        self.catalog("| CAP1 | Spawn | with | a pipe | must | CAP | done | in game | x | |\n")
        with self.assertRaisesRegex(ct.CatalogError, "stray or missing"):
            ct.read_catalog("cat.md")

    def test_unknown_gate_fails(self):
        self.write("nuke.md", "## Universal\n\n| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |\n"
                   "|---|---|---|---|---|---|---|---|\n| U1 | Walk | must | PT 1 | done | — | x | |\n")
        with self.assertRaisesRegex(ct.CatalogError, "Gate `PT 1`"):
            ct.read_catalog("nuke.md")

    def test_proposed_table_is_marked(self):
        self.gate()
        self.catalog("| CAP1 | Spawn | must | CAP | done | in game | x | |\n",
                     "\n**Proposed new rows**, not yet in the tables above:\n\n" + HEAD +
                     "| CAP9 | Doorjack | expected | CAP | missing | none: doorjack | x | |\n")
        proposed = {r["Id"]: r["_proposed"] for r in ct.read_catalog("cat.md")}
        self.assertEqual(proposed, {"CAP1": False, "CAP9": True})


class CatalogHeaderTest(Fixture):
    def test_malformed_line_fails(self):
        self.write("cat.md", "")
        for line in ("> Catalog: cat.md, stage must (see below)", "> Catalog: cat.md stage must",
                     "> Catalog: cat.md, by gates"):
            with self.subTest(line=line), self.assertRaisesRegex(ct.CatalogError, "Catalog:"):
                ct.catalog_header(line + "\n", "gate.md")

    def test_missing_catalog_file_fails(self):
        with self.assertRaisesRegex(ct.CatalogError, "isn't in"):
            ct.catalog_header("> Catalog: nope.md, stage must\n", "gate.md")

    def test_valid_forms(self):
        self.write("cat.md", "")
        self.assertEqual(ct.catalog_header("> Catalog: cat.md, stage must\n", "g"), ("cat.md", "must", False))
        self.assertEqual(ct.catalog_header("> Catalog: cat.md, by gate\n", "g"), ("cat.md", None, True))
        self.assertIsNone(ct.catalog_header("> Goal: x\n", "g"))


class RoadmapTest(Fixture):
    ROWS = ("| CAP1 | Spawn | must | CAP | done | in game | x | |\n"
            "| CAP2 | Call evac | must | CAP | missing | — | x | |\n")

    def test_status_drift_fails(self):
        self.gate(status="shipped")
        self.catalog(self.ROWS)
        with self.assertRaisesRegex(roadmap.RoadmapError, "CAP is `shipped`.*say `partial`"):
            roadmap.parse_gate("gate.md")

    def test_matching_status_passes(self):
        self.gate(status="partial")
        self.catalog(self.ROWS)
        self.assertEqual(len(roadmap.parse_gate("gate.md")["rows"]["CAP"]), 2)

    def test_proposed_rows_dont_count(self):
        self.gate(status="shipped")
        self.catalog("| CAP1 | Spawn | must | CAP | done | in game | x | |\n"
                     "| CAP2 | Doorjack | must | CAP | missing | — | x | (proposed) |\n")
        self.assertEqual(len(roadmap.parse_gate("gate.md")["rows"]["CAP"]), 1)

    def test_bar_keeps_a_missing_square(self):
        rows = [("X", "done", "")] * 28 + [("Y", "partial", ""), ("Z", "missing", "")]
        self.assertEqual(roadmap.bar(rows), "✅" * 8 + "🟡⬜")
        self.assertEqual(roadmap.bar([("X", "done", "")] * 29 + [("Z", "missing", "")]), "✅" * 9 + "⬜")
        self.assertEqual(roadmap.bar([("X", "done", "")] * 29 + [("Y", "partial", "")]), "✅" * 9 + "🟡")
        self.assertEqual(roadmap.bar([("X", "done", "")] * 3), "✅" * 10)
        self.assertEqual(roadmap.bar([("Z", "missing", "")] * 3), "⬜" * 10)


class WishlistTest(Fixture):
    def setUp(self):
        super().setUp()
        self._catalogs = wishlist.CATALOGS
        wishlist.CATALOGS = ["cat.md"]

    def tearDown(self):
        wishlist.CATALOGS = self._catalogs
        super().tearDown()

    def test_proposed_rows_stay_out(self):
        self.gate()
        self.catalog("| CAP2 | Call evac | expected | CAP | missing | none: comms console | x | |\n"
                     "| CAP3 | Odd thing | expected | CAP | missing | none: widget | x | (proposed) |\n",
                     "\n**Proposed new rows**\n\n" + HEAD +
                     "| CAP9 | Doorjack | expected | CAP | missing | none: doorjack | x | |\n")
        wanted, _, _ = wishlist.collect()
        self.assertEqual(sorted(wanted), ["comms console"])

    def test_done_rows_stay_out(self):
        self.gate()
        self.catalog("| CAP1 | Spawn | must | CAP | done | recolour: hat | x | |\n")
        self.assertEqual(wishlist.collect(), ({}, {}, {}))

    def test_done_rows_list_art_they_play_without(self):
        self.gate()
        self.catalog("| CAP1 | Spawn | must | CAP | done | none: hat; recolour: coat | x | |\n")
        wanted, recolours, imports = wishlist.collect()
        self.assertEqual(sorted(wanted), ["hat"])
        self.assertEqual((recolours, imports), ({}, {}))


if __name__ == "__main__":
    unittest.main()
