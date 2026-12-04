"""Shared reader for the gate docs and expected-content catalogs in Documents/milestones/.

Used by Tools/generate_roadmap.py and Tools/generate_art_wishlist.py, so both read a catalog the same
way and both fail on the same mistakes instead of skipping a row without a word:
  - a catalog row whose cell count doesn't match its table header (an extra or missing `|`);
  - an SS3D status, Tier, Gate or Slice value the generators don't know;
  - a `> Catalog:` header line that isn't `<file>.md, stage <tier>` or `<file>.md, by gate`.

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
# Gate column of a by-gate catalog: values starting with one of these, or "—" for rows already done.
GATE_PREFIXES = ("PT1", "After PT1", "Station", "Unscheduled")
# Slice column of a stage catalog: a slice id from a gate doc that reads it, or one of these.
SLICE_HOLDS = ("MVP3", "MVP4", "—")
CATALOG_LINE = re.compile(r"^>\s*Catalog:(.*)$", re.MULTILINE)
CATALOG_FORM = re.compile(r"^\s*([\w.-]+\.md),\s*(?:stage\s+(\w+)|(by gate))\s*$")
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


def catalog_header(text, path):
    """(catalog file, stage or None, by_gate) from a gate doc's `> Catalog:` line, or None without one."""
    m = CATALOG_LINE.search(text)
    if not m:
        return None
    form = CATALOG_FORM.match(m.group(1))
    if not form:
        raise CatalogError(f"{path}: `> Catalog:` must read `<file>.md, stage <tier>` or `<file>.md, by gate`, "
                           f"not `{m.group(1).strip()}`")
    filename, stage, by_gate = form.group(1), form.group(2), bool(form.group(3))
    if not (MILESTONES / filename).exists():
        raise CatalogError(f"{path}: `> Catalog:` names {filename}, which isn't in Documents/milestones/")
    if stage and stage.lower() not in TIERS:
        raise CatalogError(f"{path}: `> Catalog:` stage `{stage}` isn't a tier ({', '.join(TIERS)})")
    return filename, stage.lower() if stage else None, by_gate


def stage_slices(filename):
    """Slice ids of the gate docs that read `filename` by stage, so a catalog row's Slice can be checked."""
    ids = set()
    for doc in sorted(MILESTONES.glob("*.md")):
        text = doc.read_text(encoding="utf-8")
        header = catalog_header(text, f"Documents/milestones/{doc.name}")
        if not header or header[0] != filename or header[2]:
            continue
        rows = list(table_rows(section(text, "## Slices")))
        if rows and "Id" in rows[0]:
            ids.update(cells[rows[0].index("Id")] for cells in rows[2:])
    return ids


def read_catalog(filename):
    """Every interaction row of a catalog, checked, as a dict of its cells plus:
    `_status` (done/partial/missing), `_tier`, `_section` (## title), `_heading` (### title or None),
    `_proposed` (bool) and `_line` (1-based).
    """
    path = f"Documents/milestones/{filename}"
    text = (MILESTONES / filename).read_text(encoding="utf-8")
    slices = None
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
        if "Gate" in row and row["Gate"] != "—" and not row["Gate"].startswith(GATE_PREFIXES):
            raise CatalogError(f"{where}: Gate `{row['Gate']}` must start with one of {', '.join(GATE_PREFIXES)}, or be —")
        if "Slice" in row:
            if slices is None:
                slices = stage_slices(filename)
            if row["Slice"] not in slices and row["Slice"] not in SLICE_HOLDS:
                raise CatalogError(f"{where}: Slice `{row['Slice']}` is neither a slice of a gate that reads this "
                                   f"catalog ({', '.join(sorted(slices))}) nor one of {', '.join(SLICE_HOLDS)}")
        row.update(_status=status, _tier=tier, _section=sect, _heading=sub, _line=n,
                   _proposed=proposed or "(proposed)" in row.get("Note", ""))
        out.append(row)
    return out


def clean(text):
    """An Interaction cell without bold or the ⚑ marker."""
    return re.sub(r"\*\*|⚑\s*", "", text).strip()
