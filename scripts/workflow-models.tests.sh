#!/usr/bin/env bash
#
# workflow-models.tests.sh — standalone check that every Claude workflow takes its model and effort
# from the `stages` of .gaffer/chain.json.
#
# Each workflow looks its stage up with gaffer's chain/stage-flags.sh, which reads main's
# .gaffer/chain.json and fails on a stage with no row. This matrix catches the same gaps before
# merge, from the working tree: a stage a workflow looks up that the file has no full row for, a
# model or effort a workflow writes for itself, and a Claude step that does not pass on what its
# lookup wrote. The lookup's own behaviour is tested in gaffer. Exits non-zero on any failure.
#
#   Usage:  bash scripts/workflow-models.tests.sh

set -uo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO="$(cd "$HERE/.." && pwd)"
SETTINGS="$REPO/.gaffer/chain.json"

pass=0; fail=0; OUTPUT=
ok() { if eval "$2"; then echo "  ok   $1"; pass=$((pass+1)); else echo "  FAIL $1 -- output:[$OUTPUT]"; fail=$((fail+1)); fi; }

echo "The workflows and the settings file they read:"
# Every stage name a workflow looks up: its calls to the lookup.
names=$(cd "$REPO" && git grep -hoE 'stage-flags\.sh"? [a-z-]+' -- .github/workflows | awk '{print $2}' | sort -u)
OUTPUT=$names
ok "the workflows name at least one stage" '[ -n "$names" ]'
missing=
for n in $names; do
  jq -e --arg s "$n" '.stages[$s] | (.model | type == "string" and length > 0) and (.effort | IN("low", "medium", "high", "xhigh", "max"))' "$SETTINGS" >/dev/null 2>&1 || missing="$missing $n"
done
OUTPUT=$missing
ok "every stage a workflow names has a full row in .gaffer/chain.json" '[ -z "$missing" ]'
# A model or effort written as a literal value in a workflow is an answer the settings file does
# not give; a flag whose value is a step output is the workflow passing the file's answer on.
OUTPUT=$(cd "$REPO" && git grep -nE -- "--(model|effort)[ =]+['\"]?[A-Za-z0-9]" -- .github/workflows)
ok "no workflow names a model or effort of its own" '[ -z "$OUTPUT" ]'
# A Claude step whose claude_args does not open with a looked-up output, or that reads an output
# the lookup never writes, starts claude on the default model with nothing failing.
unwired=
for f in $(cd "$REPO" && git grep -l 'anthropics/claude-code-action' -- .github/workflows); do
  steps=$(grep -c 'uses: anthropics/claude-code-action' "$REPO/$f")
  wired=$(grep -cF "claude_args: '\${{ steps.model.outputs." "$REPO/$f")
  [ "$steps" = "$wired" ] || unwired="$unwired $f"
  for o in $(grep -oE 'steps\.model\.outputs\.[a-z]+' "$REPO/$f" | sed 's/.*\.//' | sort -u); do
    grep -qF "echo \"$o=" "$REPO/$f" || unwired="$unwired $f:$o"
  done
done
OUTPUT=$unwired
ok "every Claude step in a workflow passes on a model its lookup wrote" '[ -z "$unwired" ]'

echo ""
echo "RESULT: $pass passed, $fail failed"
[ "$fail" = 0 ]
