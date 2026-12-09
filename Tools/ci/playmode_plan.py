#!/usr/bin/env python3
"""Decide how much PlayMode a PR runs on the self-hosted runner: none, the fixtures its change reaches, or all of them.

    python3 -I -B Tools/ci/playmode_plan.py <owner/repo> <pr number> [--durations <playmode-results.xml>]

Run from a checkout of develop (never the PR: this also runs for fork PRs). Reads the PR's files and commits through
`gh api`, prints the plan and writes `tier`, `filter`, `minutes` and `summary` to $GITHUB_OUTPUT when it is set.

- **none**: the PR doesn't change what crosses the wire. EditMode and the nightly cover it.
- **selected**: a Protocol-Bump commit, a changed networked line ([ServerRpc], SyncVar, SyncList, IsClientStarted…)
  or a changed PlayMode test. Runs the
  fixtures whose `using SS3D.*` namespaces live in a folder the PR changed, the fixtures that spawn a prefab the PR
  changed, the PR's own changed fixtures, and a small core.
- **full**: FishNet, the package set, the protocol version, the core networking folders or the scenario fixture base
  changed (the PlayMode test framework counts), or the selection would take longer than FULL_AFTER_MINUTES anyway.

Costs come from the latest nightly's NUnit results (--durations); a fixture it doesn't list counts UNKNOWN_SECONDS.
Owner decision 2026-12-08: build + smoke stay nightly (or the test:multiplayer label); PlayMode follows this rule.
"""
import argparse
import json
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ElementTree
from pathlib import Path

FULL_PATHS = re.compile(
    r"^Assets/FishNet/|^Packages/manifest\.json$|ProtocolVersion\.cs$"
    r"|^Assets/Scripts/SS3D/(Core|Networking)/|^Assets/Scripts/SS3D/Systems/(Networking|Session)/"
    r"|^Assets/Scripts/Tests/PlayMode/Framework/")
NETWORKED_LINES = re.compile(
    r"\[(ServerRpc|ObserversRpc|TargetRpc|Server|Client)\b|\bSyncVar\b|\bSync(List|Dictionary|HashSet|Timer)\b"
    r"|\bIBroadcast\b|RegisterBroadcast|\bSync(List|Dictionary|HashSet)Operation\b"
    # Which side runs the code: FishNet 4 renamed these, and a host differs from a remote client (#1680-#1682).
    r"|\bIs(Server|Client)(Initialized|Started)\b|\bIsHost(Initialized|Started)\b"
    # Ownership decides who may act, and a host owns what a remote client doesn't (TECH_DEBT §1.34 teardown bugs).
    r"|\bIsOwner\b")
PROTOCOL_TRAILER = re.compile(r"^Protocol-Bump:\s*(yes|true)\s*$", re.IGNORECASE | re.MULTILINE)
# Cheap fixtures that caught post-merge bugs (contributor-scale B1): container round trips, hover, map repair.
CORE = ("PlayModePrerequisites", "QuickEquipScenarios", "ContainerDespawnScenarios", "MapRepairScenarios",
        "SelectionHoverScenarios")
PLAYMODE_TESTS = "Assets/Scripts/Tests/PlayMode/"
SCRIPTS = "Assets/Scripts/"
FULL_AFTER_MINUTES = 10
UNKNOWN_SECONDS = 30


def fixtures(root):
    """{class name: (full name, folders of its SS3D usings, prefab GUIDs it names, source paths)} for PlayMode fixtures.

    A partial class split over several files (EnvironmentScenarios.ZeroG.cs) is one fixture with all its files.
    """
    namespace_dirs = {}
    for path in Path(root, SCRIPTS).rglob("*.cs"):
        match = re.search(r"^\s*namespace\s+([\w.]+)", path.read_text(errors="ignore"), re.MULTILINE)
        if match:
            namespace_dirs.setdefault(match.group(1), set()).add(str(path.parent.relative_to(root)))
    parts = {}
    for path in Path(root, PLAYMODE_TESTS).rglob("*.cs"):
        text = path.read_text(errors="ignore")
        namespace = re.search(r"^\s*namespace\s+([\w.]+)", text, re.MULTILINE)
        usings = re.findall(r"^using (SS3D[\w.]*);", text, re.MULTILINE)
        dirs = {folder for name in usings for folder in namespace_dirs.get(name, ())}
        guids = set(re.findall(r'"([0-9a-f]{32})"', text))
        has_tests = "[UnityTest]" in text or "[Test]" in text
        # NUnit skips [Explicit] tests unless a filter names them, and a fixture-name filter does: VisionShots then
        # ran in a planned PR run and waited on WaitForEndOfFrame, which never comes in batchmode, until the job's
        # 60-minute timeout. Such fixtures are never selected; the nightly runs without a filter and skips them.
        explicit = "[Explicit" in text
        for modifiers, name in re.findall(
                r"^\s*public\s+((?:(?:sealed|abstract|partial|static)\s+)*)class\s+(\w+)", text, re.MULTILINE):
            full = f"{namespace.group(1)}.{name}" if namespace else name
            entry = parts.setdefault(name, {"full": full, "dirs": set(), "guids": set(), "sources": set(),
                                            "tests": False, "abstract": False, "explicit": False})
            entry["dirs"] |= dirs
            entry["guids"] |= guids
            entry["sources"].add(str(path.relative_to(root)))
            entry["tests"] |= has_tests
            entry["abstract"] |= "abstract" in modifiers
            entry["explicit"] |= explicit
    return {name: (entry["full"], entry["dirs"], entry["guids"], entry["sources"])
            for name, entry in parts.items() if entry["tests"] and not entry["abstract"] and not entry["explicit"]}


def durations(path):
    """{fixture class name: seconds} from NUnit results, or {} when there are none."""
    if not path or not Path(path).is_file():
        return {}
    try:
        root = ElementTree.parse(path).getroot()
    except ElementTree.ParseError:
        return {}
    return {suite.get("name"): float(suite.get("duration") or 0)
            for suite in root.iter("test-suite") if suite.get("type") == "TestFixture"}


def changed_guids(root, files):
    """GUIDs of the assets the PR changed: from a .meta in the diff, else develop's .meta."""
    guids = set()
    for entry in files:
        name = entry.get("filename", "")
        if name.endswith(".meta"):
            match = re.search(r"^\+guid: ([0-9a-f]{32})", entry.get("patch") or "", re.MULTILINE)
            if match:
                guids.add(match.group(1))
            continue
        meta = Path(root, name + ".meta")
        if meta.is_file():
            match = re.search(r"^guid: ([0-9a-f]{32})", meta.read_text(errors="ignore"), re.MULTILINE)
            if match:
                guids.add(match.group(1))
    return guids


def risk(files, commit_messages):
    """Reasons the PR changes what crosses the wire; empty when it doesn't."""
    found = []
    for entry in files:
        name = entry.get("filename", "")
        # Game code: a changed PlayMode test has its own rule below, and EditMode tests stay with EditMode.
        if not name.endswith(".cs") or not name.startswith("Assets/Scripts/") or name.startswith("Assets/Scripts/Tests/"):
            continue
        patch = entry.get("patch")
        if patch is None:
            found.append(f"{name}: diff too large for the API to show, so it counts as networked")
            break
        line = next((line for line in (patch or "").splitlines()
                     if line[:1] in "+-" and not line.startswith(("+++", "---"))
                     and not line[1:].lstrip().startswith(("//", "*")) and NETWORKED_LINES.search(line)), None)
        if line:
            found.append(f"{name}: networked code ({line[1:].strip()[:80]})")
            break
    tests = [entry["filename"] for entry in files
             if entry.get("filename", "").startswith(PLAYMODE_TESTS) and entry["filename"].endswith(".cs")]
    if tests:
        found.append(f"{tests[0]}: a PlayMode test changed")
    if any(PROTOCOL_TRAILER.search(message or "") for message in commit_messages):
        found.append("a commit says Protocol-Bump")
    return found


def plan(root, files, commit_messages, costs):
    """{tier, fixtures, minutes, reasons}."""
    known = fixtures(root)
    full_reasons = [f"{entry['filename']}: FishNet, packages, protocol or core networking"
                    for entry in files if FULL_PATHS.search(entry.get("filename", ""))][:3]
    reasons = full_reasons + risk(files, commit_messages)
    total = sum(costs.get(name, UNKNOWN_SECONDS) for name in known) / 60
    if full_reasons:
        return {"tier": "full", "fixtures": [], "minutes": total, "reasons": reasons}
    if not reasons:
        return {"tier": "none", "fixtures": [], "minutes": 0, "reasons": []}
    # Game code only: a changed test selects itself (below), not every fixture sharing its folder's helpers.
    folders = {os.path.dirname(entry["filename"]) for entry in files
               if entry.get("filename", "").endswith(".cs") and not entry["filename"].startswith("Assets/Scripts/Tests/")}
    guids = changed_guids(root, files)
    names = {entry.get("filename", "") for entry in files}
    chosen = set(CORE) & set(known)
    for name, (_, dirs, fixture_guids, sources) in known.items():
        if dirs & folders or fixture_guids & guids or sources & names:
            chosen.add(name)
    # A fixture the PR adds isn't on develop yet: run it by the class its file declares, else by the file name
    # (Name.Part.cs is part of Name).
    sources = {source for _, _, _, fixture_sources in known.values() for source in fixture_sources}
    sources |= {str(path.relative_to(root)) for path in Path(root, PLAYMODE_TESTS).rglob("*.cs")}
    for entry in files:
        path = entry.get("filename", "")
        if not path.startswith(PLAYMODE_TESTS) or not path.endswith(".cs") or path in sources:
            continue
        declared = re.findall(r"^\+\s*public\s+(?:(?:sealed|partial|static)\s+)*class\s+(\w+)", entry.get("patch") or "",
                              re.MULTILINE)
        chosen.update(declared or [Path(path).name.split(".")[0]])
    minutes = sum(costs.get(name, UNKNOWN_SECONDS) for name in chosen) / 60
    if minutes > FULL_AFTER_MINUTES:
        reasons.append(f"the selection ({minutes:.0f} min) is over {FULL_AFTER_MINUTES} min, so all of it runs")
        return {"tier": "full", "fixtures": [], "minutes": total, "reasons": reasons}
    return {"tier": "selected", "fixtures": sorted(chosen), "minutes": minutes, "reasons": reasons}


def test_filter(root, chosen):
    """A -testFilter regex matching every test of the chosen fixtures (by full name)."""
    known = fixtures(root)
    names = [known[name][0] if name in known else f"SS3D.Tests.{name}" for name in chosen]
    return "(" + "|".join(re.escape(name) for name in names) + r")\."


def summary(result):
    if result["tier"] == "none":
        return "Not needed: no networked code, Protocol-Bump, FishNet or package change"
    head = {"full": "Full PlayMode", "selected": f"{len(result['fixtures'])} fixtures"}[result["tier"]]
    return f"{head}, ~{result['minutes']:.0f} min: {result['reasons'][0]}"[:140]


def api(path):
    result = subprocess.run(["gh", "api", "--paginate", "--slurp", path], capture_output=True, text=True, check=True)
    return [item for page in json.loads(result.stdout) for item in page]


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("repo")
    parser.add_argument("pr")
    parser.add_argument("--durations", help="NUnit results of the latest nightly PlayMode run")
    parser.add_argument("--root", default=".", help="checkout of develop")
    args = parser.parse_args(argv)
    files = api(f"repos/{args.repo}/pulls/{args.pr}/files?per_page=100")
    messages = [commit["commit"]["message"] for commit in api(f"repos/{args.repo}/pulls/{args.pr}/commits?per_page=100")]
    result = plan(args.root, files, messages, durations(args.durations))
    flt = test_filter(args.root, result["fixtures"]) if result["tier"] == "selected" else ""
    text = summary(result)
    print(text)
    for reason in result["reasons"]:
        print(f"- {reason}")
    if result["fixtures"]:
        print("Fixtures: " + ", ".join(result["fixtures"]))
    output = os.environ.get("GITHUB_OUTPUT")
    if output:
        with open(output, "a") as handle:
            handle.write(f"tier={result['tier']}\nfilter={flt}\nminutes={result['minutes']:.0f}\nsummary={text}\n")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
