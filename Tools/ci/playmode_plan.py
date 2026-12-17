#!/usr/bin/env python3
"""Decide which PlayMode fixtures a PR runs on the self-hosted runner, within CAP_MINUTES of tests.

    python3 -I -B Tools/ci/playmode_plan.py <owner/repo> <pr number> [--durations <playmode-results.xml>]

Run from a checkout of develop (never the PR: this also runs for fork PRs). Reads the PR's description, files and
commits through `gh api`, prints the plan and writes `tier`, `filter`, `minutes` and `summary` to $GITHUB_OUTPUT.

The PR's **PlayMode:** line (PR template) names the fixtures to run, or "none"; the fixtures the PR changes or adds
always run too. A declared list over CAP_MINUTES is **over**: nothing runs until it's trimmed. A name develop has no
fixture for is **unknown**. Without the line a rule chooses: a Protocol-Bump commit, a changed networked line
([ServerRpc], SyncVar, SyncList, broadcasts), a FishNet/package/core change or a changed PlayMode test selects the
fixtures whose `using SS3D.*` namespaces live in a folder the PR changed, those that spawn a prefab it changed, its
own fixtures and a small core, cut to the core and its own when that is over the cap. A PR never runs the whole
suite on its own: the nightly does, and the test:multiplayer label (same-repo PRs) or a maintainer's dispatch.

Costs come from the latest nightly's NUnit results (--durations); a fixture it doesn't list counts UNKNOWN_SECONDS.
Owner decisions: 2026-12-08 build + smoke stay nightly; 2026-12-17 declared fixtures, a 10-15 min PR job, no full runs.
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
    r"\[(ServerRpc|ObserversRpc|TargetRpc)\b|\bSyncVar\b|\bSync(List|Dictionary|HashSet|Timer)\b"
    r"|\bIBroadcast\b|RegisterBroadcast|\bSync(List|Dictionary|HashSet)Operation\b")
# [Server]/[Client] guards, IsOwner and Is*Initialized/Started are in most gameplay code: as triggers they sent nearly
# every PR to the full suite (owner, 2026-12-17). A PR that changes which side runs something declares its fixtures.
PROTOCOL_TRAILER = re.compile(r"^Protocol-Bump:\s*(yes|true)\s*$", re.IGNORECASE | re.MULTILINE)
# Cheap fixtures that caught post-merge bugs (contributor-scale B1): container round trips, hover, map repair.
CORE = ("PlayModePrerequisites", "QuickEquipScenarios", "ContainerDespawnScenarios", "MapRepairScenarios",
        "SelectionHoverScenarios")
PLAYMODE_TESTS = "Assets/Scripts/Tests/PlayMode/"
SCRIPTS = "Assets/Scripts/"
# PlayMode test minutes a PR may use: with the ~4 min editor start and compile, about the 10 min hosted EditMode takes
# (owner, 2026-12-17). The nightly runs everything.
CAP_MINUTES = 6
UNKNOWN_SECONDS = 30
PLAYMODE_LINE = re.compile(r"\*\*PlayMode:\*\*(.*)", re.IGNORECASE)
COMMENT = re.compile(r"<!--.*?-->", re.DOTALL)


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


def declaration(body, known):
    """(fixtures, unknown names) from the PR description's **PlayMode:** line.

    Fixtures is None when the PR declares nothing (no line, or the template's line left empty) and an empty set for
    "none". The template's own comment is ignored. `Fixture.Test` names its fixture.
    """
    match = PLAYMODE_LINE.search(COMMENT.sub("", body or ""))
    text = match.group(1).strip().strip("-:\u2013\u2014 ") if match else ""
    if not text:
        return None, []
    if re.match(r"none\b", text, re.IGNORECASE):
        return set(), []
    names, unknown = set(), []
    for name in re.findall(r"\b([A-Z]\w*)(?:\.\w+)?", text):
        if name in known:
            names.add(name)
        elif name.endswith(("Scenarios", "Tests")):
            unknown.append(name)
    # Prose with no fixture in it (a line reporting earlier results) declares nothing.
    if not names and not unknown:
        return None, []
    return names, unknown


def own_fixtures(root, files, known):
    """The fixtures whose files the PR changes or adds: they always run."""
    names = {entry.get("filename", "") for entry in files}
    own = {name for name, (_, _, _, sources) in known.items() if sources & names}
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
        own.update(declared or [Path(path).name.split(".")[0]])
    return own


def plan(root, files, commit_messages, costs, body=None):
    """{tier, fixtures, minutes, reasons}: tier is none, selected, over (the declared list is over the cap) or
    unknown (the declared list names a fixture develop doesn't have)."""
    known = fixtures(root)

    def minutes(names):
        return sum(costs.get(name, UNKNOWN_SECONDS) for name in names) / 60

    own = own_fixtures(root, files, known)
    declared, unknown = declaration(body, known)
    unknown = sorted(set(unknown) - own)
    if unknown:
        return {"tier": "unknown", "fixtures": [], "minutes": 0,
                "reasons": [f"**PlayMode:** names {', '.join(unknown)}, which develop doesn't have"]}

    if declared is not None:
        chosen = declared | own
        if not chosen:
            return {"tier": "none", "fixtures": [], "minutes": 0, "reasons": ["the PR declares none"]}
        reasons = ["declared in the PR" + (", plus the fixtures it changes" if own - declared else "")]
        cost = minutes(chosen)
        if cost > CAP_MINUTES and chosen != own:
            reasons = [f"the declared fixtures take ~{cost:.0f} min, over the {CAP_MINUTES}-min cap: trim the "
                       "**PlayMode:** line (the nightly runs everything)"]
            return {"tier": "over", "fixtures": sorted(chosen), "minutes": cost, "reasons": reasons}
        return {"tier": "selected", "fixtures": sorted(chosen), "minutes": cost, "reasons": reasons}

    # Nothing declared: the rule picks what the change reaches, within the cap.
    reasons = [f"{entry['filename']}: FishNet, packages, protocol or core networking; the nightly runs everything, "
               "or add the test:multiplayer label" for entry in files if FULL_PATHS.search(entry.get("filename", ""))][:3]
    reasons += risk(files, commit_messages)
    if not reasons:
        return {"tier": "none", "fixtures": [], "minutes": 0, "reasons": []}
    # Game code only: a changed test selects itself, not every fixture sharing its folder's helpers.
    folders = {os.path.dirname(entry["filename"]) for entry in files
               if entry.get("filename", "").endswith(".cs") and not entry["filename"].startswith("Assets/Scripts/Tests/")}
    guids = changed_guids(root, files)
    core = set(CORE) & set(known)
    chosen = core | own
    for name, (_, dirs, fixture_guids, _) in known.items():
        if dirs & folders or fixture_guids & guids:
            chosen.add(name)
    cost = minutes(chosen)
    if cost > CAP_MINUTES:
        trimmed = core | own if minutes(core | own) <= CAP_MINUTES else own or core
        reasons.append(f"what the change reaches takes ~{cost:.0f} min, over the {CAP_MINUTES}-min cap, so only "
                       "the core and the PR's own fixtures run; name fixtures on a **PlayMode:** line to choose")
        chosen, cost = trimmed, minutes(trimmed)
    return {"tier": "selected", "fixtures": sorted(chosen), "minutes": cost, "reasons": reasons}


def test_filter(root, chosen):
    """A -testFilter regex matching every test of the chosen fixtures (by full name)."""
    known = fixtures(root)
    names = [known[name][0] if name in known else f"SS3D.Tests.{name}" for name in chosen]
    return "(" + "|".join(re.escape(name) for name in names) + r")\."


def summary(result):
    if result["tier"] == "none":
        if result["reasons"]:
            return "Not needed: " + result["reasons"][0]
        return "Not needed: no networked code, Protocol-Bump, FishNet or package change"
    if result["tier"] == "over":
        return ("Over budget: " + result["reasons"][0])[:140]
    if result["tier"] == "unknown":
        return ("Unknown fixture: " + result["reasons"][0])[:140]
    return f"{len(result['fixtures'])} fixtures, ~{result['minutes']:.0f} min: {result['reasons'][0]}"[:140]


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
    body = subprocess.run(["gh", "api", f"repos/{args.repo}/pulls/{args.pr}", "--jq", ".body // \"\""],
                          capture_output=True, text=True, check=True).stdout
    result = plan(args.root, files, messages, durations(args.durations), body)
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
