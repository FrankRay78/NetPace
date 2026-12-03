#!/usr/bin/env bash
#
# clear-workflow-labels.sh — take the issue-workflow labels off a closed issue.
#
# The seven labels below say where an *open* issue sits in the draft → review → confirm → build
# chain. Once the issue closes, by whatever route, they mean nothing, but they stay on it, so a
# label view such as "all `ready` issues" answers with closed ones too unless whoever asked
# remembered `is:open`. Every other label is left alone.
#
# WHY THE CLOSED CHECK IS HERE. An open issue must keep its labels. The trigger only says the
# issue was closed when the run was queued, and the script can also be run by hand with any
# number, so it asks GitHub what the issue is now. That also makes the rule provable from
# clear-workflow-labels.tests.sh.
#
# WHAT IT COSTS. One REST read (and a `gh repo view` ahead of it when GH_REPO is unset), plus one
# label write when the closed issue carries a workflow label.
#
# A write that fails is reported as a warning on the run and otherwise ignored: a label left
# behind is a tidy-up missed, not damage. A read that fails is the other way round — nothing can
# be decided without it, so the run fails and says so.
#
# Prerequisites: gh and jq on PATH, gh signed in with permission to edit issues. GH_REPO names
# the repository (`owner/name`); gh's own default applies when it is unset. Tests:
# scripts/clear-workflow-labels.tests.sh. Called by .github/workflows/clear-workflow-labels.yml.
#
#   Usage:  scripts/clear-workflow-labels.sh <issue-number>

# No -e: a failed label write is reported by name below rather than killing the run silently.
set -uo pipefail

# The issue-chain labels, and only those. Adding a label here is all it takes to have a close
# clear it too.
WORKFLOW_LABELS=(ready review refine confirm "needs answers" parked "needs triage")

usage() { echo "usage: scripts/clear-workflow-labels.sh <issue-number>" >&2; }
say() { echo "clear-workflow-labels: $*"; }
die() { echo "clear-workflow-labels: $*" >&2; exit 1; }

# True when the label named is one of the workflow labels above, false for every other label.
is_workflow_label() {
  local candidate
  for candidate in "${WORKFLOW_LABELS[@]}"; do
    [ "$1" = "$candidate" ] && return 0
  done
  return 1
}

main() {
  local n=${1:-} repo response state names label
  case "$n" in
    '' | *[!0-9]*) usage; exit 1 ;;
  esac

  # A failed lookup prints nothing to stdout, so an empty answer covers both "gh could not say"
  # and "gh said nothing".
  repo=${GH_REPO:-$(gh repo view --json nameWithOwner --jq .nameWithOwner)}
  [ -n "$repo" ] || die "could not tell which repository to work in; set GH_REPO to owner/name."

  response=$(gh api "repos/$repo/issues/$n") \
    || die "could not ask GitHub about issue #$n; no labels changed."

  state=$(jq -r '.state' <<<"$response") \
    || die "GitHub's answer about issue #$n was unreadable; no labels changed."
  case "$state" in
    closed) ;;
    open) say "issue #$n is open — no labels changed."; exit 0 ;;
    *) die "could not tell whether issue #$n is closed; no labels changed." ;;
  esac

  names=$(jq -r '.labels[].name' <<<"$response") \
    || die "the labels of issue #$n were unreadable; no labels changed."

  local -a cleared=() flags=()
  while IFS= read -r label; do
    if is_workflow_label "$label"; then
      cleared+=("$label")
      flags+=(--remove-label "$label")
    fi
  done <<<"$names"

  if [ "${#cleared[@]}" -eq 0 ]; then
    say "#$n carries no workflow label — left as it is."
    exit 0
  fi

  # One write, so a partial removal cannot leave the issue half-cleared.
  if gh issue edit "$n" "${flags[@]}" >/dev/null; then
    say "#$n: cleared ${cleared[*]}"
  else
    # A warning annotation, not a plain line: a write that fails for every issue and forever —
    # `issues: write` dropped from the workflow, a token scope changed — otherwise shows only
    # in the log of a green run, which nobody opens.
    echo "::warning::clear-workflow-labels: #$n: could not clear its workflow labels" \
      "— left as it is."
  fi
}

main "$@"
