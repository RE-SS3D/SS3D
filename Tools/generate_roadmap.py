#!/usr/bin/env python3
"""Generate ROADMAP.md and the README "Where the game is at" block from Documents/milestones/.

The gate docs are the source of truth. Each gate doc needs:
  - a `> Goal:` and a `> Roadmap: <Name> — <one-line player summary>` header line
  - a `## Slices` table with `Id`, `Name`, `Status`, `Rows` and `Player view` columns

A slice's Rows cell names the expected-content catalog rows it delivers. Each is drawn as a square, and
the slice's status has to agree with them, or the generator fails: `shipped` needs every row done, and
`pending` needs every row missing. A slice can also hold work no row describes, so `partial` always passes.

Gate order comes from the Gates table in Documents/milestones/INDEX.md; gates whose Pillars cell reads
"enabler" come last. A slice's icon comes from the first word of its Status cell: shipped, partial,
pending or blocked. A slice whose Player view starts with "Finish line:" is shown as the gate's finish
line, not counted.

The Jobs table in ROADMAP.md comes straight from the station catalog: it shows how far each job is, and
isn't a goal of its own.

Usage:
  python3 Tools/generate_roadmap.py          # rewrite ROADMAP.md and the README block
  python3 Tools/generate_roadmap.py --check  # exit 1 if either is out of date
  python3 Tools/generate_roadmap.py --open   # list the catalog rows still to do, by gate and slice
"""

import re
import sys

import catalog_tables as ct
from catalog_tables import CatalogError, ROOT

ROADMAP = ROOT / "ROADMAP.md"
README = ROOT / "README.md"
README_START = "<!-- roadmap:start -->"
README_END = "<!-- roadmap:end -->"
FINISH = "Finish line:"
STATION_CATALOG = "expected-content-station.md"

ICONS = {"shipped": "✅", "partial": "🟡", "pending": "⬜", "blocked": "⛔"}
LEGEND = "✅ done · 🟡 partly there · ⬜ not started · ⛔ blocked"
ROW_ICONS = {"done": "✅", "partial": "🟡", "missing": "⬜"}
ROW_LEGEND = "✅ works · 🟡 partly · ⬜ not yet"
AS_ROW = {"shipped": "done", "partial": "partial"}


class RoadmapError(Exception):
    pass


def header(text, key, path):
    m = re.search(rf"^>\s*{key}:\s*(.+)$", text, re.MULTILINE)
    if not m:
        raise RoadmapError(f"{path}: missing `> {key}:` header line")
    return m.group(1).strip()


def count(rows, status):
    return sum(r["_status"] == status for r in rows)


def drift(sid, status, rows):
    """Why a slice's status disagrees with its rows, or None."""
    if status == "shipped" and count(rows, "done") < len(rows):
        return f"{sid} is `shipped` but these rows aren't done: " + ", ".join(r["Id"] for r in rows if r["_status"] != "done")
    if status == "pending" and count(rows, "missing") < len(rows):
        return f"{sid} is `pending` but these rows are started: " + ", ".join(r["Id"] for r in rows if r["_status"] != "missing")
    return None


def parse_gate(filename, enabler, catalog):
    path = f"Documents/milestones/{filename}"
    text = (ct.MILESTONES / filename).read_text(encoding="utf-8")
    name, _, summary = header(text, "Roadmap", path).partition(" — ")
    if not summary:
        raise RoadmapError(f"{path}: `> Roadmap:` must read `<Name> — <summary>`")
    slices, finish, wrong = [], None, []
    for cells in ct.read_slices(filename):
        sid, view = cells["Id"], cells["Player view"]
        status = ct.first_word(cells["Status"])
        if status not in ICONS:
            raise RoadmapError(f"{path}: slice {sid} status must start with one of {', '.join(ICONS)}")
        if not view:
            raise RoadmapError(f"{path}: slice {sid} has an empty Player view")
        rows = [catalog[i] for i in ct.row_ids(cells["Rows"], f"{path}: slice {sid}")]
        if drift(sid, status, rows):
            wrong.append(drift(sid, status, rows))
        if view.startswith(FINISH):
            finish = view[len(FINISH):].strip()
            continue
        bold = re.search(r"\*\*(.+?)\*\*", cells["Name"])
        slices.append({"id": sid, "name": bold.group(1) if bold else cells["Name"], "status": status,
                       "view": view, "rows": rows})
    if wrong:
        raise RoadmapError(f"{path}: slice status out of step with the catalog: " + "; ".join(wrong))
    return {"enabler": enabler, "name": name.strip(), "summary": summary.strip(), "goal": header(text, "Goal", path),
            "file": filename, "slices": slices, "finish": finish}


def load():
    """(gates in order with enablers last, catalog, row id -> (gate file, slice id))"""
    catalog = ct.read_all()
    files = ct.gate_files()
    owner = ct.assign(catalog, files)
    gates = [parse_gate(f, enabler, catalog) for f, enabler in files]
    return sorted(gates, key=lambda g: g["enabler"]), catalog, owner


def anchor(title):
    return re.sub(r"[^\w\- ]", "", title.lower()).replace(" ", "-")


def progress(gate):
    statuses = [s["status"] for s in gate["slices"]]
    text = f"{statuses.count('shipped')} of {len(statuses)} done"
    for word in ("partial", "blocked"):
        if statuses.count(word):
            text += f", {statuses.count(word)} {word}"
    return text


def row_squares(rows):
    order = list(ROW_ICONS)
    return "".join(ROW_ICONS[r["_status"]] for r in sorted(rows, key=lambda r: order.index(r["_status"]))) or "—"


def bar(statuses, width=10):
    """A ten-square progress bar for a list of done/partial/missing: works, partly, not yet."""
    n = len(statuses)
    if not n:
        return "—"
    done, part = statuses.count("done"), statuses.count("partial")
    # Never round a missing row away: while anything is missing the bar keeps a ⬜, while anything is
    # partial it keeps a 🟡, and it is all ✅ only when every row is done.
    cap = width - 1 if done + part < n else width
    reached = min(max(round(width * (done + part) / n), 1 if done + part else 0), cap)
    d = min(round(width * done / n), reached - 1 if part else reached)
    return "✅" * d + "🟡" * (reached - d) + "⬜" * (width - reached)


def gate_statuses(gate):
    """Every row of a gate's slices; a slice without rows, or with work beyond them, counts as one more."""
    out = []
    for s in gate["slices"]:
        out += [r["_status"] for r in s["rows"]]
        if not s["rows"] or (s["status"] != "shipped" and count(s["rows"], "done") == len(s["rows"])):
            out.append(AS_ROW.get(s["status"], "missing"))
    return out


def job_rows(catalog):
    """[(job, must rows, expected rows)] from the station catalog's ### sections."""
    jobs = {}
    for row in catalog.values():
        if row["_catalog"] == STATION_CATALOG and row["_heading"] and not row["_proposed"]:
            jobs.setdefault(row["_heading"], []).append(row)
    return [(job, [r for r in rows if r["_tier"] == "must"], [r for r in rows if r["_tier"] == "expected"])
            for job, rows in jobs.items()]


def render_gate(gate):
    out = ["", f"## {gate['name']}", "",
           f"**Goal:** {gate['goal'].rstrip('.')}. [Details](Documents/milestones/{gate['file']})", ""]
    with_rows = [s for s in gate["slices"] if s["rows"]]
    if with_rows:
        out += [f"Each square is one thing you can do: {ROW_LEGEND}.", "",
                "| | Part | What it means for a player | |", "|---|---|---|---|"]
    else:
        out += ["| | Part | What it means for a player |", "|---|---|---|"]
    for s in gate["slices"]:
        line = f"| {ICONS[s['status']]} | **{s['name']}** | {s['view']} |"
        out.append(line + (f" {row_squares(s['rows'])} |" if with_rows else ""))
    if with_rows:
        out += ["", "<details><summary>Everything in this goal, piece by piece</summary>", "",
                "| | Part | What you can do |", "|---|---|---|"]
        out += [f"| {ROW_ICONS[r['_status']]} | {s['name']} | {ct.clean(r['Interaction'])} |"
                for s in with_rows for r in s["rows"]]
        out += ["", "</details>"]
    if gate["finish"]:
        out += ["", f"**Finish line:** {gate['finish'].rstrip('.')}."]
    return out


def render_roadmap(gates, catalog):
    out = [
        "<!-- Generated by Tools/generate_roadmap.py from Documents/milestones/. Do not edit by hand. -->",
        "",
        "# Roadmap",
        "",
        "Where the game is at, in plain language. This page is for players, testers and visitors.",
        "It is generated from the gate docs in [Documents/milestones/](Documents/milestones/INDEX.md),",
        "which contributors and agents work from.",
        "",
        f"**Legend:** {LEGEND}",
        "",
        "## The big picture",
        "",
        "The game grows towards a few **goals**, each about what a round offers its players. Work on them",
        "runs side by side, and regular public playtests try out whatever is new.",
        "",
        "| Goal | What you'll be able to do | Progress |",
        "|------|---------------------------|----------|",
    ]
    out += [f"| [{g['name']}](#{anchor(g['name'])}) | {g['summary']} | {progress(g)} |" for g in gates]
    out += [
        "",
        "What already works, system by system, is in the",
        "[coverage table](Documents/architecture/INDEX.md#coverage-table).",
    ]
    for g in gates:
        out += render_gate(g)
    out += ["", "## Jobs", "",
            f"How far each job is, across all the goals above: {ROW_LEGEND}. **Basics** is the least that makes a",
            "job worth playing, **full shift** what an SS13 player expects of it.",
            "[Details](Documents/milestones/expected-content-station.md)", "",
            "| Job | Basics | Full shift |", "|---|---|---|"]
    out += [f"| {job} | {row_squares(must)} | {row_squares(expected)} |" for job, must, expected in job_rows(catalog)]
    out += [
        "",
        "## Not on the roadmap yet",
        "",
        "Each goal's details page has an **Explicitly deferred** section listing what it leaves out on purpose.",
        "",
    ]
    return "\n".join(out)


def render_readme_block(gates):
    out = [
        README_START,
        "<!-- Generated by Tools/generate_roadmap.py. Do not edit by hand. -->",
        "",
        "| Goal | Progress |",
        "|---|---|",
    ]
    out += [f"| **{g['name']}**: {g['summary']} | {bar(gate_statuses(g))} |" for g in gates if not g["enabler"]]
    out += ["", f"Each bar shows how much of what players should be able to do already works: {ROW_LEGEND}."]
    enablers = [g for g in gates if g["enabler"]]
    if enablers:
        out.append("Behind the scenes: " + " · ".join(f"{g['name']}, {progress(g)}" for g in enablers) + ".")
    out += [
        "",
        "**[Read the roadmap →](ROADMAP.md)**, with every goal piece by piece and how far each job is.",
        README_END,
    ]
    return "\n".join(out)


def splice_readme(readme, block):
    start, end = readme.find(README_START), readme.find(README_END)
    if start < 0 or end < start:
        raise RoadmapError(f"README.md: missing {README_START} / {README_END} markers")
    return readme[:start] + block + readme[end + len(README_END):]


def render_open(gates, catalog, owner):
    """The backlog as plain text: open rows by gate and slice, then the must and expected rows no slice names."""
    show = lambda r: f"    {r['Id']} [{r['_status']}, {r['_tier']}] {ct.clean(r['Interaction'])}"
    out = []
    for g in gates:
        out.append(f"{g['name']} ({g['file']})")
        for s in g["slices"]:
            if s["status"] != "shipped":
                out.append(f"  {s['id']} {s['name']}: {s['status']}")
                out += [show(r) for r in s["rows"] if r["_status"] != "done"]
    out.append("Unscheduled (in no slice; the owner places them)")
    out += [show(r) for r in catalog.values() if r["Id"] not in owner and not r["_proposed"]
            and r["_status"] != "done" and r["_tier"] in ("must", "expected")]
    return "\n".join(out)


def main(argv):
    try:
        gates, catalog, owner = load()
        if "--open" in argv:
            print(render_open(gates, catalog, owner))
            return 0
        roadmap = render_roadmap(gates, catalog)
        readme_old = README.read_text(encoding="utf-8")
        readme = splice_readme(readme_old, render_readme_block(gates))
    except (RoadmapError, CatalogError) as e:
        print(f"generate_roadmap: {e}", file=sys.stderr)
        return 1
    roadmap_old = ROADMAP.read_text(encoding="utf-8") if ROADMAP.exists() else ""
    stale = [p.name for p, new, old in ((ROADMAP, roadmap, roadmap_old), (README, readme, readme_old)) if new != old]
    if "--check" in argv:
        if stale:
            print(f"generate_roadmap: out of date: {', '.join(stale)}. Run python3 Tools/generate_roadmap.py",
                  file=sys.stderr)
            return 1
        print("generate_roadmap: ROADMAP.md and README.md are up to date")
        return 0
    ROADMAP.write_text(roadmap, encoding="utf-8")
    README.write_text(readme, encoding="utf-8")
    print(f"generate_roadmap: wrote {', '.join(stale) or 'nothing (already up to date)'}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
