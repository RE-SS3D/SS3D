#!/usr/bin/env bash
# Posts an independent-review comment and sets the required "Independent review" commit status on the
# reviewed head (independent-review decisions 27-29): failure while a confirmed blocker stands, success
# otherwise. The comment ends in a hidden marker with the reviewed head and how many blockers need a fix
# rather than a waiver; review-waiver.yml refuses the label while that count is above 0 (decision 39). It never approves: a human approval merges. A push clears it, since statuses are per commit,
# unless the push only merges develop, or is a small, safe follow-up to a green review
# (review-carry-forward.yml carries it, decisions 32-33).
# Usage: Tools/review/post_review.sh <pr> [out-dir] [--force]
#   GH_TOKEN      an installation token of the ss3d-review GitHub App (pull requests write, commit
#                 statuses write), so the comment and status come from the bot
#   REVIEW_LOGIN  the login that token posts as, e.g. dr-slopmop[bot]; it follows the app's name
#                 (an app token can't look it up)
set -euo pipefail
pr=${1:?usage: post_review.sh <pr> [out-dir] [--force]}
out=${2:-review-out}
force=${3:-}
repo=SpaceStation3D/SS3D
comment=$out/pr-$pr.comment.md
gate=$out/pr-$pr.gate
[[ -s $comment ]] || { echo "no comment at $comment" >&2; exit 1; }

# A bare @name notifies that user; they belong in backticks.
if grep -nE '(^|[^`[:alnum:]])@[A-Za-z0-9-]+' "$comment"; then
    echo "bare @mention(s) above; put them in backticks or pass --force" >&2
    [[ $force == --force ]] || exit 1
fi

# Read the gate before posting anything. A 🔴 row means a confirmed blocker and the gate counts them, so the
# two must agree, or the comment would say "fix before merge" over a green status (decision 31, #1589).
head='' blockers='' fix_required=''
if [[ -s $gate ]]; then
    head=$(sed -n 's/^head: *\([0-9a-f]\{40\}\).*/\1/p' "$gate")
    blockers=$(sed -n 's/^confirmed-blockers: *\([0-9]\+\).*/\1/p' "$gate")
    fix_required=$(sed -n 's/^fix-required: *\([0-9]\+\).*/\1/p' "$gate")
    [[ -n $head && -n $blockers && -n $fix_required ]] ||
        { echo "can't read head, confirmed-blockers and fix-required from $gate; nothing posted" >&2; exit 1; }
    (( fix_required <= blockers )) ||
        { echo "$gate counts $fix_required fix-required of $blockers confirmed blocker(s); nothing posted" >&2; exit 1; }
    red=$(grep -c '🔴' "$comment" || true)
    if (( blockers == 0 && red > 0 )) || (( blockers > 0 && red == 0 )); then
        echo "the comment has $red 🔴 row(s) but $gate counts $blockers confirmed blocker(s); fix one or pass --force" >&2
        [[ $force == --force ]] || exit 1
    fi
fi

me=${REVIEW_LOGIN:-$(gh api user --jq .login)}
# Each review round is a new comment, so the earlier rounds stay readable (decision 15, as changed by
# decision 30); the earlier ones are collapsed as outdated. REST for the lookups: GraphQL's viewer and
# `gh pr comment --edit-last` don't work with an app token.
earlier=$(gh api "repos/$repo/issues/$pr/comments" --paginate \
    --jq ".[] | select(.user.login==\"$me\" and (.body | startswith(\"### Independent review\"))) | .node_id")
body=$comment
if [[ -n $head ]]; then
    body=$(mktemp)
    trap 'rm -f "$body"' EXIT
    { cat "$comment"; printf '\n<!-- independent-review head=%s fix-required=%s -->\n' "$head" "$fix_required"; } > "$body"
fi
url=$(gh api "repos/$repo/issues/$pr/comments" -X POST -F body=@"$body" --jq .html_url)
echo "$url"
# GraphQL sometimes answers "Something went wrong" once and succeeds on a retry (#1580's re-review).
for node in $earlier; do
    for attempt in 1 2 3; do
        gh api graphql -f id="$node" -f query='mutation($id: ID!) {
            minimizeComment(input: {subjectId: $id, classifier: OUTDATED}) { clientMutationId } }' >/dev/null 2>&1 && break
        (( attempt == 3 )) && echo "couldn't collapse an earlier review comment ($node)" >&2
        sleep $((attempt * 5))
    done
done

if [[ ! -s $gate ]]; then
    echo "no $gate (older skill version): comment only, status unchanged" >&2
    exit 0
fi

if (( blockers > 0 )); then
    state=failure description="$blockers confirmed blocker(s), $fix_required needing a fix: see the review comment"
else
    state=success description="No confirmed blockers"
fi
gh api "repos/$repo/statuses/$head" -X POST -f state="$state" -f context="Independent review" \
    -f description="$description" -f target_url="$url" >/dev/null
echo "Independent review: $state on ${head:0:9} ($description)"

current=$(gh api "repos/$repo/pulls/$pr" --jq .head.sha)
[[ $current == "$head" ]] || echo "PR #$pr has moved to ${current:0:9} since the review: re-run it before it can merge" >&2
