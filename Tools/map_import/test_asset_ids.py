"""Tests for asset_ids.py's schema version: it is read from PersistenceEnvelope.cs, never written down twice.

Run: python3 -I -B Tools/map_import/test_asset_ids.py
"""
import json
import pathlib
import re
import sys
import tempfile
import unittest

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import asset_ids  # noqa: E402

TOOLS = asset_ids.REPO / "Tools"


class SchemaVersion(unittest.TestCase):
    def test_matches_the_csharp_constant(self):
        source = asset_ids.ENVELOPE_SOURCE.read_text(encoding="utf8")
        csharp = int(re.search(r"CurrentSchemaVersion\s*=\s*(\d+)", source).group(1))
        self.assertEqual(csharp, asset_ids.SCHEMA_VERSION)

    def test_no_map_tool_writes_a_literal_version(self):
        literal = re.compile(r"""(?:SCHEMA_VERSION\s*=\s*\d|["']schemaVersion["']\s*:\s*\d)""")
        offenders = [str(path.relative_to(asset_ids.REPO)) for path in TOOLS.rglob("*.py")
                     if path.name != pathlib.Path(__file__).name and literal.search(path.read_text(encoding="utf8"))]
        self.assertEqual([], offenders, "import SCHEMA_VERSION from asset_ids instead")

    def test_a_source_without_the_constant_fails_loudly(self):
        with tempfile.TemporaryDirectory() as tmp:
            source = pathlib.Path(tmp) / "PersistenceEnvelope.cs"
            source.write_text("public const int SchemaVersion = 9;", encoding="utf8")
            with self.assertRaises(SystemExit):
                asset_ids.read_schema_version(source)


class Stamping(unittest.TestCase):
    def stamp(self, version):
        with tempfile.TemporaryDirectory() as tmp:
            path = pathlib.Path(tmp) / "map.json"
            chunk = {"contributorId": "lineage", "payloadJson": json.dumps({"baseId": "firststation"})}
            path.write_text(json.dumps({"schemaVersion": version, "chunks": [chunk]}), encoding="utf8")
            asset_ids.stamp_file(path, {})
            return json.loads(path.read_text(encoding="utf8"))

    def test_raises_an_older_map_to_the_current_schema(self):
        self.assertEqual(asset_ids.SCHEMA_VERSION, self.stamp(1)["schemaVersion"])

    def test_leaves_a_newer_map_alone(self):
        self.assertEqual(asset_ids.SCHEMA_VERSION + 1, self.stamp(asset_ids.SCHEMA_VERSION + 1)["schemaVersion"])

    def test_keeps_chunks_it_does_not_know(self):
        chunk = self.stamp(1)["chunks"][0]
        self.assertEqual("lineage", chunk["contributorId"])
        self.assertEqual({"baseId": "firststation"}, json.loads(chunk["payloadJson"]))


if __name__ == "__main__":
    unittest.main()
