#!/usr/bin/env python3
"""Growth check (contributor-scale debt, "freeze the growth"): a PR may not add to debt that is being paid down.

It compares two git trees, normally a PR's merge commit (HEAD) and the develop tip it merges into (HEAD^1),
and fails when a counter below is higher after the merge. As with the class-size check (Decision 3), the
baseline is develop itself, not a stored list: a count only falls, and develop's own count never fails a PR.

Per-file counters (a file fails when its count rises; a new file starts from 0):
  qol           FishNet [Server] / [Client] attributes in SS3D code (L2; SS3D0012 bans them outside
                grandfathered files, this keeps those files from gaining more)
  statics       mutable static fields, auto-properties and field-like events in SS3D runtime code that declare no
                scope ([ProcessScoped], [SessionScoped], [RoundScoped]) (E2, SS3D0013)
  static-collections  changes to a static readonly collection declared in the same file without a scope: a mutating
                call other than Clear (a reset clears), or an indexer write (E2, SS3D0015)
  start-writes  assignments in a SubSystem's OnStart or Start (E-27, SS3D0016)
  ui-cs         inline-style colour and font-size writes in SS3D runtime code, and new Color(...) in UI code (N1, SS3D0014)
  uss-colour    hex, rgb() and rgba() colours in USS outside Tokens/ (N1)
  uss-font-size literal font sizes in USS outside Tokens/ (N1)
  uss-token     custom-property definitions (--name: ...) in USS outside Tokens/ (N1)
  item-recipes  item prefab paths an editor recipe writes (M: a new item adds no recipe and joins none)

Total counters (fail when the total rises, so moving code between files is free):
  interaction-names  GetGenericName() implementations (I7: until typed ids land, a new interaction is a
                     visible exception)
  process-scoped     [ProcessScoped] declarations in SS3D code (E-16: state that is never reset is reviewed)
  clears-resets      ResetExpect.Clears in SS3D code (E-16: a reset that expects to find state is reviewed)

A maintainer lets one PR's growth through with the growth-waived label (the workflow passes --waived);
the growth is still listed. Regexes approximate the analyzer rules; both sides of the comparison use the
same ones, so a consistent miss never fails a PR.

Usage:
  python3 -I -B Tools/ci/growth_check.py                      # HEAD^1 (develop) -> HEAD (the merge)
  python3 -I -B Tools/ci/growth_check.py --base upstream/develop --head HEAD
  python3 -I -B Tools/ci/growth_check.py --counts HEAD        # every counter's total at HEAD
"""
import argparse
import os
import re
import subprocess
import sys

SS3D_ROOT = "Assets/Scripts/SS3D/"
TESTS_ROOT = "Assets/Scripts/Tests/"

# --- C# helpers -------------------------------------------------------------------------------------------

_BLOCK_COMMENT = re.compile(r"/\*.*?\*/", re.S)
_LINE_COMMENT = re.compile(r"//[^\n]*")
_STRING = re.compile(r'@"(?:[^"]|"")*"|"(?:[^"\\\n]|\\.)*"')


def strip_comments(source):
    """Drops comments, keeping string literals intact (a // inside a string isn't a comment)."""
    out, pos = [], 0
    pattern = re.compile(r'(@"(?:[^"]|"")*"|"(?:[^"\\\n]|\\.)*"|\'(?:[^\'\\\n]|\\.)*\')|(/\*.*?\*/)|(//[^\n]*)', re.S)
    for m in pattern.finditer(source):
        out.append(source[pos:m.start()])
        if m.group(1):
            out.append(m.group(1))
        elif m.group(2):
            out.append("\n" * m.group(2).count("\n"))
        pos = m.end()
    out.append(source[pos:])
    return "".join(out)


def is_editor(path):
    return "/Editor/" in path


def is_runtime(path):
    return path.startswith(SS3D_ROOT) and not is_editor(path)


# --- counters ---------------------------------------------------------------------------------------------

QOL = re.compile(r"\[\s*(?:[\w.]+\s*(?:\([^)\]]*\))?\s*,\s*)*(?:FishNet\.Object\.)?(Server|Client)(?:Attribute)?\s*[(\],]")


def count_qol(path, code):
    if not (path.startswith(SS3D_ROOT) or path.startswith(TESTS_ROOT)):
        return 0
    return len(QOL.findall(_STRING.sub('""', code)))


_MODIFIERS = r"(?:public|private|protected|internal|new|static|volatile|unsafe|extern|readonly|const)"
_TYPE = r"(?:[\w.]+(?:<[\w<>\[\](),.? \t]*?>)?|\([\w<>\[\],.? \t]+\))(?:\[[, \t]*\])*\??"
# A static member declaration up to what follows its name: '=' or ';' or ',' (a field), '{' (a property), '=>' or '('.
_STATIC_MEMBER = re.compile(
    rf"^[ \t]*(?:\[[^\]\n]*\][ \t]*)*(?P<mods>(?:{_MODIFIERS}[ \t]+)+)"
    rf"(?P<event>event[ \t]+)?(?P<type>{_TYPE})[ \t]+(?P<name>\w+)\s*(?P<next>=>|[=;,{{(])", re.M)
# A generic method's signature swallowed as a type ("List<T> Rank<T>(IEnumerable<T>" before ", items,").
_SIGNATURE_IN_TYPE = re.compile(r">[ \t]+\w|\w[ \t]*\(")
_KEYWORDS = {"class", "struct", "interface", "enum", "record", "delegate", "void", "operator", "implicit", "explicit",
             "async", "override", "abstract", "virtual", "partial"}


_SCOPE_ATTRIBUTE = re.compile(r"\[[^\]\n]*\b(?:SS3D\.Attributes\.)?(?:Process|Session|Round)Scoped(?:Attribute)?\b")
_ATTRIBUTE_LINE = re.compile(r"^[ \t]*\[[^\n]*\][ \t]*$")


def declares_scope(code, start, end):
    """Whether the member declared at code[start:end] carries a scope attribute, on its own line or the lines above."""
    if _SCOPE_ATTRIBUTE.search(code[start:end]):
        return True
    lines = code[:start].split("\n")[:-1]
    for line in reversed(lines):
        if not _ATTRIBUTE_LINE.match(line):
            return False
        if _SCOPE_ATTRIBUTE.search(line):
            return True
    return False


def count_statics(path, code):
    if not is_runtime(path):
        return 0
    count = 0
    for m in _STATIC_MEMBER.finditer(code):
        if declares_scope(code, m.start(), m.end()):
            continue
        mods = m.group("mods").split()
        if ("static" not in mods or "readonly" in mods or "const" in mods
                or m.group("type") in _KEYWORDS or m.group("name") in _KEYWORDS
                or _SIGNATURE_IN_TYPE.search(m.group("type"))):
            continue
        following = m.group("next")
        if m.group("event"):
            count += 1 if following in ("=", ";", ",") else 0
        elif following in ("=", ";", ","):
            count += 1
        elif following == "{" and re.match(r"\s*(?:(?:public|private|protected|internal)\s+)?get;\s*(?:(?:public|private|protected|internal)\s+)*set;",
                                           code[m.end():]):
            count += 1
    return count


_COLLECTION_TYPE = r"(?:[\w.]*\.)?(?:List|Dictionary|HashSet|SortedSet|SortedDictionary|SortedList|Queue|Stack|LinkedList|ConcurrentDictionary|ConcurrentQueue|ConcurrentBag|CellMap)<"
_STATIC_COLLECTION = re.compile(
    rf"^[ \t]*(?:\[[^\]\n]*\][ \t]*)*(?=[^\n]*\bstatic\b)(?=[^\n]*\breadonly\b)(?:{_MODIFIERS}[ \t]+)+"
    rf"{_COLLECTION_TYPE}[^\n=;]*?[ \t](?P<name>\w+)\s*[=;]", re.M)
_COLLECTION_MUTATORS = ("Add|AddRange|TryAdd|Insert|InsertRange|Remove|RemoveAt|RemoveAll|RemoveRange|RemoveWhere|TryRemove|"
                        "Push|Pop|TryPop|Enqueue|Dequeue|TryDequeue|AddOrUpdate|GetOrAdd|UnionWith|ExceptWith|IntersectWith|"
                        "SymmetricExceptWith|Sort|Reverse")


def count_static_collections(path, code):
    if not is_runtime(path):
        return 0
    names = [m.group("name") for m in _STATIC_COLLECTION.finditer(code) if not declares_scope(code, m.start(), m.end())]
    count = 0
    for name in set(names):
        count += len(re.findall(rf"(?<![\w.])(?:\w+\.)?{name}\s*\.\s*(?:{_COLLECTION_MUTATORS})\s*\(", code))
        count += len(re.findall(rf"(?<![\w.])(?:\w+\.)?{name}\s*\[[^\]\n]*\]\s*(?:\?\?|[-+*/%&|^]|<<|>>)?=(?!=)", code))
    return count


_SUBSYSTEM_CLASS = re.compile(r"\bclass\s+\w+\s*:\s*(?:[\w.]+\.)?(?:Network)?SubSystem\b")
_START_METHOD = re.compile(r"\bvoid\s+(?:OnStart|Start)\s*\(\s*\)\s*\{")
_ASSIGNMENT = re.compile(r"(?:^|(?<=[;{}]))[ \t]*(?:this\.)?\w+(?:\.\w+)*\s*(?:\?\?|[-+*/%&|^])?=(?![=>])", re.M)


def count_start_writes(path, code):
    if not is_runtime(path) or not _SUBSYSTEM_CLASS.search(code):
        return 0
    count = 0
    for m in _START_METHOD.finditer(code):
        depth, i = 1, m.end()
        while i < len(code) and depth:
            depth += {"{": 1, "}": -1}.get(code[i], 0)
            i += 1
        count += len(_ASSIGNMENT.findall(code[m.end():i - 1]))
    return count


_PROCESS_SCOPED = re.compile(r"\[[^\]\n]*\b(?:SS3D\.Attributes\.)?ProcessScoped(?:Attribute)?\s*\(")
_CLEARS = re.compile(r"\bResetExpect\s*\.\s*Clears\b")


def count_process_scoped(path, code):
    return len(_PROCESS_SCOPED.findall(code)) if path.startswith(SS3D_ROOT) else 0


def count_clears_resets(path, code):
    return len(_CLEARS.findall(code)) if path.startswith(SS3D_ROOT) else 0


_STYLE_WRITE = re.compile(
    r"\.style\.(?:color|backgroundColor|borderColor|border(?:Left|Right|Top|Bottom)Color|unityBackgroundImageTintColor|"
    r"unityTextOutlineColor|fontSize)\s*=(?!=)\s*(?P<value>[^;]*)")
_NEW_COLOR = re.compile(r"\bnew\s+Color(?:32)?\s*\(|\bColor(?:32)?\??\s+\w+\s*=\s*new\s*\(")


def count_ui_cs(path, code):
    if not is_runtime(path):
        return 0
    count = sum(1 for m in _STYLE_WRITE.finditer(code) if "StyleKeyword" not in m.group("value"))
    if "/UI/" in path:
        count += len(_NEW_COLOR.findall(code))
    return count


def _uss_blocks(source):
    """The declaration blocks of a USS file, comments removed (selectors like #name aren't colours)."""
    source = _BLOCK_COMMENT.sub("", source)
    return re.findall(r"\{([^{}]*)\}", source)


def guarded_uss(path):
    return path.endswith(".uss") and "/Tokens/" not in path and not is_editor(path) and path.startswith("Assets/")


_USS_COLOUR = re.compile(r"#[0-9a-fA-F]{3,8}\b|\brgba?\s*\(")
_USS_FONT_SIZE = re.compile(r"(?<![\w-])font-size\s*:\s*-?[\d.]")
_USS_TOKEN = re.compile(r"(?<![\w-])--[\w-]+\s*:")


def count_uss(pattern):
    def count(path, source):
        if not guarded_uss(path):
            return 0
        return sum(len(pattern.findall(block)) for block in _uss_blocks(source))
    return count


_ITEM_PATH = re.compile(r'"(Assets/Content/WorldObjects/Items/[^"]+?\.prefab)"')
_SAVES_PREFAB = re.compile(r"\bSave(?:AsPrefabAsset(?:AndConnect)?|PrefabAsset)\s*\(")


def count_item_recipes(path, code):
    """An editor script that saves prefabs and names item prefabs: the number of distinct item prefabs it names."""
    if not (path.startswith("Assets/Scripts/") and is_editor(path)) or not _SAVES_PREFAB.search(code):
        return 0
    return len(set(_ITEM_PATH.findall(code)))


_GENERIC_NAME = re.compile(r"\bstring\s+GetGenericName\s*\(\s*\)\s*(?:=>|\{)")


def count_interaction_names(path, code):
    if not path.startswith(SS3D_ROOT):
        return 0
    return len(_GENERIC_NAME.findall(code))


# name -> (count function, takes comment-stripped C#, per file?)
COUNTERS = {
    "qol": (count_qol, True, True),
    "statics": (count_statics, True, True),
    "static-collections": (count_static_collections, True, True),
    "start-writes": (count_start_writes, True, True),
    "ui-cs": (count_ui_cs, True, True),
    "uss-colour": (count_uss(_USS_COLOUR), False, True),
    "uss-font-size": (count_uss(_USS_FONT_SIZE), False, True),
    "uss-token": (count_uss(_USS_TOKEN), False, True),
    "item-recipes": (count_item_recipes, True, True),
    "interaction-names": (count_interaction_names, True, False),
    "process-scoped": (count_process_scoped, True, False),
    "clears-resets": (count_clears_resets, True, False),
}

HOW_TO_FIX = {
    "qol": "guard in code with IsServerInitialized / IsClientInitialized / IsOwner (SS3D0012).",
    "statics": "keep the state on an instance a session owns, make it readonly, or declare its scope and reset it (SS3D0013).",
    "static-collections": "declare the collection's scope and reset it with [SessionReset], or keep it on an instance (SS3D0015).",
    "start-writes": "initialize what the public API reads in OnAwake, before the subsystem registers (SS3D0016).",
    "process-scoped": "a maintainer checks the reason is settings, an immutable cache, a log sink or a process service (E-16).",
    "clears-resets": "a maintainer checks the state really belongs to the scope it clears (E-16).",
    "ui-cs": "toggle a USS class that uses the --ui-* tokens instead of setting the colour or size in C# (SS3D0014).",
    "uss-colour": "use a --ui-* colour token from Tokens/ui-tokens.uss.",
    "uss-font-size": "use a --ui-type-* size token.",
    "uss-token": "define tokens in Tokens/, not per surface.",
    "item-recipes": "build the item as a prefab (variant) in the Editor; no new or extended per-item editor recipe.",
    "interaction-names": "a new interaction waits for typed interaction ids (I7), or a maintainer waives it.",
}


def measure(files):
    """files: {path: source}. Returns {counter: {key: count}}; a total counter's key is '*'."""
    result = {name: {} for name in COUNTERS}
    for path, source in files.items():
        if source.startswith("\ufeff"):
            source = source[1:]
        code = strip_comments(source) if path.endswith(".cs") else source
        for name, (count, wants_code, per_file) in COUNTERS.items():
            if wants_code != path.endswith(".cs"):
                continue
            n = count(path, code if wants_code else source)
            if n:
                key = path if per_file else "*"
                result[name][key] = result[name].get(key, 0) + n
    return result


def grown(base, head, renames=None):
    """(counter, key, before, after) for every count that rose. renames: {new path: old path}, so a moved file is
    compared with its old self; a file split in two is not a rename and counts as new."""
    renames = renames or {}
    out = []
    for name in COUNTERS:
        before, after = base.get(name, {}), head.get(name, {})
        for key, n in sorted(after.items()):
            was = before.get(key, before.get(renames.get(key), 0))
            if n > was:
                out.append((name, key, was, n))
    return out


# --- git --------------------------------------------------------------------------------------------------

# Self-contained on purpose: the workflow copies this one file from develop into $RUNNER_TEMP and runs it with -I,
# so it never runs the PR's code and couldn't import a shared helper. class_size.py has its twin; keep them in step.
def _git(repo, *args, data=None):
    return subprocess.run(["git", "-C", repo, *args], input=data, capture_output=True, check=True).stdout


def read_files(repo, ref):
    """Every .cs under Assets/Scripts and every .uss under Assets at ref, read in one git cat-file call."""
    listing = _git(repo, "ls-tree", "-r", "-z", ref, "--", "Assets").split(b"\0")
    paths, blobs = [], []
    for entry in listing:
        if not entry:
            continue
        meta, path = entry.split(b"\t", 1)
        name = path.decode("utf-8", "replace")
        wanted = (name.startswith("Assets/Scripts/") and name.endswith(".cs")) or name.endswith(".uss")
        if wanted and meta.split()[1] == b"blob":
            paths.append(name)
            blobs.append(meta.split()[2])
    if not blobs:
        return {}
    out = _git(repo, "cat-file", "--batch", data=b"\n".join(blobs) + b"\n")
    files, pos = {}, 0
    for path in paths:
        header_end = out.index(b"\n", pos)
        size = int(out[pos:header_end].split()[2])
        start = header_end + 1
        files[path] = out[start:start + size].decode("utf-8", "replace")
        pos = start + size + 1
    return files


def read_renames(repo, base, head):
    """{new path: old path} for the files git sees as moved between base and head."""
    out = _git(repo, "diff", "--name-status", "-M", "-z", base, head, "--", "Assets").split(b"\0")
    renames, i = {}, 0
    while i < len(out) and out[i]:
        status = out[i].decode()
        if status.startswith("R"):
            renames[out[i + 2].decode("utf-8", "replace")] = out[i + 1].decode("utf-8", "replace")
            i += 3
        elif status.startswith("C"):
            i += 3
        else:
            i += 2
    return renames


def describe(name, key, before, after):
    where = "in total" if key == "*" else key
    return f"{name}: {before} -> {after} {where}; {HOW_TO_FIX[name]}"


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--repo", default=".")
    parser.add_argument("--base", default="HEAD^1", help="the tree to compare against (default HEAD^1: develop, in a PR's merge commit)")
    parser.add_argument("--head", default="HEAD", help="the tree to check (default HEAD: the PR's merge commit)")
    parser.add_argument("--waived", action="store_true", help="list growth but pass (a maintainer's growth-waived label)")
    parser.add_argument("--counts", metavar="REF", help="print each counter's total and file count at REF and exit")
    args = parser.parse_args(argv)

    if args.counts:
        for name, per_key in measure(read_files(args.repo, args.counts)).items():
            print(f"{name:18} {sum(per_key.values()):6} in {len([k for k in per_key if k != '*']) or '-'} files")
        return 0

    base = measure(read_files(args.repo, args.base))
    head_files = read_files(args.repo, args.head)
    if len(head_files) < 100:
        print(f"::error::The scan found {len(head_files)} files at {args.head}; check Assets/Scripts.")
        return 1

    rises = grown(base, measure(head_files), read_renames(args.repo, args.base, args.head))
    summary = os.environ.get("GITHUB_STEP_SUMMARY")
    if not rises:
        print("Growth OK: no guarded count rose.")
        if summary:
            with open(summary, "a", encoding="utf-8") as f:
                f.write("Growth OK: no guarded count rose.\n")
        return 0

    report = [describe(*r) for r in rises]
    level = "warning" if args.waived else "error"
    for line in report:
        print(f"::{level}::{line}")
    heading = ("Growth **waived** by a maintainer (`growth-waived`):" if args.waived else
               "Growth: this PR adds to debt that may only shrink. Fix it as each line says, or ask a maintainer for the "
               "`growth-waived` label (give the reason under the PR's **Code decisions**).")
    if summary:
        with open(summary, "a", encoding="utf-8") as f:
            f.write(heading + "\n\n" + "".join(f"- {line}\n" for line in report))
    return 0 if args.waived else 1


if __name__ == "__main__":
    sys.exit(main())
