#!/usr/bin/env python3
r"""Generate Documents/art-wishlist.md from the expected-content catalogs.

The catalogs (Documents/milestones/expected-content*.md) are the source of truth. A row whose
Art cell contains `none: <item>` needs that item made; the item text runs to the next `;` or the
end of the cell, and the words before any `(` name it, so rows that need the same thing share one
wishlist entry. A row whose Art cell names SS3D-Art models (`SS3D-Art` followed by backticked stems) has its art already made but
not imported. Rows that are done, dropped or still only proposed are left out.

Entries are ordered by when the game needs them: the stage of the earliest row that needs the item
(Playtest 1, then the rest of Nuke Ops, the station round's basics, its full shift, MVP3,
unscheduled, later), then by tier, then by how many rows need it.

Usage:
  python3 Tools/generate_art_wishlist.py          # rewrite Documents/art-wishlist.md
  python3 Tools/generate_art_wishlist.py --check  # exit 1 if it is out of date
"""

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
MILESTONES = ROOT / "Documents" / "milestones"
OUT = ROOT / "Documents" / "art-wishlist.md"
CATALOGS = ["expected-content.md", "expected-content-station.md"]
ROW_ID = re.compile(r"^[A-Z]+\d+$")

STAGES = [
    "Playtest 1",
    "Nuke Ops, after Playtest 1",
    "Station round: basics",
    "Station round: full shift",
    "MVP3: departments",
    "Unscheduled",
    "Later",
]
STAGE_INTRO = {
    "Playtest 1": "Needed for the first public playtest, a Nuclear Operatives round.",
    "Nuke Ops, after Playtest 1": "Part of the Nuke Ops round, needed soon after the playtest.",
    "Station round: basics": "Every station job doing its basics: the next playable goal.",
    "Station round: full shift": "Every station job doing what an SS13 player expects of it.",
    "MVP3: departments": "Heads of staff and the second job in each department.",
    "Unscheduled": "Wanted, but nobody has decided when.",
    "Later": "Nice to have.",
}
TIERS = ["must", "expected", "later"]


def table_rows(text):
    head = None
    for line in text.splitlines():
        if not line.startswith("|"):
            head = None
            continue
        cells = [c.strip() for c in line.strip().strip("|").split("|")]
        if cells and cells[0] == "Id":
            head = cells
            continue
        if head and len(cells) == len(head) and ROW_ID.match(cells[0]):
            yield dict(zip(head, cells))


def headings(text):
    """Map each row id to the nearest ### heading above it (the job, in the station catalog)."""
    job, out = None, {}
    for line in text.splitlines():
        if line.startswith("## "):
            job = None
        elif line.startswith("### "):
            job = line[4:].strip()
        elif line.startswith("| ") and job:
            rid = line.strip().strip("|").split("|")[0].strip()
            if ROW_ID.match(rid):
                out[rid] = job
    return out


def stage_of(row):
    tier = (re.match(r"\w+", row["Tier"]) or [""])[0].lower()
    if tier in ("dropped",):
        return None
    if "Slice" in row:  # station catalog: the tier is the stage, unless the row is held back
        where = row["Slice"]
        if where.startswith("MVP3"):
            return "MVP3: departments"
        if where.startswith("MVP4") or tier == "later":
            return "Later"
        if where in ("—", ""):
            return None
        return "Station round: basics" if tier == "must" else "Station round: full shift"
    gate = row["Gate"]
    if tier == "later":
        return "Later"
    if gate.startswith("PT1"):
        return "Playtest 1"
    if gate.startswith("After PT1"):
        return "Nuke Ops, after Playtest 1"
    if gate.startswith("Station"):
        return "Station round: basics" if tier == "must" else "Station round: full shift"
    if gate.startswith("Unscheduled"):
        return "Unscheduled"
    return None


def clean(text):
    return re.sub(r"\*\*|⚑\s*", "", text).strip()


def collect():
    wanted, imports = {}, {}
    for name in CATALOGS:
        text = (MILESTONES / name).read_text(encoding="utf-8")
        jobs = headings(text)
        for row in table_rows(text):
            if "(proposed)" in row.get("Note", "") or row.get("SS3D", "").startswith("done"):
                continue
            stage = stage_of(row)
            if not stage:
                continue
            tier = (re.match(r"\w+", row["Tier"]) or [""])[0].lower()
            use = {"id": row["Id"], "what": clean(row["Interaction"]), "job": jobs.get(row["Id"]),
                   "stage": stage, "tier": tier, "catalog": name}
            art = row.get("Art", "")
            m = re.search(r"\bnone:\s*([^;]+)", art)
            if m:
                item = m.group(1).strip().rstrip(".")
                key = item.split(" (")[0].strip().lower()
                entry = wanted.setdefault(key, {"item": item, "uses": []})
                if "(see " in entry["item"] and "(see " not in item:
                    entry["item"] = item
                entry["uses"].append(use)
            m = re.search(r"SS3D-Art\s+((?:`[^`]+`(?:,\s*|\s+and\s+)?)+)", art)
            if m and STAGES.index(stage) <= STAGES.index("Station round: full shift"):
                for stem in re.findall(r"`([^`]+)`", m.group(1)):
                    imports.setdefault(stem, []).append(use)
    return wanted, imports


def rank(uses):
    first = min(uses, key=lambda u: (STAGES.index(u["stage"]), TIERS.index(u["tier"]) if u["tier"] in TIERS else 9))
    return STAGES.index(first["stage"]), TIERS.index(first["tier"]) if first["tier"] in TIERS else 9, -len(uses)


def for_text(uses):
    parts = []
    for u in sorted(uses, key=lambda u: (STAGES.index(u["stage"]), u["id"])):
        who = f"{u['job']}: " if u["job"] else ""
        parts.append(f"{who}{u['what'][0].lower() + u['what'][1:]} ({u['id']})")
    return "<br>".join(parts)


def render(wanted, imports):
    out = [
        "<!-- Generated by Tools/generate_art_wishlist.py from Documents/milestones/expected-content*.md. Do not edit by hand. -->",
        "",
        "# Art wishlist",
        "",
        "Art the game needs and doesn't have yet, in the order it's needed. It's for artists who want to help:",
        "pick the highest entry nobody is working on, say so on Discord, and submit the model to",
        "[RE-SS3D/SS3D-Art](https://github.com/RE-SS3D/SS3D-Art).",
        "",
        "The list is generated from the expected-content catalogs",
        "([Nuke Ops](milestones/expected-content.md), [station round](milestones/expected-content-station.md)):",
        "every interaction a player should have, with a note of the art it needs. An entry leaves this list",
        "once its model is in SS3D-Art and the catalog row is updated. Uniforms and other clothing may already",
        "exist in the clothing sources outside SS3D-Art, so ask before starting one.",
        "",
        "Each entry says what it's for. The row ids (N2, CAP7…) point into the catalogs, where the `/tg/`",
        "column names the /tg/station object to use as a visual reference.",
    ]
    by_stage = {}
    for key, entry in wanted.items():
        stage_i, _, _ = rank(entry["uses"])
        by_stage.setdefault(STAGES[stage_i], []).append(entry)
    n = 0
    for stage in STAGES:
        entries = sorted(by_stage.get(stage, []), key=lambda e: (rank(e["uses"]), e["item"].lower()))
        if not entries:
            continue
        out += ["", f"## {stage}", "", STAGE_INTRO[stage], "", "| # | Art to make | What it's for |", "|---|---|---|"]
        for e in entries:
            n += 1
            item = e["item"][0].upper() + e["item"][1:]
            out.append(f"| {n} | {item} | {for_text(e['uses'])} |")
    if imports:
        out += [
            "",
            "## Already modelled, waiting for import",
            "",
            "These models are in SS3D-Art but not in the game yet, and the station round or Nuke Ops needs them.",
            "Importing them is developer work, not art work; it's listed here so nobody models them twice.",
            "",
            "| SS3D-Art model | What it's for |",
            "|---|---|",
        ]
        for stem, uses in sorted(imports.items(), key=lambda kv: (rank(kv[1]), kv[0])):
            out.append(f"| `{stem}` | {for_text(uses)} |")
    out.append("")
    return "\n".join(out)


def main(argv):
    new = render(*collect())
    old = OUT.read_text(encoding="utf-8") if OUT.exists() else ""
    if "--check" in argv:
        if new != old:
            print("generate_art_wishlist: Documents/art-wishlist.md is out of date. "
                  "Run python3 Tools/generate_art_wishlist.py", file=sys.stderr)
            return 1
        print("generate_art_wishlist: Documents/art-wishlist.md is up to date")
        return 0
    OUT.write_text(new, encoding="utf-8")
    print("generate_art_wishlist: wrote Documents/art-wishlist.md" if new != old else
          "generate_art_wishlist: nothing to do")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
