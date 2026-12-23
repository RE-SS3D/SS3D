"""Shared reader for the gate docs and expected-content catalogs in Documents/milestones/.

Used by Tools/generate_roadmap.py and Tools/generate_art_wishlist.py, so both read a catalog the same
way and both fail on the same mistakes instead of skipping a row without a word:
  - a catalog row whose cell count doesn't match its table header (an extra or missing `|`);
  - an SS3D status or Tier value the generators don't know;
  - an id used by two rows;
  - a gate slice whose Rows cell names a row that doesn't exist, is dropped or only proposed, or
    already belongs to another slice.

A catalog row doesn't say which slice it belongs to: the gate doc's Slices table does, in its Rows
column. A row no slice names is unscheduled.

Rows are proposed, and left out of both generated docs, when their Note says "(proposed)" or their
table follows a line starting "**Proposed new rows**" in the same section.

Tests: python3 -m unittest discover -s Tools -p 'test_docs_*.py'
"""

import re
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
MILESTONES = ROOT / "Documents" / "milestones"

ROW_ID = re.compile(r"^[A-Z]+\d+$")
# SS3D column first word -> what a generator counts it as. "unverified" exists in the game but nobody
# has checked it in play, so it counts as not done yet.
STATUSES = {"done": "done", "partial": "partial", "missing": "missing", "unverified": "missing"}
TIERS = ("must", "expected", "later", "dropped")
CATALOGS = ("expected-content.md", "expected-content-station.md")
PROPOSED_TABLE = re.compile(r"^\*\*Proposed new rows\*\*", re.IGNORECASE)


class CatalogError(Exception):
    pass


def split_row(line):
    return [c.strip() for c in line.strip().strip("|").split("|")]


def first_word(cell):
    m = re.match(r"\w+", cell)
    return m.group(0).lower() if m else ""


def table_rows(lines):
    """Yield each markdown table row in `lines` as a list of stripped cells."""
    for line in lines:
        if line.startswith("|"):
            yield split_row(line)


def section(text, heading):
    """The lines under a `## ` heading, up to the next one."""
    lines, inside = [], False
    for line in text.splitlines():
        if line.startswith("## "):
            inside = line.strip() == heading
            continue
        if inside:
            lines.append(line)
    return lines


def read_catalog(filename):
    """Every interaction row of a catalog, checked, as a dict of its cells plus:
    `_status` (done/partial/missing), `_tier`, `_section` (## title), `_heading` (### title or None),
    `_proposed` (bool), `_catalog` (file name) and `_line` (1-based).
    """
    path = f"Documents/milestones/{filename}"
    text = (MILESTONES / filename).read_text(encoding="utf-8")
    out, head = [], None
    sect, sub, proposed = None, None, False
    for n, line in enumerate(text.splitlines(), 1):
        if line.startswith("## "):
            sect, sub, proposed, head = line[3:].strip(), None, False, None
            continue
        if line.startswith("### "):
            sub, proposed, head = line[4:].strip(), False, None
            continue
        if not line.startswith("|"):
            head = None
            if PROPOSED_TABLE.match(line):
                proposed = True
            continue
        cells = split_row(line)
        if cells and cells[0] == "Id":
            head = cells if {"Tier", "SS3D", "Interaction"} <= set(cells) else None
            continue
        if not head or not ROW_ID.match(cells[0]):
            continue
        where = f"{path}:{n} ({cells[0]})"
        if len(cells) != len(head):
            raise CatalogError(f"{where}: {len(cells)} cells but the table has {len(head)} columns "
                               "(a stray or missing `|`?)")
        row = dict(zip(head, cells))
        status = STATUSES.get(first_word(row["SS3D"]))
        if not status:
            raise CatalogError(f"{where}: SS3D `{row['SS3D'][:30]}` must start with one of {', '.join(STATUSES)}")
        tier = first_word(row["Tier"])
        if tier not in TIERS:
            raise CatalogError(f"{where}: Tier `{row['Tier'][:30]}` must start with one of {', '.join(TIERS)}")
        row.update(_status=status, _tier=tier, _section=sect, _heading=sub, _line=n, _catalog=filename,
                   _proposed=proposed or "(proposed)" in row.get("Note", ""))
        out.append(row)
    return out


def read_all():
    """Row id -> row, for every catalog in CATALOGS."""
    rows = {}
    for filename in CATALOGS:
        for row in read_catalog(filename):
            if row["Id"] in rows:
                raise CatalogError(f"Documents/milestones/{filename}:{row['_line']}: id {row['Id']} is already used in "
                                   f"{rows[row['Id']]['_catalog']}")
            rows[row["Id"]] = row
    return rows


def gate_files():
    """[(gate file, is an enabler)] in the order of the Gates table in Documents/milestones/INDEX.md."""
    text = (MILESTONES / "INDEX.md").read_text(encoding="utf-8")
    rows = list(table_rows(section(text, "## Gates")))
    pillars = rows[0].index("Pillars") if rows and "Pillars" in rows[0] else None
    files = []
    for cells in rows:
        m = re.search(r"\]\(([\w.-]+\.md)\)", cells[-1])
        if m:
            files.append((m.group(1), pillars is not None and "enabler" in cells[pillars].lower()))
    if not files:
        raise CatalogError("no gate links found in the Gates table of Documents/milestones/INDEX.md")
    return files


def read_slices(filename):
    """The Slices table of a gate doc, as one dict of cells per slice."""
    path = f"Documents/milestones/{filename}"
    rows = list(table_rows(section((MILESTONES / filename).read_text(encoding="utf-8"), "## Slices")))
    if not rows:
        raise CatalogError(f"{path}: no `## Slices` table")
    head = rows[0]
    if not {"Id", "Name", "Status", "Rows", "Player view"} <= set(head):
        raise CatalogError(f"{path}: Slices table needs Id, Name, Status, Rows and Player view columns")
    for cells in rows[2:]:
        if len(cells) != len(head):
            raise CatalogError(f"{path}: slice {cells[0]} has {len(cells)} cells but the table has {len(head)} columns "
                               "(a stray or missing `|`?)")
    return [dict(zip(head, cells)) for cells in rows[2:]]


def assign(catalog, gates):
    """Row id -> (gate file, slice id), from the Rows cells of `gates` ([(gate file, is an enabler)])."""
    owner = {}
    for filename, _ in gates:
        for sl in read_slices(filename):
            where = f"Documents/milestones/{filename}: slice {sl['Id']}"
            for rid in row_ids(sl["Rows"], where):
                if rid not in catalog:
                    raise CatalogError(f"{where} names row {rid}, which is in no catalog")
                if catalog[rid]["_proposed"] or catalog[rid]["_tier"] == "dropped":
                    raise CatalogError(f"{where} names row {rid}, which is dropped or only proposed")
                if rid in owner:
                    raise CatalogError(f"{where} names row {rid}, which already belongs to {owner[rid][1]} "
                                       f"in {owner[rid][0]}")
                owner[rid] = (filename, sl["Id"])
    return owner


def row_ids(cell, where):
    """The ids in a Rows cell: `ENG5, ENG10`, or `—` for none."""
    if cell == "—":
        return []
    ids = [c.strip() for c in cell.split(",")]
    for rid in ids:
        if not ROW_ID.match(rid):
            raise CatalogError(f"{where}: Rows must be catalog ids separated by commas, or —, not `{cell}`")
    return ids


def clean(text):
    """An Interaction cell without bold or the ⚑ marker."""
    return re.sub(r"\*\*|⚑\s*", "", text).strip()
