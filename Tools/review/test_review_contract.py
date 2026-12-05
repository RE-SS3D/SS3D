#!/usr/bin/env python3
"""The independent-review skill writes the comment and gate file that post_review.sh reads. A rewrite of the
skill must keep the comment heading, the gate's two keys and the 🔴-means-confirmed rule that the script
relies on, or posting fails (or, worse, a red comment posts over a green status).

    python3 -I -B Tools/review/test_review_contract.py
"""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SKILL = (ROOT / ".claude/skills/independent-review/SKILL.md").read_text(encoding="utf-8")
POSTER = (ROOT / "Tools/review/post_review.sh").read_text(encoding="utf-8")


class ReviewContractTests(unittest.TestCase):
    def test_comment_skeleton_starts_with_the_heading_the_poster_selects_on(self):
        prefix = re.search(r'startswith\(\\"([^\\]+)\\"\)', POSTER).group(1)
        skeleton = re.search(r"Skeleton:\s*```markdown\n([^\n]+)", SKILL)
        self.assertIsNotNone(skeleton, "the skill has no ```markdown skeleton after 'Skeleton:'")
        self.assertTrue(skeleton.group(1).startswith(prefix), f"skeleton heading {skeleton.group(1)!r} vs {prefix!r}")

    def test_gate_keys_match_what_the_poster_parses(self):
        keys = re.findall(r"sed -n 's/\^([a-z-]+): \*", POSTER)
        self.assertEqual(sorted(keys), ["confirmed-blockers", "head"])
        for key in keys:
            self.assertRegex(SKILL, rf"- `{key}: <", f"the skill's gate file no longer describes `{key}:`")

    def test_red_marks_a_confirmed_blocker_only(self):
        self.assertIn("grep -c '🔴'", POSTER)
        self.assertIn("`Blocking` → 🔴", SKILL)
        self.assertIn("🔴 marks a confirmed blocker only", SKILL)


if __name__ == "__main__":
    unittest.main()
