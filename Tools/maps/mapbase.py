#!/usr/bin/env python3
"""Which revision of an official map a copy was based on.

    mapbase.py COPY [--path OFFICIAL] [--rev REV] [--max N] [--json]

COPY is a map file (or REV:PATH). OFFICIAL is the official map's path in the repo, by default the file of the same
name in Builds/Game/Data/StationTemplates/. The answer is, in order:

1. the revision whose sha256 is the copy's lineage `baseSha256` (a copy saved by a Phase 2 build records it), else
2. inference: of the last N revisions of OFFICIAL in REV's history (default HEAD, renames followed), the one with
   the smallest semantic diff to the copy; a tie goes to the newest.

Prints "<commit> <blob> <how>" or JSON with every candidate's distance. Exit 1 when git has no revision of it.

Stdlib only. Design: Documents/architecture/2026-12_map-lifecycle.md (Lineage chunk, Inference).
"""

import argparse
import hashlib
import json
import pathlib
import subprocess
import sys

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import mapdiff  # noqa: E402
import mapmodel  # noqa: E402

REPO = pathlib.Path(__file__).resolve().parents[2]
OFFICIAL = "Builds/Game/Data/StationTemplates"
LINEAGE = "lineage"


def git(*args, stdin=None, cwd=None):
    return subprocess.run(["git", *args], input=stdin, capture_output=True, check=True, cwd=cwd or REPO).stdout


def revisions(path, rev="HEAD", limit=50, cwd=None):
    """[(commit, blob)] of path in rev's history, newest first, one per distinct blob, following renames. Merge
    results count (-m): a release is built from a merge commit, so its map is often one."""
    log = git("log", "-m", "--follow", "--format=commit %H", "--raw", "--no-abbrev", f"-n{limit * 4}", rev, "--", path,
              cwd=cwd).decode("utf8")
    found, seen, commit = [], set(), None
    for line in log.splitlines():
        if line.startswith("commit "):
            commit = line.split()[1]
        elif line.startswith(":") and commit:
            blob = line.split("\t", 1)[0].split()[3]
            if set(blob) != {"0"} and blob not in seen:
                seen.add(blob)
                found.append((commit, blob))
    return found[:limit]


def blobs(ids, cwd=None):
    """{blob id: bytes}, read with one git cat-file."""
    if not ids:
        return {}
    out = git("cat-file", "--batch", stdin="".join(blob + "\n" for blob in ids).encode("utf8"), cwd=cwd)
    contents, offset = {}, 0
    for blob in ids:
        header_end = out.index(b"\n", offset)
        size = int(out[offset:header_end].split()[2])
        contents[blob] = out[header_end + 1:header_end + 1 + size]
        offset = header_end + 1 + size + 1
    return contents


def lineage(station):
    record = station.elements.get(("chunk-raw", LINEAGE))
    return record if isinstance(record, dict) else None


def distance(base, copy):
    return len(mapdiff.diff(base, copy))


def infer(copy, path, rev="HEAD", limit=50, cwd=None):
    """(commit, blob, how, candidates) of the revision copy was most likely based on, or None. candidates is
    [(commit, blob, distance)] newest first; how is "lineage" or "inferred"."""
    found = revisions(path, rev, limit, cwd)
    if not found:
        return None
    contents = blobs([blob for _, blob in found], cwd)
    recorded = (lineage(copy) or {}).get("baseSha256")
    if recorded:
        for commit, blob in found:
            if hashlib.sha256(contents[blob]).hexdigest() == recorded:
                return commit, blob, "lineage", []
    candidates = []
    for commit, blob in found:
        try:
            candidate = mapmodel.decode_text(contents[blob].decode("utf8"))
        except (mapmodel.MapError, UnicodeDecodeError):
            continue  # a legacy Tilemaps revision
        candidates.append((commit, blob, distance(candidate, copy)))
    if not candidates:
        return None
    best = min(candidates, key=lambda entry: entry[2])  # min keeps the first, the newest, on a tie
    return best[0], best[1], "inferred", candidates


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("copy")
    parser.add_argument("--path", help="the official map's path in the repo")
    parser.add_argument("--rev", default="HEAD")
    parser.add_argument("--max", type=int, default=50, help="revisions to compare")
    parser.add_argument("--json", action="store_true")
    args = parser.parse_args(argv)
    try:
        copy = mapdiff.load(args.copy)
    except (mapmodel.MapError, OSError, subprocess.CalledProcessError) as error:
        print(f"can't read {args.copy}: {error}", file=sys.stderr)
        return 2
    path = args.path or f"{OFFICIAL}/{pathlib.PurePath(args.copy.rsplit(':', 1)[-1]).name}"
    answer = infer(copy, path, args.rev, args.max)
    if answer is None:
        print(f"git has no revision of {path} in {args.rev}", file=sys.stderr)
        return 1
    commit, blob, how, candidates = answer
    if args.json:
        print(json.dumps({"commit": commit, "blob": blob, "how": how,
                          "candidates": [{"commit": c, "blob": b, "distance": d} for c, b, d in candidates]}, indent=1))
    else:
        print(f"{commit} {blob} {how}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
