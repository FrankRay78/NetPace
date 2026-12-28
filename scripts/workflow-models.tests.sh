#!/usr/bin/env bash
#
# workflow-models.tests.sh — standalone check that every Claude workflow takes its model and effort
# from gaffer's lookup.
#
# Each workflow looks its stage up with gaffer's chain/stage-flags.sh, run from a clone of gaffer's
# main (gaffer's docs/chain.md → *Workflow stages*). This matrix checks, from the working tree, the
# wiring that makes that true: no workflow writes a model or effort of its own, every workflow that
# starts claude clones gaffer's main, and every model a Claude step is given was assigned once, from
# that clone's lookup. Whether a stage name is one gaffer knows is not checked here: the lookup
# refuses an unknown name at run time, before claude starts, and its own behaviour is tested in
# gaffer. Exits non-zero on any failure.
#
#   Usage:  bash scripts/workflow-models.tests.sh

set -uo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO="$(cd "$HERE/.." && pwd)"

pass=0; fail=0; OUTPUT=
ok() { if eval "$2"; then echo "  ok   $1"; pass=$((pass+1)); else echo "  FAIL $1 -- output:[$OUTPUT]"; fail=$((fail+1)); fi; }

# The directory a workflow's lookup may run from: the clone itself, or the step output naming it.
GAFFER='(\$RUNNER_TEMP/gaffer|\$\{\{ steps\.gaffer\.outputs\.dir \}\})'

echo "The workflows and the lookup they run:"
workflows=$(cd "$REPO" && git grep -l 'uses: anthropics/claude-code-action' -- .github/workflows)
OUTPUT=$workflows
ok "at least one workflow starts claude" '[ -n "$workflows" ]'
# A model or effort written as a literal value in a workflow is an answer the lookup does not
# give; a flag whose value is a step output is the workflow passing the lookup's answer on.
OUTPUT=$(cd "$REPO" && git grep -nE -- "--(model|effort)[ =]+['\"]?[A-Za-z0-9]" -- .github/workflows)
# SCENARIO: one change moves every stage
ok "no workflow names a model or effort of its own" '[ -z "$OUTPUT" ]'
uncloned=
for f in $workflows; do
  grep -qE '^[[:space:]]*git clone .*--branch main https://github\.com/FrankRay78/gaffer-claude\.git "\$RUNNER_TEMP/gaffer"$' "$REPO/$f" \
    || uncloned="$uncloned $f"
  if grep -qF 'steps.gaffer.outputs.dir' "$REPO/$f"; then
    grep -qE '^[[:space:]]*echo "dir=\$RUNNER_TEMP/gaffer" >> "\$GITHUB_OUTPUT"$' "$REPO/$f" || uncloned="$uncloned $f:dir"
  fi
  if grep -qF 'steps.gaffer.outputs.plugin' "$REPO/$f"; then
    grep -qE '^[[:space:]]*echo "plugin=\$RUNNER_TEMP/gaffer/plugin" >> "\$GITHUB_OUTPUT"$' "$REPO/$f" || uncloned="$uncloned $f:plugin"
  fi
done
OUTPUT=$uncloned
ok "every workflow that starts claude clones gaffer's main" '[ -z "$uncloned" ]'
# Every Claude step's claude_args opens with a model output, and every such output is written from
# a variable assigned once, from the lookup in gaffer's clone. A lookup run from the checkout, or a
# model read any other way, would read the pull request's own files, not main's.
unwired=
for f in $workflows; do
  steps=$(grep -c 'uses: anthropics/claude-code-action' "$REPO/$f")
  wired=$(grep -cF "claude_args: '\${{ steps.model.outputs." "$REPO/$f")
  [ "$steps" = "$wired" ] || unwired="$unwired $f"
  for o in $(grep -oE 'steps\.model\.outputs\.[a-z_]+' "$REPO/$f" | sed 's/.*\.//' | sort -u); do
    v=$(grep -oE "^[[:space:]]*echo \"$o=\\\$[a-z_]+\" >> \"\\\$GITHUB_OUTPUT\"$" "$REPO/$f" | sed -E 's/.*\$([a-z_]+)".*/\1/')
    if [ -z "$v" ] || [ "$(wc -l <<<"$v")" != 1 ] || [ "$(grep -cE "^[[:space:]]*$v=" "$REPO/$f")" != 1 ] \
      || ! grep -qE "^[[:space:]]*$v=\\\$\\(bash \"$GAFFER/chain/stage-flags\\.sh\" [a-z-]+\\)$" "$REPO/$f"; then
      unwired="$unwired $f:$o"
    fi
  done
done
OUTPUT=$unwired
# SCENARIO: a pull request cannot change its own review model
ok "every Claude step takes its model from the lookup in gaffer's clone" '[ -z "$unwired" ]'

echo ""
echo "RESULT: $pass passed, $fail failed"
# Exact, never a floor: change it together with the cases (CONVENTIONS.md, Testing).
declared=4
[ "$((pass + fail))" -eq "$declared" ] || { echo "FAIL: declared $declared cases, ran $((pass + fail))" >&2; exit 1; }
[ "$fail" = 0 ]
