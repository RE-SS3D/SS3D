#!/usr/bin/env python3
"""When the unity-editmode and unity-build actions try again: only when Unity got no license.

    python3 -I -B Tools/ci/test_unity_attempts.py
"""
import os
import subprocess
import tempfile
import unittest
from pathlib import Path

import yaml

ACTIONS = Path(__file__).resolve().parent.parent.parent / ".github" / "actions"


class AttemptTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.work = self.root / "work"
        (self.work / "artifacts").mkdir(parents=True)
        bin_dir = self.root / "bin"
        bin_dir.mkdir()
        # sleep records instead of waiting; sudo opens the folder a plain rm was refused in, as root would.
        for name, body in (("sleep", f'echo "$1" >> "{self.root}/slept"'),
                           ("sudo", 'shift\nchmod 755 artifacts\nexec "$@"')):
            (bin_dir / name).write_text(f"#!/bin/bash\n{body}\n")
            (bin_dir / name).chmod(0o755)
        self.env = {"PATH": f"{bin_dir}:{os.environ['PATH']}", "GITHUB_WORKSPACE": str(self.work),
                    "RUNNER_TEMP": str(self.root), "GITHUB_OUTPUT": str(self.root / "output"),
                    "GITHUB_ENV": str(self.root / "env")}

    def run_script(self, action, *args, **env):
        done = subprocess.run(["bash", str(ACTIONS / action / "attempt.sh"), *map(str, args)],
                              env={**self.env, **env}, capture_output=True, text=True)
        self.assertEqual(done.returncode, 0, done.stderr)
        return done.stdout

    def read(self, name):
        path = self.root / name
        return path.read_text() if path.exists() else ""

    def log(self, text):
        (self.work / "artifacts/editmode.log").write_text(text)

    def test_editmode_tries_again_without_a_license(self):
        self.log("[Licensing] ...\nNo valid Unity Editor license found. Please activate your license.\n")
        self.run_script("unity-editmode", "check", 1, 5)
        self.assertEqual(self.read("output"), "retry=true\n")

    def test_editmode_tries_again_without_a_log(self):
        self.run_script("unity-editmode", "check", 1, 5)
        self.assertEqual(self.read("output"), "retry=true\n")

    def test_editmode_keeps_a_compile_error(self):
        self.log("Assets/A.cs(1,1): error CS0103: no such name\n")
        self.assertIn("::error::", self.run_script("unity-editmode", "check", 1, 5))
        self.assertEqual(self.read("output") + self.read("env"), "")

    def test_editmode_last_attempt_reports_no_license(self):
        self.run_script("unity-editmode", "check", 5, 5)
        self.assertEqual(self.read("output"), "")
        self.assertEqual(self.read("env"), "SS3D_UNITY_NO_LICENSE=true\n")

    def test_editmode_prepare_clears_a_log_it_may_not_delete(self):
        self.log("old")
        (self.work / "artifacts").chmod(0o555)
        self.addCleanup((self.work / "artifacts").chmod, 0o755)
        self.run_script("unity-editmode", "prepare", 1)
        self.assertFalse((self.work / "artifacts/editmode.log").exists())
        self.assertEqual(self.read("slept"), "")

    def test_prepare_waits_and_recreates_the_license_dir(self):
        for action in ("unity-editmode", "unity-build"):
            with self.subTest(action):
                stale = self.work / "_activate-license~/stale"
                stale.parent.mkdir(exist_ok=True)
                stale.touch()
                self.run_script(action, "prepare", 2, SELF_HOSTED="true")
                self.assertTrue(stale.parent.is_dir())
                self.assertFalse(stale.exists())
        self.assertEqual(len(self.read("slept").split()), 2)

    def test_build_tries_again_when_the_project_never_opened(self):
        (self.work / "Library").mkdir()
        (self.work / "Library/ArtifactDB").touch()
        os.utime(self.work / "Library/ArtifactDB", (1, 1))
        os.utime(self.work / "Library", (1, 1))
        self.run_script("unity-build", "prepare", 1)
        self.run_script("unity-build", "check", 1, 3)
        self.assertEqual(self.read("output"), "retry=true\n")

    def test_build_keeps_a_failure_after_the_project_opened(self):
        self.run_script("unity-build", "prepare", 1)
        os.utime(self.root / "unity-build-attempt", (1, 1))
        (self.work / "Library").mkdir()
        (self.work / "Library/ArtifactDB").touch()
        self.run_script("unity-build", "check", 1, 3)
        self.assertEqual(self.read("output"), "")

    def test_every_attempt_is_wired(self):
        for action in ("unity-editmode", "unity-build"):
            steps = yaml.safe_load((ACTIONS / action / "action.yml").read_text())["runs"]["steps"]
            runs = [s for s in steps if s.get("id", "").startswith("run-")]
            same = [{k: v for k, v in s.items() if k not in ("id", "name", "if")} for s in runs]
            self.assertTrue(all(s == same[0] and s["continue-on-error"] for s in same), action)
            for n, step in enumerate(runs, 1):
                self.assertEqual(step.get("if"), None if n == 1 else f"steps.check-{n - 1}.outputs.retry == 'true'")
                self.assertIn(f"steps.run-{n}.outcome", steps[-1]["run"])
            checks = [s["run"] for s in steps if s.get("id", "").startswith("check-")]
            self.assertTrue(all(c.endswith(f"check {n} {len(runs)}") for n, c in enumerate(checks, 1)), action)


if __name__ == "__main__":
    unittest.main()
