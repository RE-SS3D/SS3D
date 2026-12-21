#!/usr/bin/env python3
"""guardrails.py re-runs an open PR's EditMode when develop changed a compiler guardrail after the develop it passed on.

    python3 -I -B Tools/ci/test_guardrails.py
"""
import importlib.util
import re
import subprocess
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("guardrails", HERE / "guardrails.py")
guardrails = importlib.util.module_from_spec(spec)
spec.loader.exec_module(guardrails)

TIP = "f" * 40
OLD = "a" * 40
NEW = "b" * 40
BEFORE = "c" * 40
DLL = "Packages/com.ss3d.analyzers/SS3D.Analyzers.dll"
ADDED_REFERENCE = '@@ -10,6 +10,7 @@\n         "GUID:92a1",\n+        "GUID:12f7",\n         "Unity.Addressables.Editor",'
DROPPED_REFERENCE = '@@ -10,7 +10,6 @@\n         "GUID:92a1",\n-        "GUID:12f7",\n         "Unity.Addressables.Editor",'


def pr(number, draft=False, fork=None, author="dev"):
    repo = "RE-SS3D/SS3D" if fork is None else f"{fork}/SS3D"
    owner = fork or "RE-SS3D"
    return {"number": number, "draft": draft, "user": {"login": author},
            "head": {"sha": f"head{number}", "repo": {"full_name": repo, "owner": {"login": owner}}}}


def passed(base):
    return {"state": "success", "description": f"EditMode passed on develop {base}"}


class FakeGitHub:
    def __init__(self, prs, statuses, changes, trusted=()):
        self.repo = "RE-SS3D/SS3D"
        self.prs, self.statuses, self.changes, self.trusted_numbers = prs, statuses, changes, set(trusted)
        self.posted, self.dispatched, self.failing = [], [], set()

    def compare(self, base, tip):
        return list(self.changes.get(base, [])), True

    def open_prs(self):
        return self.prs

    def latest_status(self, sha, context):
        return self.statuses.get(sha)

    def post_status(self, sha, context, state, description, url):
        self.posted.append((sha, context, state, description))

    def dispatch(self, number):
        if number in self.failing:
            raise subprocess.CalledProcessError(1, ["gh", "workflow", "run", "editmodetestrunner.yml"], stderr="HTTP 500")
        self.dispatched.append(number)

    def trusted(self, pr):
        return pr["number"] in self.trusted_numbers


class MatchTests(unittest.TestCase):
    def test_compiler_guardrails(self):
        for path in (DLL, "Assets/Scripts/SS3D/Core/SS3DRules.ruleset", "Assets/csc.rsp", ".editorconfig",
                     "Assets/FishNet/CodeGenerating/cecil-0.11.4/Directory.Build.props"):
            self.assertTrue(guardrails.is_guardrail(path), path)

    def test_not_guardrails(self):
        for path in ("Assets/Scripts/SS3D/Systems/Doors/Door.cs", "Tools/Analyzers/SS3D.Analyzers/MutableStaticAnalyzer.cs",
                     "Assets/Scripts/Tests/AssetAudit/AnalyzerSuppressionRatchetTests.cs", "Tools/ci/class_size.py",
                     "Assets/Scripts/SS3D/Systems/SS3D.Systems.asmdef.meta", "Documents/architecture/systems/analyzer-gate.md"):
            self.assertFalse(guardrails.is_guardrail(path), path)

    def test_an_assembly_definition_counts_only_when_it_loses_something(self):
        asmdef = "Assets/Scripts/SS3D/Systems/Inventory/Containers/Editor/ContainerEditorAssembly.asmdef"
        self.assertFalse(guardrails.is_guardrail(asmdef, "added"))
        self.assertFalse(guardrails.is_guardrail(asmdef, "modified", ADDED_REFERENCE))  # #1927
        self.assertTrue(guardrails.is_guardrail(asmdef, "modified", DROPPED_REFERENCE))
        self.assertTrue(guardrails.is_guardrail(asmdef, "removed"))
        self.assertTrue(guardrails.is_guardrail(asmdef, "renamed"))
        self.assertTrue(guardrails.is_guardrail(asmdef, "modified", None))  # GitHub left the diff out
        appended = '@@ -15,1 +15,2 @@\n-        "Coimbra"\n+        "Coimbra",\n+        "Unity.Localization"'  # #1905
        self.assertFalse(guardrails.is_guardrail(asmdef, "modified", appended))
        narrowed = '@@ -1,1 +1,1 @@\n-    "includePlatforms": [],\n+    "includePlatforms": ["Editor"],'
        self.assertTrue(guardrails.is_guardrail(asmdef, "modified", narrowed))

    def test_run_tests_pass_names_its_develop_as_revalidate_reads_it(self):
        workflow = (HERE.parent.parent / ".github/workflows/editmodetestrunner.yml").read_text()
        posted = re.search(r'success\) state=success; description="([^"]*)"', workflow).group(1)
        self.assertTrue(guardrails.PASSED_ON.match(posted.replace("$BASE", OLD)), posted)


class RevalidateTests(unittest.TestCase):
    def run_once(self, github, push=()):
        github.changes.setdefault(BEFORE, list(push))
        self.log = []
        self.failed = guardrails.revalidate(github, TIP, BEFORE, "editmode", log=self.log.append)
        return github

    def test_a_pass_on_a_stale_develop_reruns(self):
        github = self.run_once(FakeGitHub([pr(1)], {"head1": passed(OLD)}, {OLD: [DLL]}, trusted=[1]), [DLL])
        self.assertEqual(github.dispatched, [1])
        self.assertEqual(github.posted[0][:3], ("head1", "EditMode", "pending"))

    def test_a_pass_on_a_fresh_develop_stays(self):
        github = self.run_once(FakeGitHub([pr(1)], {"head1": passed(NEW)}, {}, trusted=[1]), [DLL])
        self.assertEqual((github.dispatched, github.posted), ([], []))

    def test_a_stale_pass_reruns_even_when_this_push_changed_no_guardrail(self):
        # A run a newer push cancelled is caught up by the next one.
        github = self.run_once(FakeGitHub([pr(1)], {"head1": passed(OLD)}, {OLD: [DLL]}, trusted=[1]))
        self.assertEqual(github.dispatched, [1])

    def test_an_untrusted_author_waits_for_a_maintainer(self):
        github = self.run_once(FakeGitHub([pr(2, fork="stranger", author="stranger")], {"head2": passed(OLD)},
                                          {OLD: [DLL]}), [DLL])
        self.assertEqual(github.dispatched, [])
        self.assertIn("-f pr=2", github.posted[0][3])
        self.assertLessEqual(len(github.posted[0][3]), 140)

    def test_a_draft_goes_pending_without_a_run(self):
        github = self.run_once(FakeGitHub([pr(3, draft=True)], {"head3": passed(OLD)}, {OLD: [DLL]}, trusted=[3]), [DLL])
        self.assertEqual(github.dispatched, [])
        self.assertEqual(github.posted[0][2], "pending")

    def test_failures_pending_runs_and_docs_only_are_left_alone(self):
        statuses = {"head1": {"state": "failure", "description": "EditMode failed"},
                    "head2": {"state": "pending", "description": "EditMode running"},
                    "head3": {"state": "success", "description": "Docs only: no Unity tests needed"}}
        github = self.run_once(FakeGitHub([pr(1), pr(2), pr(3)], statuses, {}, trusted=[1, 2, 3]), [DLL])
        self.assertEqual((github.dispatched, github.posted), ([], []))

    def test_a_pass_without_its_develop_reruns_only_on_a_guardrail_push(self):
        legacy = {"head1": {"state": "success", "description": "EditMode passed"}}
        quiet = self.run_once(FakeGitHub([pr(1)], dict(legacy), {}, trusted=[1]))
        self.assertEqual(quiet.dispatched, [])
        loud = self.run_once(FakeGitHub([pr(1)], dict(legacy), {}, trusted=[1]), [DLL])
        self.assertEqual(loud.dispatched, [1])

    def test_a_failed_dispatch_leaves_the_pass_and_the_other_prs_still_run(self):
        github = FakeGitHub([pr(1), pr(2)], {"head1": passed(OLD), "head2": passed(OLD)}, {OLD: [DLL]}, trusted=[1, 2])
        github.failing.add(1)
        self.run_once(github, [DLL])
        self.assertEqual(github.dispatched, [2])
        self.assertEqual([sha for sha, *_ in github.posted], ["head2"])
        self.assertEqual(self.failed, 1)

    def test_a_list_too_long_to_read_counts_as_stale(self):
        github = FakeGitHub([], {}, {})
        github.compare = lambda base, tip: ([], False)
        self.assertTrue(guardrails.stale_guardrails(github, OLD, TIP))


if __name__ == "__main__":
    unittest.main()
