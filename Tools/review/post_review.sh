#!/usr/bin/env bash
# Posts an independent-review comment and sets its merge gate (independent-review decision 27).
# A confirmed likely blocker submits a "changes requested" review that points at the comment; a run
# without one dismisses the earlier change request. It never approves: a human approval merges.
# Usage: Tools/review/post_review.sh <pr> [out-dir] [--force]
#   GH_TOKEN      the review bot's token (a GitHub App installation token), so the gate comes from the
#                 bot; without it, your gh login, which GitHub won't let request changes on your own PR
#   REVIEW_LOGIN  the login that token posts as, e.g. ss3d-review[bot] (an app token can't look it up)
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

me=${REVIEW_LOGIN:-$(gh api user --jq .login)}
# REST only: GraphQL's viewer and `gh pr comment --edit-last` don't work with an app token.
last_id=$(gh api "repos/$repo/issues/$pr/comments" --paginate \
    --jq ".[] | select(.user.login==\"$me\" and (.body | startswith(\"### Independent review\"))) | .id" | tail -1)
if [[ -n $last_id ]]; then
    url=$(gh api "repos/$repo/issues/comments/$last_id" -X PATCH -F body=@"$comment" --jq .html_url)
else
    url=$(gh api "repos/$repo/issues/$pr/comments" -X POST -F body=@"$comment" --jq .html_url)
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
    elif [[ $(gh api "repos/$repo/pulls/$pr" --jq .user.login) == "$me" ]]; then
        echo "$blockers confirmed blocker(s), but $me is the PR's author and GitHub won't request changes on your own PR; post with the review bot's token" >&2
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
