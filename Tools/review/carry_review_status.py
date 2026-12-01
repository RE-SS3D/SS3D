#!/usr/bin/env python3
"""Carry the required "Independent review" status across pushes that only bring in develop
(independent-review decision 32).

The status is per commit, so "Merge upstream develop" to settle a ProtocolVersion bump or an INDEX.md
row would otherwise need a re-review of code nobody changed. The test: merge the reviewed head with the
develop the new head is on (`git merge-tree`, conflicts and all) and compare that tree with the new
head's. Equal, or different only in the mechanical files below, means the PR's own code is what was
reviewed, so the same verdict (green or red) goes on the new head with the same review link.

Only git plumbing runs on PR objects: nothing from the PR is checked out or executed.

    python3 -I Tools/review/carry_review_status.py decide <old> <new> <base-ref>
    python3 -I Tools/review/carry_review_status.py plan <repo> <old> <new> <base-ref>

`decide` is offline and prints carry / no-carry with the blocking paths. `plan` also reads both heads'
statuses (GH_TOKEN, read access is enough) and, when the review carries, writes state, description and
target_url to $GITHUB_OUTPUT for the workflow to post with the app token. Exit 0 unless something
is misused or broken: "nothing to carry" is a normal outcome.
"""
import json
import os
import re
import subprocess
import sys
import urllib.request

CONTEXT = "Independent review"
REVIEW_LOGIN = "ss3d-review[bot]"

# Paths a develop merge conflicts on for mechanical reasons. They may differ between the merged review
# and the new head without a re-review. Keep this short: anything here is unreviewed when it differs.
DOC_FILES = {
    "Documents/architecture/INDEX.md",           # every effort adds a row; constant conflicts
    "ROADMAP.md",                                # Tools/generate_roadmap.py
    "Documents/art-asset-index.md",              # Tools/generate_art_index.py
    "Documents/art-asset-index.json",
    "Documents/art-available-for-import.json",
}
# Version constants: both sides bump them, so merges conflict. The new head's file must match the
# reviewed one or develop's apart from the number, so other code in them can't ride along.
VERSION_FILES = {
    "Assets/Scripts/SS3D/Networking/ProtocolVersion.cs": r"const int Current\s*=\s*\d+",
    "Assets/Scripts/SS3D/Data/Persistence/PersistenceEnvelope.cs": r"const int CurrentSchemaVersion\s*=\s*\d+",
}
# README.md only inside the generated roadmap block (Tools/generate_roadmap.py); the rest is prose.
README = "README.md"
README_BLOCK = re.compile(r"<!-- roadmap:start -->.*?<!-- roadmap:end -->", re.DOTALL)


def git(*args, check=True):
    result = subprocess.run(["git", *args], capture_output=True, text=True)
    if check and result.returncode != 0:
        raise RuntimeError(f"git {' '.join(args)}: {result.stderr.strip()}")
    return result


def blob(rev, path):
    result = git("cat-file", "blob", f"{rev}:{path}", check=False)
    return result.stdout if result.returncode == 0 else None


def masked(text, pattern):
    return None if text is None else re.sub(pattern, lambda m: re.sub(r"\d+$", "N", m.group(0)), text)


def mechanical(path, merged, old, base, new):
    """Why `path` may differ between the merged review and the new head, or None if it may not."""
    if path in DOC_FILES:
        return "mechanical doc"
    if path in VERSION_FILES:
        pattern = VERSION_FILES[path]
        mine = masked(blob(new, path), pattern)
        if mine is not None and mine in (masked(blob(old, path), pattern), masked(blob(base, path), pattern)):
            return "version number"
        return None
    if path == README:
        mine, theirs = blob(new, path), blob(merged, path)
        if mine is not None and theirs is not None and README_BLOCK.sub("", mine) == README_BLOCK.sub("", theirs):
            return "generated roadmap block"
    return None


def decide(old, new, base_ref):
    """(carry, lines): carry is True when `new` is `old` merged with develop, mechanical files aside."""
    for rev in (old, new):
        if git("cat-file", "-e", f"{rev}^{{commit}}", check=False).returncode != 0:
            return False, [f"{rev} isn't available here"]
    base = git("merge-base", new, base_ref, check=False).stdout.strip()
    if not base:
        return False, [f"{new} shares no history with {base_ref}"]
    # Exit 1 means conflicts; the tree on the first line still holds the merged files with markers in
    # them, and any marker the new head resolved outside the allowlist shows up in the diff below.
    merge = git("merge-tree", "--write-tree", old, base, check=False)
    if merge.returncode not in (0, 1):
        raise RuntimeError(f"git merge-tree: {merge.stderr.strip()}")
    merged = merge.stdout.split("\n", 1)[0].strip()
    paths = git("diff", "--name-only", "--no-renames", "-z", merged, f"{new}^{{tree}}").stdout.split("\0")
    allowed, blocked = [], []
    for path in filter(None, paths):
        why = mechanical(path, merged, old, base, new)
        (allowed if why else blocked).append(f"{path} ({why})" if why else path)
    if blocked:
        return False, ["differs from the reviewed code merged with develop:"] + blocked
    return True, allowed


def statuses(repo, sha):
    api = os.environ.get("GITHUB_API_URL", "https://api.github.com")
    request = urllib.request.Request(f"{api}/repos/{repo}/commits/{sha}/statuses?per_page=100", headers={
        "Accept": "application/vnd.github+json", "Authorization": f"Bearer {os.environ['GH_TOKEN']}"})
    with urllib.request.urlopen(request, timeout=30) as response:
        return json.load(response)


def review_status(entries):
    """The newest Independent review status the app set (the API lists newest first)."""
    for entry in entries:
        if entry.get("context") == CONTEXT and (entry.get("creator") or {}).get("login") == REVIEW_LOGIN:
            return entry
    return None


def carried(status, old):
    """State, description and target_url for the new head, keeping the original verdict's meaning."""
    if status["state"] == "success":
        reason = "develop merge only"
    else:
        found = re.search(r"\d+ confirmed blocker\(s\)", status.get("description") or "")
        reason = found.group(0) if found else (status.get("description") or status["state"])
    description = " ".join(f"Carried from {old[:7]}: {reason}".split())[:140]
    return status["state"], description, status.get("target_url") or ""


def plan(repo, old, new, base_ref, fetch_statuses=statuses):
    """The status to post on `new`, or None, plus log lines saying why."""
    if review_status(fetch_statuses(repo, new)):
        return None, [f"{new[:9]} already has an {CONTEXT} status"]
    status = review_status(fetch_statuses(repo, old))
    if not status:
        return None, [f"{old[:9]} has no {CONTEXT} status to carry"]
    # A waiver is for one commit by design (decision 29): the next push needs a review or a new waiver.
    if (status.get("description") or "").startswith("Waived by"):
        return None, [f"{old[:9]}'s status is a waiver, which doesn't carry"]
    carry, lines = decide(old, new, base_ref)
    if not carry:
        return None, lines
    return carried(status, old), lines


def main(argv):
    if len(argv) == 4 and argv[0] == "decide":
        carry, lines = decide(*argv[1:])
        print("carry" if carry else "no-carry")
        for line in lines:
            print(f"  {line}")
        return 0
    if len(argv) == 5 and argv[0] == "plan":
        result, lines = plan(*argv[1:])
        for line in lines:
            print(line)
        outputs = {"carry": "false"}
        if result:
            state, description, url = result
            outputs = {"carry": "true", "state": state, "description": description, "target_url": url}
            print(f"carry {state} to {argv[3][:9]}: {description}")
        if os.environ.get("GITHUB_OUTPUT"):
            with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as handle:
                handle.writelines(f"{key}={value}\n" for key, value in outputs.items())
        return 0
    print("usage: carry_review_status.py decide <old> <new> <base-ref>\n"
          "       carry_review_status.py plan <repo> <old> <new> <base-ref>", file=sys.stderr)
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
