"""Tests for the ss3d-registry git merge driver.

Run: python3 -I -B Tools/merge/test_registry_merge.py
"""

import os
import subprocess
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import registry_merge as rm  # noqa: E402

HEAD = "MonoBehaviour:\n  m_Name: Sounds\n  Assets:\n    _list:\n"
TAIL = "    _new: \n"


def db(*keys, value="x"):
    """A database with one two-line entry per key; `value` lets a test change one entry's content."""
    body = "".join(f"    - _key: {k}\n      _value: {{guid: {k}, v: {value if k == 'b' else 'x'}}}\n" for k in keys)
    return HEAD + body + TAIL


def group(*guids):
    body = "".join(f"  - m_GUID: {g}\n    m_Address: {g}.ogg\n    m_ReadOnly: 0\n" for g in guids)
    return "MonoBehaviour:\n  m_GroupName: Sounds\n  m_SerializeEntries:\n" + body + "  m_ReadOnly: 0\n"


def prefabs(*guids):
    return "MonoBehaviour:\n  _prefabs:\n" + "".join(f"  - {{fileID: 1, guid: {g}, type: 3}}\n" for g in guids)


class RegistryMergeTests(unittest.TestCase):
    def test_both_sides_add_neighbouring_entries(self):
        self.assertEqual(rm.merge_text(db("a", "d"), db("a", "b", "d"), db("a", "c", "d")), db("a", "b", "c", "d"))

    def test_sorted_lists_stay_sorted_with_batches_from_both_sides(self):
        merged = rm.merge_text(group("m"), group("a", "c", "m", "x"), group("b", "m", "n", "z"))
        self.assertEqual(merged, group("a", "b", "c", "m", "n", "x", "z"))

    def test_unsorted_list_keeps_their_entries_after_their_predecessor(self):
        merged = rm.merge_text(prefabs("q", "a"), prefabs("q", "a", "o"), prefabs("q", "t", "a"))
        self.assertEqual(merged, prefabs("q", "t", "a", "o"))

    def test_removal_on_one_side_is_kept(self):
        self.assertEqual(rm.merge_text(db("a", "b", "c"), db("a", "c"), db("a", "b", "c", "d")), db("a", "c", "d"))

    def test_entry_changed_on_one_side_takes_the_change(self):
        self.assertEqual(rm.merge_text(db("a", "b"), db("a", "b", "c"), db("a", "b", value="y")), db("a", "b", "c", value="y"))

    def test_entry_changed_differently_on_both_sides_is_unmergeable(self):
        with self.assertRaises(rm.Unmergeable):
            rm.merge_text(db("a", "b"), db("a", "b", value="y"), db("a", "b", value="z"))

    def test_changed_entry_removed_by_the_other_side_is_unmergeable(self):
        with self.assertRaises(rm.Unmergeable):
            rm.merge_text(db("a", "b"), db("a", "b", value="y"), db("a"))

    def test_edits_outside_the_list_on_both_sides_are_unmergeable(self):
        ours = db("a").replace("m_Name: Sounds", "m_Name: Ours")
        theirs = db("a").replace("m_Name: Sounds", "m_Name: Theirs")
        with self.assertRaises(rm.Unmergeable):
            rm.merge_text(db("a"), ours, theirs)

    def test_edit_outside_the_list_on_one_side_merges(self):
        ours = db("a", "b").replace("m_Name: Sounds", "m_Name: Renamed")
        self.assertEqual(rm.merge_text(db("a"), ours, db("a", "c")), db("a", "b", "c").replace("m_Name: Sounds", "m_Name: Renamed"))

    def test_crlf_files_round_trip(self):
        crlf = lambda text: text.replace("\n", "\r\n")  # noqa: E731
        merged = rm.merge_text(crlf(db("a")), crlf(db("a", "b")), crlf(db("a", "c")))
        self.assertEqual(merged, crlf(db("a", "b", "c")))

    def test_driver_falls_back_to_conflict_markers(self):
        with tempfile.TemporaryDirectory() as tmp:
            paths = []
            for name, text in (("base", db("a", "b")), ("ours", db("a", "b", value="y")), ("theirs", db("a", "b", value="z"))):
                path = os.path.join(tmp, name)
                with open(path, "w", newline="") as handle:
                    handle.write(text)
                paths.append(path)
            status = rm.main(["driver", *paths, "Sounds.asset"])
            with open(paths[1], newline="") as handle:
                result = handle.read()
        self.assertNotEqual(status, 0)
        self.assertIn("<<<<<<< ours:Sounds.asset", result)


if __name__ == "__main__":
    unittest.main()
