#!/usr/bin/env python3
"""Whether a fork PR's author is trusted to run Unity on CI without a maintainer's dispatch.

    python3 -I -B Tools/ci/trusted_author.py <owner/repo> <author>

Prints why (e.g. "write access", "3 merged PRs") and exits 0 when trusted; prints why not and exits 1 otherwise.
The one copy of the rule: trusted-pr-editmode.yml calls this for a new PR head, and guardrails.py imports it to
re-dispatch a stale pass. Both run from a checkout of develop, never the PR.

Trusted: write or admin access here (they can already push branches and dispatch any workflow), or at least one
merged PR here (owner, 2026-12-10: a maintainer has already read and accepted their code; no hand-kept list of names).
Only a maintainer can merge, so a PR can't earn it for itself. A failed API call counts as no: the PR waits rather
than runs. The caller also checks the PR comes from the author's own fork.
"""
import json
import subprocess
import sys


def _gh(*args):
    result = subprocess.run(["gh", "api", *args], capture_output=True, text=True, check=True)
    return json.loads(result.stdout)


def trusted_as(repo, author, gh=_gh):
    """Why the author is trusted, or None. .permission is admin, write, read or none; maintain reports as write."""
    try:
        permission = gh(f"repos/{repo}/collaborators/{author}/permission")["permission"]
    except subprocess.CalledProcessError:
        permission = "none"
    if permission in ("admin", "write"):
        return f"{permission} access"
    try:
        merged = gh("-X", "GET", "search/issues", "-f", f"q=repo:{repo} is:pr is:merged author:{author}")["total_count"]
    except subprocess.CalledProcessError:
        merged = 0
    return f"{merged} merged PRs" if merged >= 1 else None


def main(argv):
    if len(argv) != 2:
        print(__doc__.strip().splitlines()[2].strip(), file=sys.stderr)
        return 2
    repo, author = argv
    reason = trusted_as(repo, author)
    print(reason or f"{author} has neither write access nor a merged PR here yet")
    return 0 if reason else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
