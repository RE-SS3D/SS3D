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

HEAD = "| Id | Interaction | Tier | SS3D | Art | /tg/ | Note |\n|---|---|---|---|---|---|---|\n"
HUB = """\
# Milestones

## Gates

| Gate | Status | Pillars | Doc |
|---|---|---|---|
| Crew | in-progress | 1 | [gate.md](gate.md) |
"""
GATE = """\
# Gate

> Goal: Everyone has work to do.
> Roadmap: Crew life — Hold a job other people rely on

## Slices

| Id | Name | Status | Rows | Links | Player view |
|---|---|---|---|---|---|
| L1 | **Captain** | {status} | {rows} | — | Run the station |
"""


class Fixture(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.dir = Path(self._tmp.name)
        self._old = ct.MILESTONES
        self._catalogs = ct.CATALOGS
        ct.MILESTONES = self.dir
        ct.CATALOGS = ("cat.md",)
        self.write("INDEX.md", HUB)

    def tearDown(self):
        ct.MILESTONES = self._old
        ct.CATALOGS = self._catalogs
        self._tmp.cleanup()

    def write(self, name, text):
        (self.dir / name).write_text(textwrap.dedent(text), encoding="utf-8")

    def catalog(self, rows, extra=""):
        self.write("cat.md", "## First jobs\n\n### Captain\n\n" + HEAD + rows + extra)

    def gate(self, status="partial", rows="CAP1, CAP2"):
        self.write("gate.md", GATE.format(status=status, rows=rows))


class ReadCatalogTest(Fixture):
    def test_reads_valid_rows(self):
        self.gate()
        self.catalog("| CAP1 | Spawn | must | done | in game | x | |\n"
                     "| CAP2 | Call evac | must | missing | none: console | x | |\n")
        rows = ct.read_catalog("cat.md")
        self.assertEqual([r["Id"] for r in rows], ["CAP1", "CAP2"])
        self.assertEqual(rows[1]["_heading"], "Captain")
        self.assertEqual(rows[1]["_status"], "missing")

    def test_unknown_status_fails(self):
        self.gate()
        self.catalog("| CAP1 | Spawn | must | dnoe | in game | x | |\n")
        with self.assertRaisesRegex(ct.CatalogError, "CAP1.*SS3D"):
            ct.read_catalog("cat.md")

    def test_unknown_tier_fails(self):
        self.gate()
        self.catalog("| CAP1 | Spawn | mustt | done | in game | x | |\n")
        with self.assertRaisesRegex(ct.CatalogError, "Tier"):
            ct.read_catalog("cat.md")

    def test_stray_pipe_fails(self):
        self.gate()
        self.catalog("| CAP1 | Spawn | with | a pipe | must | done | in game | x | |\n")
        with self.assertRaisesRegex(ct.CatalogError, "stray or missing"):
            ct.read_catalog("cat.md")

    def test_proposed_table_is_marked(self):
        self.gate()
        self.catalog("| CAP1 | Spawn | must | done | in game | x | |\n",
                     "\n**Proposed new rows**, not yet in the tables above:\n\n" + HEAD +
                     "| CAP9 | Doorjack | expected | missing | none: doorjack | x | |\n")
        proposed = {r["Id"]: r["_proposed"] for r in ct.read_catalog("cat.md")}
        self.assertEqual(proposed, {"CAP1": False, "CAP9": True})


class AssignTest(Fixture):
    ROWS = ("| CAP1 | Spawn | must | done | in game | x | |\n"
            "| CAP2 | Doorjack | must | missing | — | x | (proposed) |\n"
            "| CAP3 | Laser | dropped | missing | — | x | |\n")

    def assign(self, rows):
        self.gate(rows=rows)
        self.catalog(self.ROWS)
        return ct.assign(ct.read_all(), ct.gate_files())

    def test_rows_map_to_their_slice(self):
        self.assertEqual(self.assign("CAP1"), {"CAP1": ("gate.md", "L1")})
        self.assertEqual(self.assign("—"), {})

    def test_bad_rows_fail(self):
        for rows, message in (("CAP9", "in no catalog"), ("CAP2", "dropped or only proposed"),
                              ("CAP3", "dropped or only proposed"), ("CAP1, CAP1", "already belongs"),
                              ("CAP1 and more", "separated by commas")):
            with self.subTest(rows=rows), self.assertRaisesRegex(ct.CatalogError, message):
                self.assign(rows)

    def test_id_in_two_rows_fails(self):
        self.catalog("| CAP1 | Spawn | must | done | in game | x | |\n" * 2)
        with self.assertRaisesRegex(ct.CatalogError, "already used"):
            ct.read_all()

    def test_enabler_is_read_from_pillars(self):
        self.assertEqual(ct.gate_files(), [("gate.md", False)])
        self.write("INDEX.md", HUB.replace("| 1 |", "| enabler for all |"))
        self.assertEqual(ct.gate_files(), [("gate.md", True)])


class RoadmapTest(Fixture):
    ROWS = ("| CAP1 | Spawn | must | done | in game | x | |\n"
            "| CAP2 | Call evac | must | missing | — | x | |\n")

    def test_shipped_with_an_open_row_fails(self):
        self.gate(status="shipped")
        self.catalog(self.ROWS)
        with self.assertRaisesRegex(roadmap.RoadmapError, "L1 is `shipped`.*CAP2"):
            roadmap.load()

    def test_pending_with_a_started_row_fails(self):
        self.gate(status="pending")
        self.catalog(self.ROWS)
        with self.assertRaisesRegex(roadmap.RoadmapError, "L1 is `pending`.*CAP1"):
            roadmap.load()

    def test_matching_status_passes(self):
        self.gate()
        self.catalog(self.ROWS)
        gates, _, _ = roadmap.load()
        self.assertEqual(len(gates[0]["slices"][0]["rows"]), 2)

    def test_open_lists_backlog_and_unscheduled(self):
        self.gate(rows="CAP1")
        self.catalog(self.ROWS)
        text = roadmap.render_open(*roadmap.load())
        self.assertNotIn("CAP1", text)
        self.assertIn("CAP2", text.split("Unscheduled")[1])

    def test_bar_keeps_a_missing_square(self):
        self.assertEqual(roadmap.bar(["done"] * 28 + ["partial", "missing"]), "✅" * 8 + "🟡⬜")
        self.assertEqual(roadmap.bar(["done"] * 29 + ["missing"]), "✅" * 9 + "⬜")
        self.assertEqual(roadmap.bar(["done"] * 29 + ["partial"]), "✅" * 9 + "🟡")
        self.assertEqual(roadmap.bar(["done"] * 3), "✅" * 10)
        self.assertEqual(roadmap.bar(["missing"] * 3), "⬜" * 10)


class WishlistTest(Fixture):
    def test_proposed_rows_stay_out(self):
        self.gate(rows="CAP2")
        self.catalog("| CAP2 | Call evac | expected | missing | none: comms console | x | |\n"
                     "| CAP3 | Odd thing | expected | missing | none: widget | x | (proposed) |\n",
                     "\n**Proposed new rows**\n\n" + HEAD +
                     "| CAP9 | Doorjack | expected | missing | none: doorjack | x | |\n")
        wanted, _, _ = wishlist.collect()
        self.assertEqual(sorted(wanted), ["comms console"])

    def test_done_rows_stay_out(self):
        self.gate(rows="CAP1")
        self.catalog("| CAP1 | Spawn | must | done | recolour: hat | x | |\n")
        self.assertEqual(wishlist.collect(), ({}, {}, {}))

    def test_done_rows_list_art_they_play_without(self):
        self.gate(rows="CAP1")
        self.catalog("| CAP1 | Spawn | must | done | none: hat; recolour: coat | x | |\n")
        wanted, recolours, imports = wishlist.collect()
        self.assertEqual(sorted(wanted), ["hat"])
        self.assertEqual((recolours, imports), ({}, {}))

    def test_stages(self):
        self.gate(rows="CAP1, CAP2")
        self.catalog("| CAP1 | Spawn | must | missing | none: hat | x | |\n"
                     "| CAP2 | Call evac | expected | missing | none: console | x | |\n"
                     "| CAP3 | Fly | must | missing | none: wings | x | |\n"
                     "| CAP4 | Swim | later | missing | none: fins | x | |\n")
        wanted, _, _ = wishlist.collect()
        self.assertEqual({k: v["uses"][0]["stage"] for k, v in wanted.items()},
                         {"hat": "Needed first", "console": "Needed next", "wings": "Unscheduled", "fins": "Later"})


if __name__ == "__main__":
    unittest.main()
