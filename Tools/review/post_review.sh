#!/usr/bin/env bash
# Posts an independent-review comment and sets its merge gate (independent-review decision 27).
# A confirmed likely blocker submits a "changes requested" review that points at the comment; a run
# without one dismisses the earlier change request. It never approves: a human approval merges.
# Usage: Tools/review/post_review.sh <pr> [out-dir] [--force]
#   GH_TOKEN  the review bot's token, so the gate comes from the bot (defaults to your gh login,
#             which GitHub won't let request changes on your own PR)
set -euo pipefail
pr=${1:?usage: post_review.sh <pr> [out-dir] [--force]}
out=${2:-review-out}
force=${3:-}
repo=RE-SS3D/SS3D
comment=$out/pr-$pr.comment.md
gate=$out/pr-$pr.gate
[[ -s $comment ]] || { echo "no comment at $comment" >&2; exit 1; }

# A bare @name notifies that user; they belong in backticks.
if grep -nE '(^|[^`[:alnum:]])@[A-Za-z0-9-]+' "$comment"; then
    echo "bare @mention(s) above; put them in backticks or pass --force" >&2
    [[ $force == --force ]] || exit 1
fi

me=$(gh api user --jq .login)
last=$(gh pr view "$pr" -R "$repo" --json comments \
    --jq "[.comments[] | select(.author.login==\"$me\")] | last | .body // \"\"" | head -1)
if [[ $last == "### Independent review"* ]]; then
    url=$(gh pr comment "$pr" -R "$repo" --body-file "$comment" --edit-last)
else
    url=$(gh pr comment "$pr" -R "$repo" --body-file "$comment")
fi
echo "$url"

if [[ ! -s $gate ]]; then
    echo "no $gate (older skill version): comment only, gate unchanged" >&2
    exit 0
fi
blockers=$(sed -n 's/^confirmed-blockers: *\([0-9]\+\).*/\1/p' "$gate")
[[ -n $blockers ]] || { echo "can't read $gate; gate unchanged" >&2; exit 1; }

open_requests=$(gh api "repos/$repo/pulls/$pr/reviews" --paginate \
    --jq ".[] | select(.user.login==\"$me\" and .state==\"CHANGES_REQUESTED\") | .id")

if (( blockers > 0 )); then
    if [[ -n $open_requests ]]; then
        echo "changes already requested by $me; gate unchanged"
    elif [[ $(gh pr view "$pr" -R "$repo" --json author --jq .author.login) == "$me" ]]; then
        echo "$blockers confirmed blocker(s), but $me is the PR's author and GitHub won't request changes on your own PR; set GH_TOKEN to the review bot's token" >&2
    else
        gh api "repos/$repo/pulls/$pr/reviews" -X POST -f event=REQUEST_CHANGES -f body="The independent review found $blockers confirmed blocker(s): see $url.

A re-run that finds none dismisses this review, and a maintainer can dismiss it to override. This review never approves; a human reviewer does." --jq .html_url
    fi
else
    for id in $open_requests; do
        gh api "repos/$repo/pulls/$pr/reviews/$id/dismissals" -X PUT -f event=DISMISS \
            -f message="The latest independent review found no confirmed blockers." --jq '"dismissed \(.html_url)"'
    done
fi
