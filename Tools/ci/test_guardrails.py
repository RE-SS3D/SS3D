#!/usr/bin/env python3
"""guardrails.py re-runs an open PR's EditMode when develop changed a guardrail after the develop it passed on.

    python3 -I -B Tools/ci/test_guardrails.py
"""
import importlib.util
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("guardrails", HERE / "guardrails.py")
guardrails = importlib.util.module_from_spec(spec)
spec.loader.exec_module(guardrails)

TIP = "t" * 40
OLD = "a" * 40
NEW = "b" * 40
BEFORE = "c" * 40
ANALYZER = "Tools/Analyzers/SS3D.Analyzers/MutableStaticAnalyzer.cs"


def pr(number, draft=False, fork=None, author="dev"):
    repo = "RE-SS3D/SS3D" if fork is None else f"{fork}/SS3D"
    owner = fork or "RE-SS3D"
    return {"number": number, "draft": draft, "user": {"login": author}, "labels": [],
            "head": {"sha": f"head{number}", "repo": {"full_name": repo, "owner": {"login": owner}}}}


def passed(base):
    return {"state": "success", "description": f"EditMode passed on develop {base}"}


class FakeGitHub:
    def __init__(self, prs, statuses, changes, trusted=()):
        self.repo = "RE-SS3D/SS3D"
        self.prs, self.statuses, self.changes, self.trusted_numbers = prs, statuses, changes, set(trusted)
        self.posted, self.dispatched = [], []

    def compare(self, base, tip):
        return [(path, "modified") for path in self.changes.get(base, [])], True

    def open_prs(self):
        return self.prs

    def latest_status(self, sha, context):
        return self.statuses.get(sha)

    def post_status(self, sha, context, state, description, url):
        self.posted.append((sha, context, state, description))

    def dispatch(self, number):
        self.dispatched.append(number)

    def trusted(self, pr):
        return pr["number"] in self.trusted_numbers


class MatchTests(unittest.TestCase):
    def test_guardrail_paths(self):
        for path in (ANALYZER, "Packages/com.ss3d.analyzers/SS3D.Analyzers.dll",
                     "Assets/Scripts/SS3D/Core/SS3DRules.ruleset", "Assets/csc.rsp", ".editorconfig",
                     "Assets/Scripts/Tests/AssetAudit/SystemsFolderCycleTests.cs",
                     "Assets/Scripts/SS3D/CodeGeneration/SourceFile.cs", "Assets/Scripts/SS3D/Systems/SS3D.Systems.asmdef"):
            self.assertEqual(guardrails.checks(path), {"editmode"}, path)
        self.assertEqual(guardrails.checks("Tools/ci/class_size.py"), {"class-size"})
        self.assertEqual(guardrails.checks("Assets/Scripts/SS3D/Systems/SS3D.Systems.asmdef", "removed"), {"editmode"})

    def test_a_new_assembly_definition_breaks_nothing(self):
        self.assertEqual(guardrails.checks("Assets/Scripts/SS3D/Systems/Chem/Chem.asmdef", "added"), set())
        self.assertEqual(guardrails.checks("Assets/Scripts/Tests/AssetAudit/NewAuditTests.cs", "added"), {"editmode"})
        self.assertEqual(guardrails.checks("Tools/ci/growth_check.py"), {"growth"})

    def test_ordinary_paths(self):
        for path in ("Assets/Scripts/SS3D/Systems/Doors/Door.cs", "Assets/Scripts/SS3D/Systems/SS3D.Systems.asmdef.meta",
                     "Documents/architecture/systems/analyzer-gate.md", "Tools/ci/test_class_size.py",
                     "Assets/Scripts/SS3D/Data/Generated/Items.cs"):
            self.assertEqual(guardrails.checks(path), set(), path)


class RevalidateTests(unittest.TestCase):
    def run_once(self, github, push=()):
        github.changes.setdefault(BEFORE, list(push))
        guardrails.revalidate(github, TIP, BEFORE, ".", "run", "editmode", log=lambda _: None)
        return github

    def test_a_pass_on_a_stale_develop_reruns(self):
        github = self.run_once(FakeGitHub([pr(1)], {"head1": passed(OLD)}, {OLD: [ANALYZER]}, trusted=[1]), [ANALYZER])
        self.assertEqual(github.dispatched, [1])
        self.assertEqual(github.posted[0][:3], ("head1", "EditMode", "pending"))

    def test_a_pass_on_a_fresh_develop_stays(self):
        github = self.run_once(FakeGitHub([pr(1)], {"head1": passed(NEW)}, {NEW: ["Assets/Scripts/SS3D/Door.cs"]},
                                          trusted=[1]), [ANALYZER])
        self.assertEqual((github.dispatched, github.posted), ([], []))

    def test_a_stale_pass_reruns_even_when_this_push_changed_no_guardrail(self):
        # A missed run (cancelled by a newer push) is caught on the next push.
        github = self.run_once(FakeGitHub([pr(1)], {"head1": passed(OLD)}, {OLD: [ANALYZER]}, trusted=[1]))
        self.assertEqual(github.dispatched, [1])

    def test_an_untrusted_author_waits_for_a_maintainer(self):
        github = self.run_once(FakeGitHub([pr(2, fork="stranger", author="stranger")], {"head2": passed(OLD)},
                                          {OLD: [ANALYZER]}), [ANALYZER])
        self.assertEqual(github.dispatched, [])
        self.assertIn("waiting for a maintainer", github.posted[0][3])

    def test_a_draft_goes_pending_without_a_run(self):
        github = self.run_once(FakeGitHub([pr(3, draft=True)], {"head3": passed(OLD)}, {OLD: [ANALYZER]}, trusted=[3]),
                               [ANALYZER])
        self.assertEqual(github.dispatched, [])
        self.assertEqual(github.posted[0][2], "pending")

    def test_failures_pending_runs_and_docs_only_are_left_alone(self):
        statuses = {"head1": {"state": "failure", "description": "EditMode failed"},
                    "head2": {"state": "pending", "description": "EditMode running"},
                    "head3": {"state": "success", "description": "Docs only: no Unity tests needed"}}
        github = self.run_once(FakeGitHub([pr(1), pr(2), pr(3)], statuses, {}, trusted=[1, 2, 3]), [ANALYZER])
        self.assertEqual((github.dispatched, github.posted), ([], []))

    def test_a_pass_without_its_develop_reruns_only_on_a_guardrail_push(self):
        legacy = {"head1": {"state": "success", "description": "EditMode passed"}}
        quiet = self.run_once(FakeGitHub([pr(1)], dict(legacy), {}, trusted=[1]), ["Assets/Scripts/SS3D/Door.cs"])
        self.assertEqual(quiet.dispatched, [])
        loud = self.run_once(FakeGitHub([pr(1)], dict(legacy), {}, trusted=[1]), [ANALYZER])
        self.assertEqual(loud.dispatched, [1])

    def test_a_list_too_long_to_read_counts_as_stale(self):
        github = FakeGitHub([], {}, {})
        github.compare = lambda base, tip: ([("Assets/Scripts/SS3D/Door.cs", "modified")] * 300, False)
        self.assertTrue(guardrails.stale_guardrails(github, OLD, TIP))


if __name__ == "__main__":
    unittest.main()
