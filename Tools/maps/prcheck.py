#!/usr/bin/env python3
"""The map PR check: a semantic diff of every official map a PR changes, and a stale-copy revert check.

    prcheck.py --base REV --head REV [--out FILE]

BASE is the branch the PR merges into (in a pull_request checkout, HEAD^1 of the merge commit) and HEAD the PR's
head (HEAD^2). For each map under Builds/Game/Data/StationTemplates/ that differs between their merge-base M and
HEAD, the report gives:

- the PR's changes to it, from M (mapdiff's changelog);
- **stale copy**: the revision of the map the PR's file is closest to (mapbase inference over M's history). When that
  is older than M's, every change made between it and M that the PR's file undoes is listed, and the check fails:
  someone replaced the map with a copy saved before those changes landed. Merge the copy instead:
  `python3 Tools/maps/mapmerge.py <its base> <M's map> <the copy> -o <map>`;
- whether the PR still merges with BASE's current map, when BASE changed the map since M (GitHub's own conflict
  check can't run the ss3d-map driver).

Writes Markdown (for the sticky PR comment) to FILE or stdout. Exit 1 when a map reverts upstream work, 2 when one
can't be read. Stdlib only; needs the git history of the map folder. Design: 2026-12_map-lifecycle.md, Automated
enforcement.
"""

import argparse
import pathlib
import subprocess
import sys

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import mapbase  # noqa: E402
import mapdiff  # noqa: E402
import mapmerge  # noqa: E402
import mapmodel  # noqa: E402
from mapmodel import describe  # noqa: E402

MARKER = "<!-- ss3d-map-diff -->"
FOLDER = "Builds/Game/Data/StationTemplates"
LISTED = 15  # changes listed per kind
INFERENCE_REVISIONS = 20


def git(*args):
    return mapbase.git(*args).decode("utf8")


def read(rev, path):
    try:
        return mapbase.git("show", f"{rev}:{path}")
    except subprocess.CalledProcessError:
        return None


def blob(rev, path):
    try:
        return git("rev-parse", "--verify", "-q", f"{rev}:{path}").strip()
    except subprocess.CalledProcessError:
        return None


def changed_maps(merge_base, head):
    names = git("diff", "--name-only", "--no-renames", merge_base, head, "--", f"{FOLDER}/*.json").split()
    return [name for name in names if pathlib.PurePosixPath(name).parent.as_posix() == FOLDER
            and pathlib.PurePosixPath(name).name != "maps.json"]


def reverted(merge_base_map, base_map, head_map):
    """Keys the change base_map -> merge_base_map touched that head_map has back at base_map's state."""
    m = merge_base_map.elements
    b = mapdiff.align(m, base_map.elements, base_map.schema, merge_base_map.schema)
    h = mapdiff.align(m, head_map.elements, head_map.schema, merge_base_map.schema)
    found = []
    for key in sorted(set(m) | set(b), key=repr):
        if mapmerge._same(key, m.get(key), b.get(key)):
            continue
        if mapmerge._same(key, h.get(key), b.get(key)):
            found.append((key, m.get(key), h.get(key)))
    return found


def details(summary_line, lines):
    return ["<details><summary>" + summary_line + "</summary>", "", "```", *lines, "```", "", "</details>"]


def check_map(path, merge_base, base, head):
    """(markdown lines, reverts upstream work)."""
    head_text = read(head, path)
    old_text = read(merge_base, path)
    out = [f"#### `{pathlib.PurePosixPath(path).name}`"]
    if head_text is None:
        return out + ["Removed by this PR."], False
    try:
        head_map = mapmodel.decode_text(head_text.decode("utf8"))
        old_map = mapmodel.decode_text(old_text.decode("utf8")) if old_text is not None else None
    except (mapmodel.MapError, UnicodeDecodeError) as error:
        return out + [f"⚠️ Can't read it as a station map: {error}"], None
    if old_map is None:
        found = mapdiff.changes({}, head_map.elements)
        return out + ["New map: " + mapdiff.summary(found) + "."], False

    found = mapdiff.diff(old_map, head_map)
    out.append(f"**Changes:** {mapdiff.summary(found)}.")
    if found:
        out += details("Changelog", mapdiff.report(found, head_map.elements, LISTED)[2:])

    stale = False
    answer = mapbase.infer(head_map, path, merge_base, INFERENCE_REVISIONS)
    if answer and answer[1] != blob(merge_base, path):
        commit, base_blob, how, _ = answer
        base_map = mapmodel.decode_text(mapbase.blobs([base_blob])[base_blob].decode("utf8"))
        undone = reverted(old_map, base_map, head_map)
        if undone:
            stale = True
            subject = git("log", "-1", "--format=%h %s", commit).strip()
            out.append(f"❌ **Stale copy:** this file is closest to the map as of {subject} ({how}), and it undoes "
                       f"{len(undone)} changes made to the map since then. Merge your copy instead of replacing the file:")
            out.append("")
            out.append(f"    python3 Tools/maps/mapmerge.py {commit[:12]}:{path} {merge_base[:12]}:{path} {path} -o {path}")
            out.append("")
            out += details(f"Undone changes ({len(undone)})", [
                f"{describe(key)}: {mapdiff.label(key, now) if now is not None else 'nothing'}"
                f" -> {mapdiff.label(key, back) if back is not None else 'nothing'}"
                + mapdiff.where(old_map.elements, key, now if now is not None else back)
                for key, now, back in undone[:200]])

    if blob(base, path) not in (blob(merge_base, path), None):
        try:
            base_map = mapmodel.decode_text(read(base, path).decode("utf8"))
            result = mapmerge.merge(old_map, base_map, head_map)
        except (mapmodel.MapError, UnicodeDecodeError) as error:
            out.append(f"⚠️ Can't merge with the target branch's map: {error}")
        else:
            if result.clean:
                out.append("**The target branch changed this map too;** the ss3d-map merge driver combines them "
                           "with no conflicts. GitHub can't run it, so if the PR shows a conflict, merge the target "
                           "branch locally after `Tools/merge/setup.sh`.")
            else:
                out.append(f"⚠️ **The target branch changed this map too, and {len(result.conflicts)} spots conflict** "
                           f"({len(result.overlaps)} overlaps). Merge the target branch locally after "
                           "`Tools/merge/setup.sh`; the driver lists them in `<map>.conflicts.txt`.")
                out += details("Conflicts", mapmerge.report(result, old_map, base_map, head_map,
                                                            names=("target", "this PR"))[1:])
    return out, stale


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--base", required=True)
    parser.add_argument("--head", required=True)
    parser.add_argument("--out")
    args = parser.parse_args(argv)
    merge_base = git("merge-base", args.base, args.head).strip()
    paths = changed_maps(merge_base, args.head)
    lines = [MARKER, "### Map changes"]
    failed, unreadable = False, False
    if not paths:
        lines.append("This PR no longer changes an official map.")
    for path in paths:
        out, stale = check_map(path, merge_base, args.base, args.head)
        lines += [""] + out
        failed |= bool(stale)
        unreadable |= stale is None
    lines += ["", f"_Semantic diff by `Tools/maps/prcheck.py` against the merge-base {merge_base[:9]}; each push "
                  "updates this comment._"]
    text = "\n".join(lines) + "\n"
    if args.out:
        pathlib.Path(args.out).write_text(text, encoding="utf8")
    else:
        sys.stdout.write(text)
    return 1 if failed else 2 if unreadable else 0


if __name__ == "__main__":
    sys.exit(main())
