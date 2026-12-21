#!/usr/bin/env python3
"""Open PRs re-run EditMode when develop tightens a compiler guardrail, so a green result from before can't merge.

    python3 -I -B Tools/ci/guardrails.py revalidate <owner/repo> --tip <develop sha> [--before <sha>]
    python3 -I -B Tools/ci/guardrails.py fresh <owner/repo> <tested base> [--tip <sha>]
    python3 -I -B Tools/ci/guardrails.py match <path>...

A check result is per commit, so a PR that passed EditMode yesterday stays green after develop bans what it does
(#1928 shipped new analyzer rules, #1929 and #1904 merged green on the old DLL, #1930 and #1932 fixed develop's
compile). A **guardrail** is a change that can stop an untouched PR compiling (GUARDRAILS below): the analyzer DLL
Unity loads, rulesets and compiler settings, and an assembly definition that loses a line (a dropped reference, a
narrower platform list or define constraint). A new asmdef, or one that only gains a reference, breaks no one; nor
does analyzer source until its DLL is rebuilt. A result is **fresh** when develop has changed no guardrail since the
develop commit it tested.

- `revalidate` runs from guardrail-revalidate.yml on every push to develop, from a checkout of develop (never a PR).
  Each open PR into develop whose EditMode passed on a develop that is no longer fresh is dispatched again with
  `-f pr=` when its author is trusted (trusted_author.py, from their own fork, or a branch here) and its status goes
  back to pending; anyone else's goes pending, waiting for a maintainer. A draft only goes pending: it re-runs when
  marked ready. A newer dispatch cancels the PR's older run (Run Tests' concurrency group). One PR's failed API call
  is logged and the rest still run.
- `fresh` runs in Run Tests before it reports a pass, so a run whose base went stale while it ran posts an error
  instead. A `-f pr=` run merges the PR into develop's tip itself (.github/actions/merge-pr), so it starts fresh. It exits 0 for fresh, 1 for stale, 2 when the API
  call failed.

EditMode's success description names the develop commit it tested ("EditMode passed on develop <sha>"). A pass
without one predates this script, and counts as stale only when this push changed a guardrail.
"""
import argparse
import importlib.util
import json
import os
import re
import subprocess
import sys
from pathlib import Path

# (path pattern, what counts): "any" change, or "removal": a deleted or renamed file, or a modified one whose diff
# removes a line.
GUARDRAILS = (
    # The analyzer DLL Unity loads (Tools/Analyzers is its source: it changes nothing until the DLL is rebuilt).
    (r"^Packages/com\.ss3d\.analyzers/.*\.dll$", "any"),
    # Analyzer configuration and compiler settings.
    (r"\.ruleset$", "any"),
    (r"(^|/)csc\.rsp$", "any"),
    (r"(^|/)\.editorconfig$", "any"),
    (r"\.globalconfig$", "any"),
    (r"(^|/)Directory\.Build\.(props|targets)$", "any"),
    # Assembly definitions: a dropped reference or a narrower constraint breaks the PRs that relied on it.
    (r"\.asmdef$", "removal"),
    (r"\.asmref$", "removal"),
)
_COMPILED = [(re.compile(pattern), kind) for pattern, kind in GUARDRAILS]
# The compare API lists at most this many files; a longer list may hide a guardrail.
COMPARE_FILE_LIMIT = 300
STATUS = "EditMode"
PASSED_ON = re.compile(r"^EditMode passed on develop ([0-9a-f]{40})\b")
EDITMODE_URL = "{server}/{repo}/actions/workflows/editmodetestrunner.yml"

_spec = importlib.util.spec_from_file_location("trusted_author", Path(__file__).resolve().parent / "trusted_author.py")
trusted_author = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(trusted_author)


def removes_a_line(patch):
    """Whether a unified diff removes a line, other than one it only adds a trailing comma to (appending to a JSON list
    rewrites its last entry). No patch (GitHub leaves it out of a large diff) counts as yes."""
    if patch is None:
        return True
    lines = patch.splitlines()
    removed = {line[1:].strip().rstrip(",") for line in lines if line.startswith("-") and not line.startswith("---")}
    added = {line[1:].strip().rstrip(",") for line in lines if line.startswith("+") and not line.startswith("+++")}
    return bool(removed - added)


def is_guardrail(path, status="modified", patch=None):
    """Whether this change can stop a PR compiling. status is the compare API's (added, removed, modified, renamed)."""
    for pattern, kind in _COMPILED:
        if not pattern.search(path):
            continue
        if kind == "any" or status in ("removed", "renamed"):
            return True
        if status != "added" and removes_a_line(patch):
            return True
    return False


class GitHub:
    """The REST calls this script makes, through `gh api` (GH_TOKEN). Tests swap in a fake."""

    def __init__(self, repo):
        self.repo = repo

    def _api(self, path, *args):
        result = subprocess.run(["gh", "api", *args, path], capture_output=True, text=True, check=True)
        return json.loads(result.stdout) if result.stdout.strip() else None

    def compare(self, base, tip):
        """(guardrail paths changed between base and tip, whether the file list was whole)."""
        data = self._api(f"repos/{self.repo}/compare/{base}...{tip}")
        files = data.get("files", [])
        changed = [entry["filename"] for entry in files
                   if is_guardrail(entry["filename"], entry["status"], entry.get("patch"))]
        complete = data.get("status") in ("ahead", "identical") and len(files) < COMPARE_FILE_LIMIT
        return changed, complete

    def open_prs(self):
        pages = self._api(f"repos/{self.repo}/pulls?state=open&base=develop&per_page=100", "--paginate", "--slurp")
        return [pr for page in pages for pr in page]

    def latest_status(self, sha, context):
        statuses = self._api(f"repos/{self.repo}/commits/{sha}/statuses?per_page=100")
        return next((status for status in statuses if status["context"] == context), None)

    def post_status(self, sha, context, state, description, url):
        self._api(f"repos/{self.repo}/statuses/{sha}", "-X", "POST", "-f", f"state={state}", "-f", f"context={context}",
                  "-f", f"description={description[:140]}", "-f", f"target_url={url}")

    def dispatch(self, number):
        subprocess.run(["gh", "workflow", "run", "editmodetestrunner.yml", "--repo", self.repo, "--ref", "develop",
                        "-f", f"pr={number}"], capture_output=True, text=True, check=True)

    def trusted(self, pr):
        """A branch here, or the author's own fork and trusted_author.py's rule (trusted-pr-editmode.yml's too)."""
        head_repo = pr["head"]["repo"]
        if head_repo and head_repo["full_name"] == self.repo:
            return True
        author = pr["user"]["login"]
        if not head_repo or head_repo["owner"]["login"] != author:
            return False
        return trusted_author.trusted_as(self.repo, author) is not None


def stale_guardrails(github, base, tip, cache=None):
    """The guardrail paths develop changed between base and tip; ["(too many changes to list)"] when unknown."""
    if cache is not None and base in cache:
        return cache[base]
    changed, complete = github.compare(base, tip)
    if not complete and not changed:
        changed = ["(too many changes to list)"]
    if cache is not None:
        cache[base] = changed
    return changed


def editmode_action(pr, status, push_changed_guardrails, stale_fn):
    """What one PR's EditMode needs: None, "dispatch" or "pending" (a draft).

    Only a pass is checked. A failure, an error or a pending run already blocks the merge, and every new run reports
    on the develop it tested.
    """
    if status is None or status["state"] != "success":
        return None
    description = status.get("description") or ""
    match = PASSED_ON.match(description)
    if match:
        if not stale_fn(match.group(1)):
            return None
    elif description.startswith("Docs only") or not push_changed_guardrails:
        return None
    return "pending" if pr["draft"] else "dispatch"


def revalidate_one(github, pr, short, push_changed_guardrails, stale_fn, editmode_url, log):
    number, head = pr["number"], pr["head"]["sha"]
    action = editmode_action(pr, github.latest_status(head, STATUS), push_changed_guardrails, stale_fn)
    if action is None:
        return
    rerun = f"gh workflow run editmodetestrunner.yml --ref develop -f pr={number}"
    if action == "pending":
        description = f"Stale: develop's guardrails changed ({short}); re-runs when marked ready"
    elif github.trusted(pr):
        # Dispatch first: if it fails, the pass stays and the next push tries again.
        github.dispatch(number)
        description = f"Stale: develop's guardrails changed ({short}); re-running"
    else:
        action = "wait"
        description = f"Stale: guardrails changed ({short}); a maintainer runs: {rerun}"
    github.post_status(head, STATUS, "pending", description, editmode_url)
    log(f"#{number} EditMode: {action}")


def revalidate(github, tip, before, editmode_url, log=print):
    """Returns the number of PRs whose check failed."""
    push = []
    if before:
        push, complete = github.compare(before, tip)
        if not complete and not push:
            push = ["(too many changes to list)"]
        if push:
            log(f"This push changed guardrails: {', '.join(push[:5])}{' ...' if len(push) > 5 else ''}")
    cache = {}
    short = tip[:9]
    failed = 0
    for pr in github.open_prs():
        try:
            revalidate_one(github, pr, short, bool(push), lambda base: stale_guardrails(github, base, tip, cache),
                           editmode_url, log)
        except subprocess.CalledProcessError as error:
            failed += 1
            log(f"::warning::#{pr['number']}: {' '.join(error.cmd[:4])} failed: {(error.stderr or '').strip()}")
    return failed


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    commands = parser.add_subparsers(dest="command", required=True)
    run = commands.add_parser("revalidate")
    run.add_argument("repo")
    run.add_argument("--tip", required=True, help="the develop commit just pushed")
    run.add_argument("--before", default="", help="develop before the push; empty checks passes that name their develop")
    fresh = commands.add_parser("fresh")
    fresh.add_argument("repo")
    fresh.add_argument("base", help="the develop commit a run tested")
    fresh.add_argument("--tip", default="develop")
    match = commands.add_parser("match")
    match.add_argument("paths", nargs="+")
    args = parser.parse_args(argv)

    if args.command == "match":
        for path in args.paths:
            print(f"{path}: {'guardrail' if is_guardrail(path) else '-'}")
        return 0
    github = GitHub(args.repo)
    if args.command == "fresh":
        try:
            changed = stale_guardrails(github, args.base, args.tip)
        except subprocess.CalledProcessError as error:
            print(f"::warning::Couldn't compare {args.base} with {args.tip}: {error.stderr.strip()}")
            return 2
        for path in changed:
            print(f"develop changed {path} after {args.base}")
        return 1 if changed else 0
    server = os.environ.get("GITHUB_SERVER_URL", "https://github.com")
    failed = revalidate(github, args.tip, args.before, EDITMODE_URL.format(server=server, repo=args.repo))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
