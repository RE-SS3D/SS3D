#!/usr/bin/env python3
"""Generate ROADMAP.md and the README "Where the game is at" block from Documents/milestones/.

The gate docs are the source of truth. Each gate doc needs:
  - a `> Goal:` and a `> Roadmap: <Name> — <one-line player summary>` header line
  - a `## Slices` table with `Id`, `Status` and `Player view` columns

A gate doc may also carry `> Catalog: <catalog file>, stage <tier>`. Its slices are then backed by
that catalog's rows: a row belongs to the slice named in its `Slice` column, and to the stage named by
its `Tier`. Each such row becomes a square, and a slice with rows must have the status its rows give
(all done: shipped; none done or partial: pending; otherwise partial), or `--check` fails. Gates that
share a catalog are drawn together as one table, one line per slice and one column per gate.

A gate doc may instead carry `> Catalog: <catalog file>, by gate`. Its README bar then counts that
catalog's rows in the first BY_GATE_COLUMNS column (the Playtest 1 rows). Its slices still drive
ROADMAP.md.

In the README each gameplay goal is one line with a ten-square bar of its catalog rows (Now, Next,
Then), plus a Later line counting the jobs the station roster holds for MVP3 and MVP4. Gates whose Pillars cell in the Gates
table reads "enabler" are shown on one line under the others.

Gate order comes from the Gates table in Documents/milestones/INDEX.md. A slice's icon comes
from the first word of its Status cell: shipped, partial, pending or blocked. A slice whose
Player view starts with "Finish line:" is shown as the gate's finish line, not counted.

Usage:
  python3 Tools/generate_roadmap.py          # rewrite ROADMAP.md and the README block
  python3 Tools/generate_roadmap.py --check  # exit 1 if either is out of date
"""

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
MILESTONES = ROOT / "Documents" / "milestones"
ROADMAP = ROOT / "ROADMAP.md"
README = ROOT / "README.md"
README_START = "<!-- roadmap:start -->"
README_END = "<!-- roadmap:end -->"
FINISH = "Finish line:"

ICONS = {"shipped": "✅", "partial": "🟡", "pending": "⬜", "blocked": "⛔"}
ORDER = list(ICONS)
LEGEND = "✅ done · 🟡 partly there · ⬜ not started · ⛔ blocked"


class RoadmapError(Exception):
    pass


def table_rows(lines):
    """Yield each markdown table row in `lines` as a list of stripped cells."""
    for line in lines:
        if line.startswith("|"):
            yield [c.strip() for c in line.strip().strip("|").split("|")]


def section(text, heading):
    lines, inside = [], False
    for line in text.splitlines():
        if line.startswith("## "):
            inside = line.strip() == heading
            continue
        if inside:
            lines.append(line)
    return lines


def gate_files():
    text = (MILESTONES / "INDEX.md").read_text(encoding="utf-8")
    files = []
    rows = list(table_rows(section(text, "## Gates")))
    pillars = rows[0].index("Pillars") if rows and "Pillars" in rows[0] else None
    for cells in rows:
        m = re.search(r"\]\(([\w.-]+\.md)\)", cells[-1])
        if m:
            enabler = pillars is not None and "enabler" in cells[pillars].lower()
            files.append((m.group(1), enabler))
    if not files:
        raise RoadmapError("no gate links found in the Gates table of Documents/milestones/INDEX.md")
    return files


def header(text, key, path):
    m = re.search(rf"^>\s*{key}:\s*(.+)$", text, re.MULTILINE)
    if not m:
        raise RoadmapError(f"{path}: missing `> {key}:` header line")
    return m.group(1).strip()


ROW_ID = re.compile(r"^[A-Z]+\d+$")
ROW_ICONS = {"done": "✅", "partial": "🟡", "missing": "⬜"}


def load_catalog(filename):
    """Map slice id -> stage -> [(row id, status, interaction)] for a catalog's live rows."""
    text = (MILESTONES / filename).read_text(encoding="utf-8")
    rows, head = {}, None
    for cells in table_rows(text.splitlines()):
        if cells and cells[0] == "Id":
            head = cells if {"Tier", "Slice", "SS3D", "Interaction"} <= set(cells) else None
            continue
        if not head or len(cells) != len(head) or not ROW_ID.match(cells[0]):
            continue
        row = dict(zip(head, cells))
        if "(proposed)" in row.get("Note", ""):
            continue
        tier = re.match(r"\w+", row["Tier"])
        word = re.match(r"\w+", row["SS3D"])
        status = word.group(0).lower() if word else ""
        if not tier or status not in ROW_ICONS:
            continue
        text_ = re.sub(r"\*\*|⚑\s*", "", row["Interaction"]).strip()
        rows.setdefault(row["Slice"], {}).setdefault(tier.group(0).lower(), []).append((cells[0], status, text_))
    return rows


def rows_status(rows):
    done = sum(s == "done" for _, s, _ in rows)
    if done == len(rows):
        return "shipped"
    if done + sum(s == "partial" for _, s, _ in rows) == 0:
        return "pending"
    return "partial"


def row_squares(rows):
    order = list(ROW_ICONS)
    return "".join(ROW_ICONS[s] for _, s, _ in sorted(rows, key=lambda r: order.index(r[1])))


# Column title and the Gate values (prefixes; "—" exactly, for rows already done) that fill it.
BY_GATE_COLUMNS = [("Playtest 1", ("PT1", "—")), ("After the playtest", ("After PT1",))]
BY_GATE_SECTIONS = {
    "Operatives": "Operatives: spawn geared, take the disk and arm the nuke",
    "Crew by job": "Crew: five jobs defend the station and the disk",
    "Universal": "Everyone: move, fight, drag a body and survive space",
}


def load_by_gate(filename):
    """[(label, [rows per BY_GATE_COLUMNS column])] for a catalog whose rows carry a Gate column."""
    text = (MILESTONES / filename).read_text(encoding="utf-8")
    out, current, head = [], None, None
    for line in text.splitlines():
        if line.startswith("## "):
            title = line[3:].strip()
            current = (BY_GATE_SECTIONS[title], [[] for _ in BY_GATE_COLUMNS]) if title in BY_GATE_SECTIONS else None
            if current:
                out.append(current)
            head = None
            continue
        if not current or not line.startswith("|"):
            continue
        cells = [c.strip() for c in line.strip().strip("|").split("|")]
        if cells and cells[0] == "Id":
            head = cells
            continue
        if not head or len(cells) != len(head) or not ROW_ID.match(cells[0]):
            continue
        row = dict(zip(head, cells))
        tier = (re.match(r"\w+", row["Tier"]) or [""])[0].lower()
        word = re.match(r"\w+", row["SS3D"])
        status = word.group(0).lower() if word else ""
        if tier not in ("must", "expected") or status not in ROW_ICONS:
            continue
        for i, (_, gates) in enumerate(BY_GATE_COLUMNS):
            if any(row["Gate"] == g if g == "—" else row["Gate"].startswith(g) for g in gates):
                current[1][i].append((cells[0], status, row["Interaction"]))
                break
    return out


def roster_later(filename):
    """Job names from the station catalog's MVP3 and MVP4 roster tables, without proposed or SS14-only jobs."""
    text = (MILESTONES / filename).read_text(encoding="utf-8")
    out, key = {}, None
    for line in text.splitlines():
        if line.startswith("### "):
            m = re.match(r"### (MVP\d)", line)
            key = m.group(1) if m and m.group(1) != "MVP2" else None
            continue
        if line.startswith("## "):
            key = None
        if not key or not line.startswith("| ") or line.startswith("| Job"):
            continue
        cells = [c.strip() for c in line.strip().strip("|").split("|")]
        if "(proposed)" in line or "SS14 only" in cells[1]:
            continue
        out.setdefault(key, []).append(re.sub(r"\s*\(.*?\)", "", cells[0]).strip())
    return out


def parse_gate(filename, enabler=False):
    path = f"Documents/milestones/{filename}"
    text = (MILESTONES / filename).read_text(encoding="utf-8")
    name, _, summary = header(text, "Roadmap", path).partition(" — ")
    if not summary:
        raise RoadmapError(f"{path}: `> Roadmap:` must read `<Name> — <summary>`")
    rows = list(table_rows(section(text, "## Slices")))
    if not rows:
        raise RoadmapError(f"{path}: no `## Slices` table")
    head = rows[0]
    try:
        cid, cstatus, cview = head.index("Id"), head.index("Status"), head.index("Player view")
    except ValueError:
        raise RoadmapError(f"{path}: Slices table needs Id, Status and Player view columns") from None
    cname = head.index("Name") if "Name" in head else None
    catalog, stage, by_gate = None, None, None
    m = re.search(r"^>\s*Catalog:\s*([\w.-]+\.md),\s*stage\s+(\w+)\s*$", text, re.MULTILINE)
    if m:
        catalog, stage = m.group(1), m.group(2).lower()
        catalog_rows = load_catalog(catalog)
    m = re.search(r"^>\s*Catalog:\s*([\w.-]+\.md),\s*by gate\s*$", text, re.MULTILINE)
    if m:
        by_gate = load_by_gate(m.group(1))
    slices, finish, rowmap, names, drift = [], None, {}, {}, []
    for cells in rows[2:]:
        sid, view = cells[cid], cells[cview]
        word = re.match(r"\w+", cells[cstatus])
        status = word.group(0).lower() if word else ""
        if status not in ICONS:
            raise RoadmapError(f"{path}: slice {sid} status must start with one of {', '.join(ICONS)}")
        if not view:
            raise RoadmapError(f"{path}: slice {sid} has an empty Player view")
        if view.startswith(FINISH):
            finish = (sid, view[len(FINISH):].strip())
            continue
        slices.append((sid, status, view))
        if cname is not None:
            bold = re.search(r"\*\*(.+?)\*\*", cells[cname])
            names[sid] = bold.group(1) if bold else cells[cname]
        if catalog:
            own = catalog_rows.get(sid, {}).get(stage, [])
            if own:
                rowmap[sid] = own
                want = rows_status(own)
                if want != status:
                    drift.append(f"{sid} is `{status}` but its {stage} rows in {catalog} say `{want}`")
    if drift:
        raise RoadmapError(f"{path}: slice status out of step with the catalog: " + "; ".join(drift))
    return {
        "enabler": enabler,
        "by_gate": by_gate,
        "catalog": catalog,
        "stage": stage,
        "rows": rowmap,
        "names": names,
        "name": name.strip(),
        "summary": summary.strip(),
        "goal": header(text, "Goal", path),
        "file": filename,
        "slices": slices,
        "finish": finish,
    }


def anchor(title):
    return re.sub(r"[^\w\- ]", "", title.lower()).replace(" ", "-")


def progress(gate):
    statuses = [s for _, s, _ in gate["slices"]]
    text = f"{statuses.count('shipped')} of {len(statuses)} done"
    for word, label in (("partial", "partial"), ("blocked", "blocked")):
        if statuses.count(word):
            text += f", {statuses.count(word)} {label}"
    return text


def squares(gate):
    statuses = sorted((s for _, s, _ in gate["slices"]), key=ORDER.index)
    return "".join(ICONS[s] for s in statuses)


def slice_cell(gate, sid):
    """Squares for one slice of a gate: its catalog rows, or its own status icon."""
    if sid in gate["rows"]:
        return row_squares(gate["rows"][sid])
    for s_id, status, _ in gate["slices"]:
        if s_id == sid:
            return ICONS[status]
    return "—"


def catalog_groups(gates):
    """Gameplay gates without a catalog, then groups of gates that share one, in gate order."""
    plain, groups = [], {}
    for g in gates:
        if g["enabler"]:
            continue
        if g["catalog"]:
            if g["catalog"] not in groups:
                groups[g["catalog"]] = []
                plain.append(groups[g["catalog"]])
            groups[g["catalog"]].append(g)
        else:
            plain.append(g)
    return plain


def group_slices(group):
    seen, order = set(), []
    for g in group:
        for sid, _, _ in g["slices"]:
            if sid not in seen:
                seen.add(sid)
                order.append((sid, g))
    return order


def group_titles(group):
    """The group's shared name and each gate's stage name: "Station round" and ["Basics", "Full shift"]."""
    names = [g["name"] for g in group]
    title = names[0].partition(": ")[0]
    if all(n.startswith(title + ": ") for n in names):
        return title, [n[len(title) + 2:].capitalize() for n in names]
    return title, names


def slice_label(view):
    label, sep, rest = view.partition(": ")
    return (label, rest) if sep and len(label) < 30 else (None, view)


def group_table(group):
    _, titles = group_titles(group)
    out = ["| | " + " | ".join(titles) + " |", "|---|" + "---|" * len(group)]
    for sid, first in group_slices(group):
        label, rest = slice_label(next(v for s, _, v in first["slices"] if s == sid))
        view = f"**{label}**: {rest}" if label else rest
        out.append(f"| {view} | " + " | ".join(slice_cell(g, sid) for g in group) + " |")
    return out


def group_progress(group):
    _, titles = group_titles(group)
    parts = []
    for g, stage in zip(group, titles):
        rows = [r for rs in g["rows"].values() for r in rs]
        done = sum(s == "done" for _, s, _ in rows)
        parts.append(f"{stage}: {done} of {len(rows)} things done")
    return " · ".join(parts)


ROW_LEGEND = "✅ works · 🟡 partly · ⬜ not yet"


def render_group(group):
    title, titles = group_titles(group)
    out = ["", f"## {title}", ""]
    out += [f"- **{stage}:** {g['goal'].rstrip('.')}. [Details](Documents/milestones/{g['file']})"
            for g, stage in zip(group, titles)]
    out += ["", f"Each square is one thing that job can do: {ROW_LEGEND}. A single square is a shared piece "
            "of the round that has no list of its own yet.", ""]
    out += group_table(group)
    out += ["", "What each job can do (click to expand):"]
    for sid, first in group_slices(group):
        if not any(sid in g["rows"] for g in group):
            continue
        label, _ = slice_label(next(v for s, _, v in first["slices"] if s == sid))
        out += ["", f"<details><summary><b>{label or first['names'].get(sid, sid)}</b></summary>", "",
                "| | What you can do | Stage |", "|---|---|---|"]
        for g, stage in zip(group, titles):
            out += [f"| {ROW_ICONS[s]} | {text_} | {stage} |" for _, s, text_ in g["rows"].get(sid, [])]
        out += ["", "</details>"]
    finishes = [f"{stage}: {g['finish'][1].rstrip('.')}" for g, stage in zip(group, titles) if g["finish"]]
    if finishes:
        out += ["", "**Finish lines.** " + ". ".join(finishes) + "."]
    return out


def render_roadmap(gates):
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
        "The game is built towards a few **playable goals**: things a group of people can sit down and",
        "do end to end. Each goal is split into **slices**, the smaller pieces that have to work first.",
        "",
        "| Goal | What you'll be able to do | Progress |",
        "|------|---------------------------|----------|",
    ]
    items = catalog_groups(gates) + [g for g in gates if g["enabler"]]
    for item in items:
        if isinstance(item, list):
            title, titles = group_titles(item)
            summary = "Job by job: " + ", then ".join(s.lower() for s in titles)
            out.append(f"| [{title}](#{anchor(title)}) | {summary} | {group_progress(item)} |")
        else:
            out.append(f"| [{item['name']}](#{anchor(item['name'])}) | {item['summary']} | {progress(item)} |")
    out += [
        "",
        "What already works, system by system, is in the",
        "[coverage table](Documents/architecture/INDEX.md#coverage-table).",
    ]
    for item in items:
        if isinstance(item, list):
            out += render_group(item)
            continue
        g = item
        out += [
            "",
            f"## {g['name']}",
            "",
            f"**Goal:** {g['goal'].rstrip('.')}. [Details](Documents/milestones/{g['file']})",
            "",
            "| | Slice | What it means for a player |",
            "|---|---|---|",
        ]
        out += [f"| {ICONS[s]} | {sid} | {view} |" for sid, s, view in g["slices"]]
        if g["finish"]:
            sid, view = g["finish"]
            out += ["", f"**Finish line ({sid}):** {view.rstrip('.')}."]
    out += [
        "",
        "## Not on the roadmap yet",
        "",
        "Each goal's details page has an **Explicitly deferred** section listing what it leaves out on purpose.",
        "",
    ]
    return "\n".join(out)


def bar(rows, width=10):
    """A ten-square progress bar for a list of catalog rows: works, partly, not yet."""
    n = len(rows)
    if not n:
        return "—"
    done = sum(s == "done" for _, s, _ in rows)
    part = sum(s == "partial" for _, s, _ in rows)
    d = round(width * done / n)
    if done < n:
        d = min(d, width - 1)
    p = min(round(width * (done + part) / n) - d, width - d)
    if part and not p and d + p < width:
        p = 1
    return "✅" * d + "🟡" * p + "⬜" * (width - d - p)


def gate_rows(gate):
    if gate["by_gate"]:
        return [r for _, columns in gate["by_gate"] for r in columns[0]]
    rows = [r for rs in gate["rows"].values() for r in rs]
    if gate["catalog"]:  # a shared slice with no catalog rows yet (Traitor, Evac) counts as one item
        as_row = {"shipped": "done", "partial": "partial"}
        rows += [(sid, as_row.get(s, "missing"), view) for sid, s, view in gate["slices"] if sid not in gate["rows"]]
    return rows


def render_readme_block(gates):
    out = [
        README_START,
        "<!-- Generated by Tools/generate_roadmap.py. Do not edit by hand. -->",
        "",
        "| | Goal | Progress |",
        "|---|---|---|",
    ]
    labels = iter(["Now", "Next", "Then", "Then"])
    later_from = None
    for g in gates:
        if g["enabler"]:
            continue
        if g["catalog"]:
            later_from = g["catalog"]
        rows = gate_rows(g)
        out.append(f"| {next(labels, 'Then')} | **{g['name']}**: {g['summary']} | {bar(rows) if rows else squares(g)} |")
    if later_from:
        later = roster_later(later_from)
        if later:
            counts = " and ".join(f"{len(v)} more jobs" if k == "MVP3" else f"then {len(v)}" for k, v in sorted(later.items()))
            out.append(f"| Later | **Departments with depth, then the full crew**: {counts} | ⬜⬜⬜⬜⬜⬜⬜⬜⬜⬜ |")
    enablers = [g for g in gates if g["enabler"]]
    done = lambda g: sum(s == "shipped" for _, s, _ in g["slices"])
    out += [
        "",
        f"Each bar shows how much of what players should be able to do already works: {ROW_LEGEND}.",
    ]
    if enablers:
        out.append("Infrastructure: " + " · ".join(f"{g['name']}, {done(g)} of {len(g['slices'])} steps done" for g in enablers) + ".")
    out += [
        "",
        "**[Read the roadmap →](ROADMAP.md)**, with the station round job by job.",
        README_END,
    ]
    return "\n".join(out)


def splice_readme(readme, block):
    start, end = readme.find(README_START), readme.find(README_END)
    if start < 0 or end < start:
        raise RoadmapError(f"README.md: missing {README_START} / {README_END} markers")
    return readme[:start] + block + readme[end + len(README_END):]


def main(argv):
    check = "--check" in argv
    try:
        gates = [parse_gate(f, enabler) for f, enabler in gate_files()]
        roadmap = render_roadmap(gates)
        readme_old = README.read_text(encoding="utf-8")
        readme = splice_readme(readme_old, render_readme_block(gates))
    except RoadmapError as e:
        print(f"generate_roadmap: {e}", file=sys.stderr)
        return 1
    roadmap_old = ROADMAP.read_text(encoding="utf-8") if ROADMAP.exists() else ""
    stale = [p.name for p, new, old in ((ROADMAP, roadmap, roadmap_old), (README, readme, readme_old)) if new != old]
    if check:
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
