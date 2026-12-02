#!/usr/bin/env bash
#
# workflow-models.tests.sh — standalone check that every Claude workflow takes its model and effort
# from gaffer's lookup.
#
# Each workflow looks its stage up with gaffer's chain/stage-flags.sh, from gaffer's main: the
# stage's row in gaffer's defaults/chain.json, with main's .gaffer/chain.json read over it. This
# matrix catches, from the working tree, what would go around that lookup: a model or effort a
# workflow writes for itself, a lookup run from the checkout, and a Claude step that does not pass
# on what its lookup wrote. The lookup's own behaviour, and which rows it accepts, is tested in
# gaffer. Exits non-zero on any failure.
#
#   Usage:  bash scripts/workflow-models.tests.sh

set -uo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO="$(cd "$HERE/.." && pwd)"

pass=0; fail=0; OUTPUT=
ok() { if eval "$2"; then echo "  ok   $1"; pass=$((pass+1)); else echo "  FAIL $1 -- output:[$OUTPUT]"; fail=$((fail+1)); fi; }

echo "The workflows and the lookup they run:"
# Every stage name a workflow looks up: its calls to the lookup.
names=$(cd "$REPO" && git grep -hoE 'stage-flags\.sh"? [a-z-]+' -- .github/workflows | awk '{print $2}' | sort -u)
OUTPUT=$names
ok "the workflows name at least one stage" '[ -n "$names" ]'
# A model or effort written as a literal value in a workflow is an answer the lookup does not
# give; a flag whose value is a step output is the workflow passing the lookup's answer on.
OUTPUT=$(cd "$REPO" && git grep -nE -- "--(model|effort)[ =]+['\"]?[A-Za-z0-9]" -- .github/workflows)
# SCENARIO: one change moves every stage
ok "no workflow names a model or effort of its own" '[ -z "$OUTPUT" ]'
# A lookup run from the checkout would read the pull request's own copy of the script or the
# file; gaffer's lookup, from its main, reads main's .gaffer/chain.json whatever the head holds.
OUTPUT=$(cd "$REPO" && git grep -nE 'stage-flags\.sh' -- .github/workflows | grep -vE '#' | grep -vE '(\$RUNNER_TEMP/gaffer|steps\.gaffer\.outputs\.dir \}\})/chain/stage-flags\.sh')
# SCENARIO: a pull request cannot change its own review model
ok "every lookup is gaffer's, from its main, never a script in the checkout" '[ -z "$OUTPUT" ]'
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
