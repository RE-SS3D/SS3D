#!/usr/bin/env python3
"""Every job output a workflow reads is declared, and comes from a step that writes it.

    python3 -I -B Tools/ci/test_workflow_outputs.py

`needs.<job>.outputs.<name>` and `steps.<id>.outputs.<name>` read as empty when the name is wrong, so a renamed output
fails quietly: #1936's first cut left the smoke job reading `needs.playmode.outputs.merge` after the step stopped
writing it. Step outputs are checked only for `run:` steps that write $GITHUB_OUTPUT themselves (an action's outputs
live in its own file, a script's in the script, so a step that runs one is skipped): the run text must write `<name>=` or `<name><<`.
"""
import re
import unittest
from pathlib import Path

import yaml

WORKFLOWS = Path(__file__).resolve().parent.parent.parent / ".github" / "workflows"
NEEDS = re.compile(r"needs\.([\w-]+)\.outputs\.([\w-]+)")
STEPS = re.compile(r"steps\.([\w-]+)\.outputs\.([\w-]+)")
# A step that runs a script may leave some outputs to it.
SCRIPT = re.compile(r"\bpython3?\b|\.sh\b")


def text(value):
    return yaml.safe_dump(value) if not isinstance(value, str) else value


class WorkflowOutputTests(unittest.TestCase):
    def test_outputs_read_are_written(self):
        problems = []
        for path in sorted(WORKFLOWS.glob("*.yml")):
            jobs = (yaml.safe_load(path.read_text()) or {}).get("jobs") or {}
            for job_name, job in jobs.items():
                steps = {step["id"]: step for step in job.get("steps", []) if "id" in step}
                body = text(job)
                for needed, name in NEEDS.findall(body):
                    declared = (jobs.get(needed) or {}).get("outputs") or {}
                    if name not in declared:
                        problems.append(f"{path.name}: {job_name} reads needs.{needed}.outputs.{name}, not declared")
                for step_id, name in STEPS.findall(body):
                    step = steps.get(step_id)
                    if step is None:
                        problems.append(f"{path.name}: {job_name} reads steps.{step_id}, which has no such step")
                    elif ("run" in step and "GITHUB_OUTPUT" in step["run"] and not SCRIPT.search(step["run"])
                          and not re.search(rf"\b{re.escape(name)}(=|<<)", step["run"])):
                        problems.append(f"{path.name}: {job_name} reads steps.{step_id}.outputs.{name}, never written")
        self.assertEqual(problems, [])


if __name__ == "__main__":
    unittest.main()
