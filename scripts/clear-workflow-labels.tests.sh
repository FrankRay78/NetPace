#!/usr/bin/env bash
#
# clear-workflow-labels.tests.sh — standalone test matrix for clear-workflow-labels.sh.
#
# The script's job is deciding: whether GitHub reports the issue as closed, whether it carries a
# workflow label, and what to leave alone. All of that is provable from outside with a stub `gh`
# first on PATH, so nothing reaches GitHub, no label is really removed and nothing is spent. Exits
# non-zero on any failure. Run it after any edit to the script.
#
# The stub holds the repository's issues in issues.json. Label writes are applied to that file, so
# what the script did is read back from the state it changed rather than from its own output. A
# gh-fail file makes every call fail, as an outage would; a gh-fail-edit-<n> file fails only the
# write to that one issue.
#
# The closed check lives in the script so that it is provable here. The one thing this matrix
# cannot reach is the trigger itself — that closing an issue starts a run — because the tool that
# decides it is GitHub Actions (CONVENTIONS.md, Test-driven development, configuration/tooling).
#
#   Usage:  scripts/clear-workflow-labels.tests.sh

set -uo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SCRIPT="$HERE/clear-workflow-labels.sh"

SB="$(mktemp -d)"
trap 'rm -rf "$SB"' EXIT

mkdir -p "$SB/bin"
cat > "$SB/bin/gh" <<'STUB'
#!/usr/bin/env bash
{ for a in "$@"; do printf '%s|' "$a"; done; printf '\n'; } >> "$STUB_DIR/gh-log"
if [ -f "$STUB_DIR/gh-fail" ]; then echo "gh: HTTP 502: Bad Gateway" >&2; exit 1; fi
args=("$@")
opts() { local i; for ((i = 0; i < ${#args[@]}; i++)); do [ "${args[i]}" = "$1" ] && printf '%s\n' "${args[i+1]}"; done; }
case "$1 $2" in
  "api repos/o/r/issues/"*)
    jq -ce --argjson n "${2##*/}" \
      '.[] | select(.number == $n) | {number, state, labels: (.labels | map({name: .}))}' \
      "$STUB_DIR/issues.json" || { echo "gh: Not Found (HTTP 404)" >&2; exit 1; } ;;
  "issue edit")
    n=$3
    [ -f "$STUB_DIR/gh-fail-edit-$n" ] && { echo "gh: could not edit issue #$n" >&2; exit 1; }
    removed=$(opts --remove-label | jq -Rs -c 'split("\n") | map(select(length > 0))')
    jq --argjson n "$n" --argjson r "$removed" \
      'map(if .number == $n then .labels -= $r else . end)' \
      "$STUB_DIR/issues.json" > "$STUB_DIR/issues.tmp" && mv "$STUB_DIR/issues.tmp" "$STUB_DIR/issues.json" ;;
  *)
    echo "stub gh: unexpected call: $*" >&2; exit 1 ;;
esac
STUB
chmod +x "$SB/bin/gh"

pass=0; fail=0; cases=0
ok() { if eval "$2"; then echo "  ok   $1"; pass=$((pass+1)); else echo "  FAIL $1 -- rc=$RC output:[$OUTPUT]"; fail=$((fail+1)); fi; }

# A fresh case: an empty stub directory, no issues.
new_case() {
  cases=$((cases+1))
  export STUB_DIR="$SB/case$cases"
  mkdir -p "$STUB_DIR"
  echo '[]' > "$STUB_DIR/issues.json"
}

# issues <json> — the repository's issues, as [{number, state, labels}].
issues() { printf '%s' "$1" > "$STUB_DIR/issues.json"; }

# run [args…] — one run of the script. Sets OUTPUT (stdout and stderr) and RC.
run() {
  OUTPUT="$(GH_REPO=o/r PATH="$SB/bin:$PATH" bash "$SCRIPT" "$@" </dev/null 2>&1)"; RC=$?
}

labels_of() { jq -r --argjson n "$1" '.[] | select(.number == $n) | .labels | join(",")' "$STUB_DIR/issues.json"; }
# The count is 0, not the empty string, when no call has been logged at all.
writes() { local c; c=$(grep -cE '^issue\|edit\|' "$STUB_DIR/gh-log" 2>/dev/null); echo "${c:-0}"; }

echo "A closed issue loses its workflow labels, however it was closed:"
# SCENARIO: Issue closed by hand loses its workflow labels
new_case
issues '[{"number":5,"state":"closed","labels":["ready","feature"]},{"number":7,"state":"closed","labels":["ready"]}]'
run 5
ok "exits 0" '[ "$RC" = 0 ]'
ok "the workflow label is gone and the other stays" '[ "$(labels_of 5)" = feature ]'
ok "an issue the run was not asked about keeps its labels" '[ "$(labels_of 7)" = ready ]'

# SCENARIO: Merged PR still clears the issues it closed
new_case
issues '[{"number":6,"state":"closed","labels":["needs answers","bug"]}]'
run 6
ok "a label with a space in its name goes too" '[ "$RC" = 0 ] && [ "$(labels_of 6)" = bug ]'

new_case
issues '[{"number":9,"state":"closed","labels":["ready","review","refine","confirm","needs answers","parked","needs triage","bug","documentation"]}]'
run 9
ok "all four go, in one write" '[ "$RC" = 0 ] && [ "$(writes)" = 1 ]'
ok "and every other label is left exactly as it was, review, refine and confirm among them" \
  '[ "$(labels_of 9)" = "review,refine,confirm,bug,documentation" ]'

echo "Nothing to do is not a failure:"
new_case
issues '[{"number":3,"state":"closed","labels":["bug","feature"]}]'
run 3
ok "an issue carrying none of the four is left as it is, with no write at all" \
  '[ "$RC" = 0 ] && [ "$(writes)" = 0 ] && [ "$(labels_of 3)" = "bug,feature" ]'

new_case
issues '[{"number":2,"state":"closed","labels":[]}]'
run 2
ok "an issue with no label at all completes without error, with no write" \
  '[ "$RC" = 0 ] && [ "$(writes)" = 0 ]'

# A workflow label name is matched whole: `ready for release` is somebody else's label.
new_case
issues '[{"number":12,"state":"closed","labels":["ready for release","unready","ready"]}]'
run 12
ok "a label that merely contains a workflow label name is left alone" \
  '[ "$RC" = 0 ] && [ "$(labels_of 12)" = "ready for release,unready" ]'

echo "An open issue is left alone:"
# SCENARIO: PR closed unmerged changes nothing
new_case
issues '[{"number":5,"state":"open","labels":["ready","feature"]}]'
run 5
ok "exits 0 and says it is open" '[ "$RC" = 0 ] && grep -qi "open" <<<"$OUTPUT"'
ok "an open issue keeps its labels" '[ "$(writes)" = 0 ] && [ "$(labels_of 5)" = "ready,feature" ]'

echo "A failed removal is reported and does not fail the run:"
new_case
issues '[{"number":4,"state":"closed","labels":["ready"]}]'
touch "$STUB_DIR/gh-fail-edit-4"
run 4
ok "the run still succeeds" '[ "$RC" = 0 ]'
ok "the issue that could not be cleared keeps its labels" '[ "$(labels_of 4)" = ready ]'
# Tolerating the failure is only defensible because it is reported, so the report is asserted
# too: without this, deleting the warning entirely leaves the matrix green.
ok "the write was attempted, and the failure is reported as a warning naming the issue" \
  '[ "$(writes)" = 1 ] && grep -q "::warning::.*#4" <<<"$OUTPUT"'

echo "An unanswerable question fails loudly:"
new_case
issues '[{"number":5,"state":"closed","labels":["ready"]}]'
touch "$STUB_DIR/gh-fail"
run 5
ok "a failed query exits non-zero and changes nothing" \
  '[ "$RC" != 0 ] && [ "$(writes)" = 0 ] && [ "$(labels_of 5)" = ready ]'

new_case
issues '[{"number":5,"state":null,"labels":["ready"]}]'
run 5
ok "an answer that does not say whether it is closed exits non-zero and changes nothing" \
  '[ "$RC" != 0 ] && [ "$(writes)" = 0 ] && [ "$(labels_of 5)" = ready ]'

echo "Wrong invocation is refused:"
new_case
issues '[{"number":5,"state":"closed","labels":["ready"]}]'
run
ok "no issue number exits 1 with usage, changing nothing" \
  '[ "$RC" = 1 ] && grep -q "usage:.*<issue-number>" <<<"$OUTPUT" && [ "$(labels_of 5)" = ready ]'
run not-a-number
ok "a non-numeric argument exits 1 with usage, changing nothing" \
  '[ "$RC" = 1 ] && grep -q usage <<<"$OUTPUT" && [ "$(labels_of 5)" = ready ]'

echo ""
echo "RESULT: $pass passed, $fail failed"
# Declared exactly, never as a floor: a deleted block or an emptied loop list lowers the count with
# no failure to show for it (CONVENTIONS.md, Testing). Change it together with the cases.
declared=18
[ "$((pass + fail))" -eq "$declared" ] || { echo "FAIL: declared $declared cases, ran $((pass + fail))" >&2; exit 1; }
[ "$fail" = 0 ]
