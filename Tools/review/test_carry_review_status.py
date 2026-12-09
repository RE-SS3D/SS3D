#!/usr/bin/env python3
"""carry_review_status.py carries the review when the new head is the reviewed code merged with develop,
and a green one over a small, safe follow-up push.

    python3 -I -B Tools/review/test_carry_review_status.py
"""
import importlib.util
import os
import subprocess
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("carry_review_status", HERE / "carry_review_status.py")
carry = importlib.util.module_from_spec(spec)
spec.loader.exec_module(carry)

PROTOCOL = "Assets/Scripts/SS3D/Networking/ProtocolVersion.cs"
INDEX = "Documents/architecture/INDEX.md"


def protocol(number, extra=""):
    return f"public static class ProtocolVersion\n{{\n    public const int Current = {number};\n{extra}}}\n"


class RepoTestCase(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self._cwd = os.getcwd()
        os.chdir(self._tmp.name)
        self.addCleanup(self._tmp.cleanup)
        self.addCleanup(os.chdir, self._cwd)
        self.git("init", "-q", "-b", "develop")
        self.commit({PROTOCOL: protocol(10), INDEX: "| a |\n", "Game.cs": "class Game {}\n",
                     "README.md": "intro\n<!-- roadmap:start -->\nold\n<!-- roadmap:end -->\nend\n"}, "root")

    def git(self, *args):
        env = dict(os.environ, GIT_AUTHOR_NAME="t", GIT_AUTHOR_EMAIL="t@t", GIT_COMMITTER_NAME="t",
                   GIT_COMMITTER_EMAIL="t@t", GIT_CONFIG_GLOBAL=os.devnull, GIT_CONFIG_NOSYSTEM="1")
        return subprocess.run(["git", *args], check=True, capture_output=True, text=True, env=env).stdout.strip()

    def commit(self, files, message):
        for path, text in files.items():
            Path(path).parent.mkdir(parents=True, exist_ok=True)
            Path(path).write_text(text)
        self.git("add", "-A")
        self.git("commit", "-q", "-m", message)
        return self.git("rev-parse", "HEAD")

    def merge_develop(self, resolve=None):
        """Merge develop into the current branch, settling conflicts with `resolve` (path -> text)."""
        result = subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@t", "merge", "-q", "--no-edit",
                                 "develop"], capture_output=True, text=True)
        if result.returncode != 0:
            return self.commit(resolve or {}, "Merge develop")
        return self.git("rev-parse", "HEAD")

    def pr_branch(self, files):
        self.git("checkout", "-q", "-b", "pr", "develop")
        return self.commit(files, "PR change")

    def on_develop(self, files):
        self.git("checkout", "-q", "develop")
        self.commit(files, "develop moves on")
        self.git("checkout", "-q", "pr")

    def decide(self, old, new):
        return carry.decide(old, new, "develop")


class DecideTests(RepoTestCase):
    def test_develop_only_merge_carries(self):
        old = self.pr_branch({"Feature.cs": "class Feature {}\n"})
        self.on_develop({"Other.cs": "class Other {}\n"})
        self.assertEqual(self.decide(old, self.merge_develop()), (True, []))

    def test_protocol_conflict_resolved_by_a_bump_carries(self):
        old = self.pr_branch({"Feature.cs": "class Feature {}\n", PROTOCOL: protocol(11)})
        self.on_develop({PROTOCOL: protocol(12), INDEX: "| a |\n| dev |\n"})
        new = self.merge_develop({PROTOCOL: protocol(13)})
        self.assertEqual(self.decide(old, new), (True, [f"{PROTOCOL} (version number)"]))

    def test_other_code_in_the_protocol_file_does_not_carry(self):
        old = self.pr_branch({PROTOCOL: protocol(11)})
        self.on_develop({PROTOCOL: protocol(12)})
        new = self.merge_develop({PROTOCOL: protocol(13, "    public static int Sneaky = 1;\n")})
        self.assertEqual(self.decide(old, new)[0], False)

    def test_index_conflict_carries(self):
        old = self.pr_branch({INDEX: "| a |\n| pr |\n"})
        self.on_develop({INDEX: "| a |\n| dev |\n"})
        new = self.merge_develop({INDEX: "| a |\n| dev |\n| pr |\n"})
        self.assertEqual(self.decide(old, new), (True, [f"{INDEX} (mechanical doc)"]))

    def test_readme_roadmap_block_carries_but_prose_does_not(self):
        old = self.pr_branch({"Feature.cs": "class Feature {}\n"})
        self.on_develop({"Other.cs": "class Other {}\n"})
        self.merge_develop()
        block = self.commit({"README.md": "intro\n<!-- roadmap:start -->\nnew\n<!-- roadmap:end -->\nend\n"}, "regen")
        self.assertEqual(self.decide(old, block), (True, ["README.md (generated roadmap block)"]))
        prose = self.commit({"README.md": "intro!\n<!-- roadmap:start -->\nnew\n<!-- roadmap:end -->\nend\n"}, "prose")
        self.assertEqual(self.decide(old, prose), (False, ["differs from the reviewed code merged with develop:",
                                                           "README.md"]))

    def test_code_change_does_not_carry(self):
        old = self.pr_branch({"Feature.cs": "class Feature {}\n"})
        self.on_develop({"Other.cs": "class Other {}\n"})
        self.merge_develop()
        new = self.commit({"Feature.cs": "class Feature { int x; }\n"}, "address review")
        self.assertEqual(self.decide(old, new), (False, ["differs from the reviewed code merged with develop:",
                                                         "Feature.cs"]))

    def test_code_conflict_resolution_does_not_carry(self):
        old = self.pr_branch({"Game.cs": "class Game { int pr; }\n"})
        self.on_develop({"Game.cs": "class Game { int dev; }\n"})
        new = self.merge_develop({"Game.cs": "class Game { int pr; int dev; }\n"})
        self.assertEqual(self.decide(old, new)[1][1:], ["Game.cs"])

    def test_rebase_onto_new_develop_carries(self):
        old = self.pr_branch({"Feature.cs": "class Feature {}\n"})
        self.on_develop({"Other.cs": "class Other {}\n"})
        self.git("rebase", "-q", "develop")
        new = self.git("rev-parse", "HEAD")
        self.assertNotEqual(old, new)
        self.assertEqual(self.decide(old, new), (True, []))

    def test_missing_old_head_does_not_carry(self):
        new = self.pr_branch({"Feature.cs": "class Feature {}\n"})
        self.assertEqual(self.decide("0" * 40, new), (False, [f"{'0' * 40} isn't available here"]))


class PlanTests(RepoTestCase):
    def setUp(self):
        super().setUp()
        self.old = self.pr_branch({"Feature.cs": "class Feature {}\n"})
        self.on_develop({"Other.cs": "class Other {}\n"})
        self.new = self.merge_develop()

    def plan(self, by_sha):
        return carry.plan("o/r", self.old, self.new, "develop", lambda repo, sha: by_sha.get(sha, []))

    @staticmethod
    def status(state, description, login="dr-slopmop[bot]", context="Independent review", creator_id=None):
        creator_id = carry.REVIEW_BOT_ID if creator_id is None else creator_id
        return {"state": state, "description": description, "context": context,
                "target_url": "https://example/comment", "creator": {"login": login, "id": creator_id}}

    def test_green_carries_with_its_link(self):
        result, _ = self.plan({self.old: [self.status("success", "No confirmed blockers")]})
        self.assertEqual(result, ("success", f"Carried from {self.old[:7]}: develop merge only",
                                  "https://example/comment"))

    def test_the_app_carries_under_any_name(self):
        result, _ = self.plan({self.old: [self.status("success", "No confirmed blockers", login="renamed[bot]")]})
        self.assertEqual(result[0], "success")

    def test_red_carries_its_blocker_count(self):
        result, _ = self.plan({self.old: [self.status("failure", "2 confirmed blocker(s): see the review comment"),
                                          self.status("success", "No confirmed blockers")]})
        self.assertEqual(result[:2], ("failure", f"Carried from {self.old[:7]}: 2 confirmed blocker(s)"))

    def test_nothing_without_an_app_status(self):
        result, _ = self.plan({self.old: [self.status("success", "Fake", login="someone", creator_id=1),
                                          self.status("success", "Other", context="EditMode")]})
        self.assertIsNone(result)

    def test_waiver_does_not_carry(self):
        self.assertIsNone(self.plan({self.old: [self.status("success", "Waived by owner, no review")]})[0])

    def test_new_head_with_a_status_is_left_alone(self):
        result, lines = self.plan({self.old: [self.status("success", "No confirmed blockers")],
                                   self.new: [self.status("failure", "1 confirmed blocker(s)")]})
        self.assertIsNone(result)
        self.assertIn("already has", lines[0])

    def test_carried_status_chains(self):
        chained = self.status("success", "Carried from 1234567: develop merge only")
        result, _ = self.plan({self.old: [chained]})
        self.assertEqual(result[0], "success")


class SmallPushTests(RepoTestCase):
    """A green review carries over a small, safe follow-up push; red and risky pushes don't (decision 33)."""

    def setUp(self):
        super().setUp()
        self.old = self.pr_branch({"Feature.cs": "class Feature {}\n"})

    def plan(self, state, files, message="address review"):
        new = self.commit(files, message)
        description = "No confirmed blockers" if state == "success" else "1 confirmed blocker(s): see the comment"
        verdict = PlanTests.status(state, description)
        return carry.plan("o/r", self.old, new, "develop", lambda repo, sha: [verdict] if sha == self.old else [])

    def test_green_carries_a_small_follow_up(self):
        result, _ = self.plan("success", {"FeatureTests.cs": "class FeatureTests {}\n"})
        self.assertEqual(result[:2], ("success", f"Carried from {self.old[:7]}: 1 changed lines since, not re-reviewed"))

    def test_red_needs_a_re_run_even_for_a_small_push(self):
        self.assertIsNone(self.plan("failure", {"FeatureTests.cs": "class FeatureTests {}\n"})[0])

    def test_a_large_push_needs_a_re_run(self):
        big = "".join(f"// line {i}\n" for i in range(carry.SMALL_PUSH_LINES + 1))
        result, lines = self.plan("success", {"Big.cs": big})
        self.assertIsNone(result)
        self.assertIn("changed lines (more than", lines[1])

    def test_networking_code_needs_a_re_run(self):
        result, lines = self.plan("success", {"Feature.cs": "class Feature { [ServerRpc] void CmdGo() {} }\n"})
        self.assertIsNone(result)
        self.assertIn("networking or save code", lines[1])

    def test_risky_paths_need_a_re_run(self):
        for path in (".github/workflows/x.yml", "Assets/Content/Thing.prefab", "Documents/design/combat.md"):
            with self.subTest(path=path):
                self.assertIsNone(self.plan("success", {path: f"edit {path}\n"})[0])

    def test_a_protocol_bump_trailer_needs_a_re_run(self):
        result, lines = self.plan("success", {"Feature.cs": "class Feature { int x; }\n"},
                                  "Change the wire\n\nProtocol-Bump: yes")
        self.assertIsNone(result)
        self.assertIn("Protocol-Bump", lines[-1])


if __name__ == "__main__":
    unittest.main()
