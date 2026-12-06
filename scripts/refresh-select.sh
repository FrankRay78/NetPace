#!/usr/bin/env bash
#
# refresh-select.sh — print, as a JSON array of numbers, the open pull requests a push to main
# should refresh. Used by .github/workflows/refresh-prs.yml, which refreshes each one it names.
#
# A pull request is named when it is open, ready for review, into main, from a branch of this
# repository, opened by the maintainer, and its head lacks commits main has, save one given up on
# (below). A draft, a fork's, anyone else's or one into another branch is never read further.
# Whether the head conflicts is not decided here: gaffer's chain/refresh-pr.sh finds that out, and
# starts an agent only where it does.
#
# Do not read behind from `mergeStateStatus`: it reports BLOCKED, not BEHIND, for a pull request
# that is behind while a required check is running.
# Rationale: docs/change-intent-records/2026-12-06-a-refresh-pushes-with-a-credential-only-main-can-read.md
#
# A pull request the refresh gave up on is skipped for as long as its head is the one its latest
# give-up comment names, so the maintainer's next push to it makes it eligible again. The comment is
# gaffer's: its first line is `<!-- gaffer-refresh-failed head=<sha> -->` (gaffer's docs/unattended.md
# → *A refresh workflow*). Only comments by the account the push job posts as are read, since anyone
# may write the marker on a public repository. The latest comment is chosen after the listing, never
# inside `--jq`: with `--paginate`, gh runs the filter once per page.
#
# Prerequisites: gh signed in, jq. GH_REPO names the repository (`owner/name`) and is required.
# Tests: scripts/refresh-select.tests.sh.
#
#   Usage:  GH_REPO=owner/name scripts/refresh-select.sh

set -euo pipefail

MAINTAINER='FrankRay78'
GIVE_UP_BOT='github-actions[bot]'
GIVE_UP_PATTERN='\A<!-- gaffer-refresh-failed head=([0-9a-f]{40}|[0-9a-f]{64}) -->(\r?\n|\z)'

die() { echo "refresh-select: $*" >&2; exit 1; }

[ -n "${GH_REPO:-}" ] || die "GH_REPO must name the repository (owner/name)."

# given_up_head <number> — the head the latest give-up comment on the pull request names, or nothing.
given_up_head() {
  local comments
  comments=$(gh api --paginate "repos/$GH_REPO/issues/$1/comments" \
    --jq ".[] | select(.user.login == \"$GIVE_UP_BOT\") | {created_at, body} | @json") \
    || die "the comments on #$1 could not be read."
  jq -rs --arg pattern "$GIVE_UP_PATTERN" 'map(select(.body | test($pattern))) | sort_by(.created_at) | last
    | if . == null then empty else (.body | match($pattern).captures[0].string) end' <<<"$comments"
}

prs=$(gh pr list --repo "$GH_REPO" --state open --base main --limit 200 \
  --json number,headRefOid,baseRefName,isDraft,isCrossRepository,author) \
  || die "the open pull requests could not be listed."

candidates=$(jq -r --arg maintainer "$MAINTAINER" '.[]
  | select(.author.login == $maintainer and .baseRefName == "main"
      and .isDraft == false and .isCrossRepository == false)
  | "\(.number) \(.headRefOid)"' <<<"$prs") || die "the pull request list could not be read."

selected=()
while read -r number head; do
  [ -n "$number" ] || continue
  behind=$(gh api "repos/$GH_REPO/compare/main...$head" --jq .behind_by) \
    || die "how far #$number is behind main could not be read."
  [[ $behind =~ ^[0-9]+$ ]] || die "how far #$number is behind main could not be read."
  [ "$behind" -gt 0 ] || continue
  # Assigned first: a die inside the substitution would end only the substitution.
  given_up=$(given_up_head "$number") || exit 1
  [ "$given_up" != "$head" ] || continue
  selected+=("$number")
done <<<"$candidates"

if [ "${#selected[@]}" -eq 0 ]; then
  echo '[]'
else
  printf '%s\n' "${selected[@]}" | jq -sc 'map(tonumber) | sort'
fi
