#!/usr/bin/env python3
"""nightly_failures.py names each failure and splits new ones from those already red the night before.

    python3 -I -B Tools/ci/test_nightly_failures.py
"""
import importlib.util
import tempfile
import unittest
import unittest.mock
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("nightly_failures", HERE / "nightly_failures.py")
nightly_failures = importlib.util.module_from_spec(spec)
spec.loader.exec_module(nightly_failures)


def results_xml(cases):
    """NUnit XML with one test-case per (name, result, message)."""
    body = ""
    for name, result, message in cases:
        failure = f"<failure><message><![CDATA[{message}]]></message></failure>" if message else ""
        body += f'<test-case name="{name}" fullname="SS3D.Tests.{name}" result="{result}">{failure}</test-case>'
    return f'<test-run><test-suite type="Assembly">{body}</test-suite></test-run>'


class NightlyFailuresTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)

    def write(self, name, text):
        path = Path(self.dir.name) / name
        path.write_text(text)
        return str(path)

    def test_new_failure_is_split_from_one_already_red(self):
        previous = self.write("prev.xml", results_xml([("Cargo.Ships", "Failed", "old")]))
        current = self.write("cur.xml", results_xml([
            ("Cargo.Ships", "Failed", "old"),
            ("EvaGear.Gloves", "Failed", "Within 5s: taking it off bares both sides\n  Expected: less than 5"),
            ("EvaGear.Boots", "Passed", None),
        ]))
        text = nightly_failures.report(current, previous, None, None, with_smoke=False)
        self.assertIn("2 failed, 1 new since the previous night", text)
        new, still = text.split("Still failing:")
        self.assertIn("`EvaGear.Gloves` — Within 5s: taking it off bares both sides", new)
        self.assertNotIn("Expected", text, "Only the first line of the message")
        self.assertIn("`Cargo.Ships`", still)
        self.assertNotIn("EvaGear.Boots", text)

    def test_an_assert_without_a_message_keeps_what_it_got(self):
        current = self.write("cur.xml", results_xml([("A.B", "Failed", "  Expected: None\n  But was:  <Crate>\n")]))
        self.assertIn("`A.B` — Expected: None / But was:  <Crate>", nightly_failures.report(current, None, None, None, with_smoke=False))

    def test_without_a_previous_night_every_failure_is_listed_without_a_new_count(self):
        current = self.write("cur.xml", results_xml([("A.B", "Failed", "boom")]))
        text = nightly_failures.report(current, None, None, None, with_smoke=False)
        self.assertIn("**PlayMode:** 1 failed", text)
        self.assertNotIn("previous night", text)
        self.assertIn("Failed:\n- `A.B` — boom", text)

    def test_tests_passing_again_are_named(self):
        previous = self.write("prev.xml", results_xml([("A.Fixed", "Failed", "x")]))
        current = self.write("cur.xml", results_xml([("A.Fixed", "Passed", None)]))
        text = nightly_failures.report(current, previous, None, None, with_smoke=False)
        self.assertIn("all passed", text)
        self.assertNotIn("Passing again", text, "An all-green section needs no list")

        current = self.write("cur2.xml", results_xml([("A.Other", "Failed", "y")]))
        text = nightly_failures.report(current, previous, None, None, with_smoke=False)
        self.assertIn("Passing again: `A.Fixed`", text)

    def test_fail_on_new_passes_when_every_failure_is_already_on_develop(self):
        nightly = self.write("nightly.xml", results_xml([("Defuse.Kneels", "Failed", "known")]))
        pr = self.write("pr.xml", results_xml([("Defuse.Kneels", "Failed", "known"), ("Cargo.Ships", "Passed", "")]))
        args = ["--no-smoke", "--playmode", pr, "--previous-playmode", nightly, "--previous-label", "develop's last nightly",
                "--fail-on-new"]
        self.assertEqual(nightly_failures.main(args), 0)
        text = nightly_failures.report(pr, nightly, None, None, False, "develop's last nightly")
        self.assertIn("0 new since develop's last nightly", text)
        self.assertIn("Also failing in develop's last nightly", text)

    def test_fail_on_new_fails_for_a_failure_develop_does_not_have(self):
        nightly = self.write("nightly.xml", results_xml([("Defuse.Kneels", "Failed", "known")]))
        pr = self.write("pr.xml", results_xml([("Defuse.Kneels", "Failed", "known"), ("Cargo.Ships", "Failed", "new")]))
        self.assertEqual(nightly_failures.main(["--no-smoke", "--playmode", pr, "--previous-playmode", nightly, "--fail-on-new"]), 1)

    def test_fail_on_new_without_a_baseline_fails_on_any_failure(self):
        pr = self.write("pr.xml", results_xml([("Defuse.Kneels", "Failed", "known")]))
        self.assertEqual(nightly_failures.main(["--no-smoke", "--playmode", pr, "--fail-on-new"]), 1)
        green = self.write("green.xml", results_xml([("Cargo.Ships", "Passed", "")]))
        self.assertEqual(nightly_failures.main(["--no-smoke", "--playmode", green, "--fail-on-new"]), 0)

    def test_fail_on_new_fails_without_a_result(self):
        self.assertEqual(nightly_failures.main(["--no-smoke", "--playmode", "/nonexistent.xml", "--fail-on-new"]), 1)

    def test_missing_results_are_not_reported_as_green(self):
        text = nightly_failures.report(str(Path(self.dir.name) / "absent.xml"), None, None, None, with_smoke=True)
        self.assertIn("**PlayMode:** no result file", text)
        self.assertIn("**Multiplayer smoke:** no result file", text)

        broken = self.write("broken.xml", "<test-run><test-case")
        self.assertIn("no result file", nightly_failures.report(broken, None, None, None, with_smoke=False))

    def test_smoke_scenarios_are_diffed_by_name(self):
        playmode = self.write("cur.xml", results_xml([]))
        previous = self.write("prev.txt", "late-join\n")
        current = self.write("cur.txt", "late-join\nreconnect\n")
        text = nightly_failures.report(playmode, None, current, previous, with_smoke=True)
        self.assertIn("**Multiplayer smoke:** 2 failed, 1 new since the previous night", text)
        self.assertIn("New:\n- `reconnect`", text)

    def test_a_long_list_is_cut_with_a_pointer_to_the_artifact(self):
        cases = [(f"T.N{i:03}", "Failed", "x") for i in range(nightly_failures.LIST_LIMIT + 5)]
        text = nightly_failures.report(self.write("cur.xml", results_xml(cases)), None, None, None, with_smoke=False)
        self.assertIn("… and 5 more", text)

    def test_editmode_results_report_under_their_own_title(self):
        results = self.write("editmode.xml", results_xml([("Edit.Fixture.Case", "Failed", "boom")]))
        with unittest.mock.patch("builtins.print") as printed:
            nightly_failures.main(["--no-smoke", "--title", "EditMode", "--playmode", results])
        text = printed.call_args.args[0]
        self.assertIn("**EditMode:** 1 failed", text)
        self.assertNotIn("PlayMode", text)

    def test_a_quarantined_failure_never_fails_a_pr_or_the_nightly(self):
        listed = self.write("flaky.txt", "# why\nLocker.DraggedOpen  # 5 of 20\nAnim.QuickClicks\n")
        pr = self.write("pr.xml", results_xml([("Locker.DraggedOpen", "Failed", "timing"),
                                               ("Anim.QuickClicks(False,0.88f)", "Failed", "timing"),
                                               ("Cargo.Ships", "Passed", "")]))
        for flag in ("--fail-on-new", "--fail-on-any"):
            with unittest.mock.patch("builtins.print") as printed:
                self.assertEqual(nightly_failures.main(["--no-smoke", "--playmode", pr, "--quarantine", listed, flag]), 0)
        text = printed.call_args.args[0]
        self.assertIn("all passed but quarantined tests", text)
        self.assertIn("Quarantined, not counted", text)
        self.assertIn("`Anim.QuickClicks(False,0.88f)`", text, "A parameterized case matches its test's line")

    def test_quarantine_leaves_other_failures_counting(self):
        listed = self.write("flaky.txt", "Locker.DraggedOpen\n")
        pr = self.write("pr.xml", results_xml([("Locker.DraggedOpen", "Failed", "timing"), ("Cargo.Ships", "Failed", "real")]))
        args = ["--no-smoke", "--playmode", pr, "--quarantine", listed]
        self.assertEqual(nightly_failures.main(args + ["--fail-on-any"]), 1)
        self.assertEqual(nightly_failures.main(args + ["--fail-on-new"]), 1)
        text = nightly_failures.report(pr, None, None, None, False, names=nightly_failures.quarantine(listed))
        self.assertIn("**PlayMode:** 1 failed", text)
        self.assertNotIn("Locker.DraggedOpen` —", text, "A quarantined failure isn't listed with the counted ones")

    def test_fail_on_any_fails_without_a_result(self):
        self.assertEqual(nightly_failures.main(["--no-smoke", "--playmode", "/nonexistent.xml", "--fail-on-any"]), 1)

    def test_no_result_names_the_compiler_errors_in_the_log_once_each(self):
        error = ("Assets/Scripts/SS3D/Systems/Furniture/CarryRules.cs(25,32): error SS3D0013: Static field "
                 "'CarryRules.QueryMap' is mutable and outlives the session")
        log = self.write("editmode.log", "\n".join([
            "[Licensing::Module] Error: Serial number unavailable for ULF return; skipping operation",
            error, "Assets/A.cs(1,2): error CS0103: The name 'x' does not exist", error,
            "Scripts have compiler errors.",
        ]))
        text = nightly_failures.report("/nonexistent.xml", None, None, None, False, title="EditMode", log=log)
        self.assertIn("**EditMode:** did not run: the scripts have 2 compiler errors.", text)
        self.assertIn("- `Assets/Scripts/SS3D/Systems/Furniture/CarryRules.cs(25,32)` SS3D0013: Static field", text)
        self.assertIn("- `Assets/A.cs(1,2)` CS0103:", text)
        self.assertNotIn("Licensing", text)
        self.assertEqual(nightly_failures.compile_errors(log)[0][1], "SS3D0013", "Kept in log order")

    def test_a_job_log_line_with_its_timestamp_still_counts(self):
        log = self.write("job.log", "Run tests\tImport\t2026-12-20T15:57:09.0281208Z Assets/A.cs(1,2): error RCS1001: m")
        self.assertEqual(nightly_failures.compile_errors(log), [("Assets/A.cs(1,2)", "RCS1001", "m")])

    def test_a_log_without_compiler_errors_keeps_the_plain_no_result_line(self):
        log = self.write("editmode.log", "Aborting batchmode due to fatal error")
        text = nightly_failures.report("/nonexistent.xml", None, None, None, False, title="EditMode", log=log)
        self.assertIn("**EditMode:** no result file", text)

    def test_results_win_over_the_log(self):
        current = self.write("cur.xml", results_xml([("A.B", "Failed", "boom")]))
        log = self.write("editmode.log", "Assets/A.cs(1,2): error CS0103: stale")
        self.assertIn("**PlayMode:** 1 failed", nightly_failures.report(current, None, None, None, False, log=log))

    def test_count_compile_errors_prints_the_number(self):
        log = self.write("editmode.log", "Assets/A.cs(1,2): error CS0103: x\nAssets/A.cs(1,2): error CS0103: x\n")
        with unittest.mock.patch("builtins.print") as printed:
            self.assertEqual(nightly_failures.main(["--count-compile-errors", log]), 0)
        printed.assert_called_once_with(1)
        with unittest.mock.patch("builtins.print") as printed:
            nightly_failures.main(["--count-compile-errors", "/nonexistent.log"])
        printed.assert_called_once_with(0)

    def test_the_checked_in_quarantine_list_parses(self):
        names = nightly_failures.quarantine(nightly_failures.QUARANTINE)
        self.assertTrue(names)
        for name in names:
            self.assertRegex(name, r"^\w+\.\w+$", "One Fixture.Test per line, without its namespace or parameters")


if __name__ == "__main__":
    unittest.main()
