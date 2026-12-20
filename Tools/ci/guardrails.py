#!/usr/bin/env python3
"""Open PRs re-run their checks when develop tightens a guardrail, so a green result from before can't merge.

    python3 -I -B Tools/ci/guardrails.py revalidate <owner/repo> --tip <develop sha> [--before <sha>] [--root <checkout>]
    python3 -I -B Tools/ci/guardrails.py fresh <owner/repo> <tested base> [--tip <sha>]
    python3 -I -B Tools/ci/guardrails.py match <path>...

A check result is per commit, so a PR that passed EditMode yesterday stays green after develop bans what it does
(#1928 merged a new analyzer rule, #1929 and #1904 merged green on the old one, #1930 and #1932 fixed develop's
compile). A **guardrail** is a file whose change can turn an untouched PR red: the analyzer and its DLL, rulesets and
compiler settings, the class-size and growth scripts, the audit tests, the code generators and assembly definitions
(GUARDRAILS below). A result is **fresh** when develop has changed no guardrail since the develop commit it tested.

- `revalidate` runs from guardrail-revalidate.yml on every push to develop, from a checkout of develop (never a PR).
  Each open PR into develop whose EditMode passed on a stale develop gets EditMode set back to pending, and a fresh
  `-f pr=` dispatch of editmodetestrunner.yml when its author is trusted (the trust rule in trusted-pr-editmode.yml;
  keep the two in step), or waits for a maintainer when not. A draft only goes pending: it re-runs when marked ready.
  A newer dispatch cancels the PR's older run (Run Tests' concurrency group). When this push changed
  class_size.py or growth_check.py, each ready PR's Class size and Growth are re-measured on its fresh test merge and
  posted as commit statuses beside the check runs; a status and a check run of one name must both pass.
- `fresh` runs in Run Tests before it reports a pass: a run whose base went stale while it ran posts an error instead.
  It exits 0 for fresh, 1 for stale and 2 when the API call failed.

EditMode's success description names the develop commit it tested ("EditMode passed on develop <sha>"). A pass
without one predates this script, and counts as stale when this push changed a guardrail.
"""
import argparse
import json
import os
import re
import subprocess
import sys
import time

GUARDRAILS = (
    # The analyzer gate: source, rule tests and the DLL Unity loads.
    (r"^Tools/Analyzers/", "editmode"),
    (r"^Packages/com\.ss3d\.analyzers/", "editmode"),
    # Analyzer configuration and compiler settings.
    (r"\.ruleset$", "editmode"),
    (r"^Assets/Scripts/EditorTools/RuleSetManager\.cs$", "editmode"),
    (r"(^|/)csc\.rsp$", "editmode"),
    (r"(^|/)\.editorconfig$", "editmode"),
    (r"\.globalconfig$", "editmode"),
    (r"(^|/)Directory\.Build\.(props|targets)$", "editmode"),
    # Architectural audits that read the whole project.
    (r"^Assets/Scripts/Tests/AssetAudit/", "editmode"),
    (r"^Assets/Scripts/Tests/EditMode/InteractionIdUniquenessTests\.cs$", "editmode"),
    # Shared content generation.
    (r"^Assets/Scripts/SS3D/CodeGeneration/", "editmode"),
    (r"^Assets/Scripts/SS3D/Data/AssetDatabases/AssetDatabasesCodeGenerator\.cs$", "editmode"),
    # Assembly definitions: a dropped reference or a moved folder breaks every PR that uses it. A new one breaks none.
    (r"\.asmdef$", "editmode-changed"),
    (r"\.asmref$", "editmode-changed"),
    # Growth and class-size rules: re-measured here, not by a Unity run.
    (r"^Tools/ci/class_size\.py$", "class-size"),
    (r"^Tools/ci/growth_check\.py$", "growth"),
)
_COMPILED = [(re.compile(pattern), check) for pattern, check in GUARDRAILS]
# "-changed": the rule ignores a file the change adds.
CHANGED_ONLY = "-changed"
# The compare API lists at most this many files; a longer list may hide a guardrail.
COMPARE_FILE_LIMIT = 300
STATUS = "EditMode"
PASSED_ON = re.compile(r"^EditMode passed on develop ([0-9a-f]{40})\b")
EDITMODE_URL = "{server}/{repo}/actions/workflows/editmodetestrunner.yml"
SIZE_CHECKS = {"class-size": ("Class size", "class_size.py", "class-size-waived"),
               "growth": ("Growth", "growth_check.py", "growth-waived")}


def checks(path, status="modified"):
    """The checks a change to this path invalidates: a set of "editmode", "class-size", "growth".

    status is the compare API's: added, removed, modified, renamed, copied or changed.
    """
    found = set()
    for pattern, check in _COMPILED:
        if pattern.search(path):
            if check.endswith(CHANGED_ONLY):
                if status == "added":
                    continue
                check = check[:-len(CHANGED_ONLY)]
            found.add(check)
    return found


def guardrails_in(entries):
    """{check: [paths]} for the guardrails among these changed (path, status) entries."""
    found = {}
    for path, status in entries:
        for check in checks(path, status):
            found.setdefault(check, []).append(path)
    return found


class GitHub:
    """The few REST calls this script makes, through `gh api` (GH_TOKEN). Tests swap in a fake."""

    def __init__(self, repo):
        self.repo = repo

    def _api(self, path, *args):
        result = subprocess.run(["gh", "api", *args, path], capture_output=True, text=True, check=True)
        return json.loads(result.stdout) if result.stdout.strip() else None

    def compare(self, base, tip):
        """(entries, complete): the (path, status) changes between base and tip, and whether the list is whole."""
        data = self._api(f"repos/{self.repo}/compare/{base}...{tip}")
        files = [(entry["filename"], entry["status"]) for entry in data.get("files", [])]
        complete = data.get("status") in ("ahead", "identical") and len(files) < COMPARE_FILE_LIMIT
        return files, complete

    def open_prs(self):
        pages = self._api(f"repos/{self.repo}/pulls?state=open&base=develop&per_page=100", "--paginate", "--slurp")
        return [pr for page in pages for pr in page]

    def pr(self, number):
        return self._api(f"repos/{self.repo}/pulls/{number}")

    def parents(self, sha):
        return [parent["sha"] for parent in self._api(f"repos/{self.repo}/commits/{sha}")["parents"]]

    def contains(self, sha, ancestor):
        """Whether sha's history includes ancestor."""
        return self._api(f"repos/{self.repo}/compare/{ancestor}...{sha}")["status"] in ("ahead", "identical")

    def latest_status(self, sha, context):
        statuses = self._api(f"repos/{self.repo}/commits/{sha}/statuses?per_page=100")
        return next((status for status in statuses if status["context"] == context), None)

    def post_status(self, sha, context, state, description, url):
        self._api(f"repos/{self.repo}/statuses/{sha}", "-X", "POST", "-f", f"state={state}", "-f", f"context={context}",
                  "-f", f"description={description[:140]}", "-f", f"target_url={url}")

    def dispatch(self, number):
        subprocess.run(["gh", "workflow", "run", "editmodetestrunner.yml", "--repo", self.repo, "--ref", "develop",
                        "-f", f"pr={number}"], check=True)

    def trusted(self, pr):
        """trusted-pr-editmode.yml's rule: a branch here, or the author's own fork and write access or a merged PR."""
        if pr["head"]["repo"] and pr["head"]["repo"]["full_name"] == self.repo:
            return True
        author = pr["user"]["login"]
        if not pr["head"]["repo"] or pr["head"]["repo"]["owner"]["login"] != author:
            return False
        try:
            permission = self._api(f"repos/{self.repo}/collaborators/{author}/permission")["permission"]
        except subprocess.CalledProcessError:
            permission = "none"
        if permission in ("admin", "write"):
            return True
        try:
            merged = self._api("search/issues", "-X", "GET",
                               "-f", f"q=repo:{self.repo} is:pr is:merged author:{author}")["total_count"]
        except subprocess.CalledProcessError:
            merged = 0
        return merged >= 1


def stale_guardrails(github, base, tip, cache=None):
    """The guardrail paths develop changed between base and tip; ["(too many changes to list)"] when unknown."""
    if cache is not None and base in cache:
        return cache[base]
    files, complete = github.compare(base, tip)
    changed = [path for path, status in files if "editmode" in checks(path, status)]
    if not complete and not changed:
        changed = ["(too many changes to list)"]
    if cache is not None:
        cache[base] = changed
    return changed


def editmode_action(pr, status, tip, push_editmode, stale_fn):
    """What one PR's EditMode needs: None, "dispatch", "wait" (untrusted) or "pending" (a draft).

    Only a pass is checked. A failure, an error or a pending run already blocks the merge, and every new run reports
    on the develop it tested.
    """
    if status is None or status["state"] != "success":
        return None
    description = status.get("description") or ""
    if description.startswith("Docs only"):
        return None
    match = PASSED_ON.match(description)
    if match:
        if not stale_fn(match.group(1)):
            return None
    elif not push_editmode:
        return None
    return "pending" if pr["draft"] else "dispatch"


def fresh_merge(github, number, tip, attempts=10, wait=6):
    """The PR's test merge once GitHub has rebuilt it on tip or later, or None (conflicts, closed, or still old)."""
    for _ in range(attempts):
        pr = github.pr(number)
        if pr["state"] != "open" or pr["mergeable"] is False:
            return None
        merge = pr.get("merge_commit_sha")
        if pr["mergeable"] and merge and github.contains(github.parents(merge)[0], tip):
            return merge
        time.sleep(wait)
    return None


def remeasure(github, pr, tip, root, check, url):
    """Re-run develop's class_size.py or growth_check.py on the PR's fresh test merge and post the status."""
    context, script, waiver = SIZE_CHECKS[check]
    head = pr["head"]["sha"]
    github.post_status(head, context, "pending", f"Re-measuring: develop changed {script}", url)
    merge = fresh_merge(github, pr["number"], tip)
    if merge is None:
        github.post_status(head, context, "error", f"develop changed {script}: merge develop in to re-measure", url)
        return
    subprocess.run(["git", "-C", root, "fetch", "-q", "--no-tags", "--depth=2", "origin", merge], check=True)
    args = ["python3", "-I", "-B", os.path.join(root, "Tools/ci", script), "--repo", root,
            "--base", f"{merge}^1", "--head", merge]
    if any(label["name"] == waiver for label in pr.get("labels", [])):
        args.append("--waived")
    print(f"#{pr['number']} {context}:", flush=True)
    passed = subprocess.run(args).returncode == 0
    github.post_status(head, context, "success" if passed else "failure",
                       f"{context} re-measured on develop {tip[:9]}: " + ("passed" if passed else "failed, see the log"),
                       url)


def revalidate(github, tip, before, root, run_url, editmode_url, log=print):
    push = {}
    if before:
        entries, complete = github.compare(before, tip)
        push = guardrails_in(entries)
        if not complete:
            # Over the compare API's file limit: assume the push changed every kind of guardrail.
            for check in {check.replace(CHANGED_ONLY, "") for _, check in GUARDRAILS}:
                push.setdefault(check, ["(too many changes to list)"])
    if push:
        for check, paths in sorted(push.items()):
            log(f"This push changed {check} guardrails: {', '.join(paths[:5])}{' ...' if len(paths) > 5 else ''}")
    cache = {}
    stale_fn = lambda base: stale_guardrails(github, base, tip, cache)
    short = tip[:9]
    for pr in github.open_prs():
        number, head = pr["number"], pr["head"]["sha"]
        action = editmode_action(pr, github.latest_status(head, STATUS), tip, "editmode" in push, stale_fn)
        if action == "dispatch" and not github.trusted(pr):
            action = "wait"
        if action == "pending":
            github.post_status(head, STATUS, "pending",
                               f"Stale: develop's guardrails changed ({short}); re-runs when marked ready", editmode_url)
        elif action == "wait":
            github.post_status(head, STATUS, "pending",
                               f"Stale: develop's guardrails changed ({short}); waiting for a maintainer to re-run",
                               editmode_url)
        elif action == "dispatch":
            github.post_status(head, STATUS, "pending",
                               f"Stale: develop's guardrails changed ({short}); re-running", editmode_url)
            github.dispatch(number)
        if action:
            log(f"#{number} EditMode: {action}")
        if not pr["draft"]:
            for check in ("class-size", "growth"):
                if check in push:
                    remeasure(github, pr, tip, root, check, run_url)


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    commands = parser.add_subparsers(dest="command", required=True)
    run = commands.add_parser("revalidate")
    run.add_argument("repo")
    run.add_argument("--tip", required=True, help="the develop commit just pushed")
    run.add_argument("--before", default="", help="develop before the push; empty checks passes only")
    run.add_argument("--root", default=".", help="checkout of develop")
    fresh = commands.add_parser("fresh")
    fresh.add_argument("repo")
    fresh.add_argument("base", help="the develop commit a run tested")
    fresh.add_argument("--tip", default="develop")
    match = commands.add_parser("match")
    match.add_argument("paths", nargs="+")
    args = parser.parse_args(argv)

    if args.command == "match":
        for path in args.paths:
            print(f"{path}: {', '.join(sorted(checks(path))) or '-'}")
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
    run_url = f"{server}/{args.repo}/actions/runs/{os.environ.get('GITHUB_RUN_ID', '')}"
    revalidate(github, args.tip, args.before, args.root, run_url, EDITMODE_URL.format(server=server, repo=args.repo))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
