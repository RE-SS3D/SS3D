"""Git merge driver for Unity YAML registries that are lists of asset entries.

Asset databases, Addressables groups and FishNet's prefab list grow one entry per asset. Two branches that
each add assets touch neighbouring lines, so plain git reports a conflict although the right answer is just
"keep both sets of entries". This driver merges each list as a set keyed by the entry's GUID: additions and
removals from both sides are kept, an entry changed on one side takes that change, and a list that is sorted
on both sides stays sorted. Anything it can't merge that way (the same entry changed differently on both
sides, or edits outside the lists) falls back to git's normal line merge, conflict markers included.

Wired up in .gitattributes as `merge=ss3d-registry`; enable it once per clone with Tools/merge/setup.sh.
Git calls it as: registry_merge.py %O %A %B %P  (base, ours, theirs, path). The result goes to %A.
For a merge or rebase that already stopped on such a file: registry_merge.py --resolve <path>... re-merges it
from git's index stages, writes it and stages it, and leaves it conflicted if it can't.
"""

import re
import subprocess
import sys

LIST_HEADER = re.compile(r"^(\s*)(_list|AssetKeys|m_SerializeEntries|_prefabs):\r?$")
ENTRY_KEY = re.compile(r"^(?:_key|m_GUID): (\S+?)\r?$")
BLOCK_MARKER = "\0block"


class Unmergeable(Exception):
    pass


def parse(text):
    """Split a file into its skeleton (lists replaced by markers) and the lists' entries.

    Each list is [(key, [lines])]; an entry starts with "<indent>- " and runs through its deeper-indented lines.
    """
    lines = text.split("\n")
    skeleton, blocks = [], []
    i = 0
    while i < len(lines):
        line = lines[i]
        skeleton.append(line)
        i += 1
        header = LIST_HEADER.match(line)
        if not header:
            continue
        start, child = header.group(1) + "- ", header.group(1) + "  "
        entries = []
        while i < len(lines) and lines[i].startswith(start):
            entry = [lines[i]]
            i += 1
            while i < len(lines) and lines[i].startswith(child):
                entry.append(lines[i])
                i += 1
            first = entry[0][len(start):].rstrip("\r")
            match = ENTRY_KEY.match(first)
            entries.append((match.group(1) if match else first, entry))
        skeleton.append(BLOCK_MARKER)
        blocks.append(entries)
    return skeleton, blocks


def pick(base, ours, theirs):
    """Three-way pick for a value both sides may have changed."""
    if ours == base or ours == theirs:
        return theirs
    if theirs == base:
        return ours
    raise Unmergeable()


def is_sorted(keys):
    return all(a <= b for a, b in zip(keys, keys[1:]))


def merge_block(base, ours, theirs):
    base_map, ours_map, theirs_map = dict(base), dict(ours), dict(theirs)
    if len(base_map) != len(base) or len(ours_map) != len(ours) or len(theirs_map) != len(theirs):
        raise Unmergeable()  # duplicate keys: not a registry this driver understands

    result = {}
    order = []
    for key, lines in ours:
        if key in base_map:
            if key not in theirs_map:
                if lines != base_map[key]:
                    raise Unmergeable()  # we changed an entry they removed
                continue
            lines = pick(base_map[key], lines, theirs_map[key])
        elif key in theirs_map and theirs_map[key] != lines:
            raise Unmergeable()  # both added the same key with different content
        result[key] = lines
        order.append(key)

    added = [key for key, _ in theirs if key not in base_map and key not in result]
    for key in added:
        result[key] = theirs_map[key]
    for key in base_map:
        if key not in ours_map and key in theirs_map and theirs_map[key] != base_map[key]:
            raise Unmergeable()  # they changed an entry we removed

    ours_keys, theirs_keys = [k for k, _ in ours], [k for k, _ in theirs]
    if is_sorted(ours_keys) and is_sorted(theirs_keys):
        order = sorted(result)
    else:
        # Insert each of their additions after the nearest entry that precedes it on their side.
        for key in added:
            position = 0
            for previous in reversed(theirs_keys[: theirs_keys.index(key)]):
                if previous in order:
                    position = order.index(previous) + 1
                    break
            order.insert(position, key)
    return [line for key in order for line in result[key]]


def merge_text(base, ours, theirs):
    (base_skel, base_blocks), (ours_skel, ours_blocks), (theirs_skel, theirs_blocks) = (
        parse(base),
        parse(ours),
        parse(theirs),
    )
    skeleton = pick(base_skel, ours_skel, theirs_skel)
    if not len(base_blocks) == len(ours_blocks) == len(theirs_blocks):
        raise Unmergeable()
    merged = iter([merge_block(*blocks) for blocks in zip(base_blocks, ours_blocks, theirs_blocks)])
    out = []
    for line in skeleton:
        if line == BLOCK_MARKER:
            out.extend(next(merged))
        else:
            out.append(line)
    return "\n".join(out)


def read(path):
    with open(path, encoding="utf-8", newline="") as handle:
        return handle.read()


def resolve(paths):
    """Re-merge files a merge or rebase left conflicted, from their index stages (1 base, 2 ours, 3 theirs)."""
    failed = 0
    for path in paths:
        stages = [subprocess.run(["git", "show", f":{n}:{path}"], capture_output=True).stdout for n in (1, 2, 3)]
        try:
            merged = merge_text(*(stage.decode("utf-8") for stage in stages))
        except (Unmergeable, UnicodeDecodeError):
            print(f"{path}: needs a hand merge", file=sys.stderr)
            failed += 1
            continue
        with open(path, "w", encoding="utf-8", newline="") as handle:
            handle.write(merged)
        subprocess.run(["git", "add", "--", path], check=True)
        print(f"{path}: merged")
    return 1 if failed else 0


def main(argv):
    if len(argv) > 1 and argv[1] == "--resolve":
        return resolve(argv[2:])
    base_path, ours_path, theirs_path = argv[1:4]
    label = argv[4] if len(argv) > 4 else ours_path
    try:
        merged = merge_text(read(base_path), read(ours_path), read(theirs_path))
    except (Unmergeable, UnicodeDecodeError):
        return subprocess.call(
            ["git", "merge-file", "-L", f"ours:{label}", "-L", "base", "-L", "theirs", ours_path, base_path, theirs_path]
        )
    with open(ours_path, "w", encoding="utf-8", newline="") as handle:
        handle.write(merged)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
