#!/usr/bin/env bash
#
# refresh-guard.tests.sh — standalone test matrix for refresh-guard.sh.
#
# The guard decides whether a refresh's resolution may be pushed with a credential that can write
# workflow files. Each case builds a throwaway repository in which a branch and main conflict,
# resolves the merge, bundles the resolution as gaffer's refresh-pr.sh does, and then runs the
# guard in a separate clone that holds only the branch's starting head and main — the checkout the
# credentialed job has. Exits non-zero on any failure.
#
#   Usage:  scripts/refresh-guard.tests.sh

set -uo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SCRIPT="$HERE/refresh-guard.sh"

SB="$(mktemp -d)"
trap 'rm -rf "$SB"' EXIT

export GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_SYSTEM=/dev/null
# Newer git runs auto-maintenance detached after a commit or fetch. It can outlive a case and break
# the next one, which rebuilds its repositories at the same paths, so the guard's fetch fails at random.
export GIT_CONFIG_COUNT=2 GIT_CONFIG_KEY_0=maintenance.auto GIT_CONFIG_VALUE_0=false GIT_CONFIG_KEY_1=gc.auto GIT_CONFIG_VALUE_1=0
export GIT_AUTHOR_NAME=t GIT_AUTHOR_EMAIL=t@example.test GIT_COMMITTER_NAME=t GIT_COMMITTER_EMAIL=t@example.test

pass=0; fail=0; OUTPUT=; RC=
ok() { if eval "$2"; then echo "  ok   $1"; pass=$((pass+1)); else echo "  FAIL $1 -- rc=$RC output:[$OUTPUT]"; fail=$((fail+1)); fi; }

W="$SB/work"; DIR="$SB/refresh"; CLONE="$SB/clone"
g() { git -C "$W" "$@"; }

# build <extra> <conflicted file>... — a branch that conflicts with main in each named file, merged
# with each resolved by hand. <extra> names one more file the resolution changes that the merge did
# not conflict in, or is empty. Main also adds a workflow file of its own, which the merge brings in
# without a conflict. Leaves the result in $DIR as refresh-pr.sh merge would, and the clone the
# credentialed job would have in $CLONE.
build() {
  local extra=$1 file; shift
  rm -rf "$W" "$DIR" "$CLONE"; mkdir -p "$W" "$DIR"
  git init -q -b main "$W"
  mkdir -p "$W/.github/workflows" "$W/src"
  echo base > "$W/README.md"
  for file in "$@"; do mkdir -p "$W/$(dirname "$file")"; echo base > "$W/$file"; done
  g add -A; g commit -q -m base
  g checkout -q -b feature
  for file in "$@"; do echo feature > "$W/$file"; done
  [ "$#" -eq 0 ] && echo feature > "$W/src/feature.txt"
  g add -A; g commit -q -m feature
  g checkout -q main
  for file in "$@"; do echo main > "$W/$file"; done
  echo main > "$W/.github/workflows/main-only.yml"
  g add -A; g commit -q -m main
  g checkout -q feature
  HEAD_SHA=$(g rev-parse HEAD); MAIN_SHA=$(g rev-parse main)
  g merge -q --no-edit main >/dev/null 2>&1
  for file in "$@"; do echo resolved > "$W/$file"; done
  if [ -n "$extra" ]; then mkdir -p "$W/$(dirname "$extra")"; echo sneaky > "$W/$extra"; fi
  g add -A; g commit -q --no-edit
  COMMIT=$(g rev-parse HEAD)
  g bundle create -q "$DIR/refresh.bundle" HEAD "^$HEAD_SHA" "^$MAIN_SHA" 2>/dev/null
  g reset -q --hard "$HEAD_SHA"
  git clone -q --no-local "$W" "$CLONE" 2>/dev/null
  git -C "$CLONE" checkout -q -b scratch "$MAIN_SHA"
  refresh_json resolved
}
refresh_json() {
  jq -n --arg outcome "$1" --arg head "$HEAD_SHA" --arg main "$MAIN_SHA" --arg commit "$COMMIT" \
    '{schema: 1, pr: 7, outcome: $outcome, head: $head, main: $main, commit: $commit, reason: null}' > "$DIR/refresh.json"
}
run() { OUTPUT="$(cd "$CLONE" && bash "$SCRIPT" "$DIR" 2>&1)"; RC=$?; }
# reshape <parent>... — replace the bundled result with a commit of the same tree and these parents.
reshape() {
  local parent args=()
  for parent in "$@"; do args+=(-p "$parent"); done
  g reset -q --hard "$(g commit-tree "$COMMIT^{tree}" "${args[@]}" -m reshaped)"
  g bundle create -q "$DIR/refresh.bundle" HEAD "^$HEAD_SHA" "^$MAIN_SHA" 2>/dev/null
  g reset -q --hard "$HEAD_SHA"
}
NOT_ONE_MERGE='not one merge commit of the starting head'

echo "A resolution that leaves the workflows alone:"
build '' src/a.txt
run
ok "is let through, saying nothing" '[ "$RC" = 0 ] && [ -z "$OUTPUT" ]'
build '' .github/actions/setup/action.yml
run
ok "is let through when it resolves a file under .github that is not a workflow" '[ "$RC" = 0 ] && [ -z "$OUTPUT" ]'

echo "A resolution that touches a workflow file:"
build '' .github/workflows/ci.yml
run
ok "is refused, naming the file" '[ "$RC" = 1 ] && [ "$OUTPUT" = ".github/workflows/ci.yml" ]'
build '' src/a.txt .github/workflows/ci.yml .github/workflows/release.yml
run
ok "names every workflow file it changed and none of the others" '[ "$RC" = 1 ] && [ "$OUTPUT" = ".github/workflows/ci.yml
.github/workflows/release.yml" ]'
build .github/workflows/extra.yml src/a.txt
run
ok "is refused when it changes a workflow file the merge did not conflict in" '[ "$RC" = 1 ] && [ "$OUTPUT" = ".github/workflows/extra.yml" ]'
build '' ".github/workflows/a b@\`x\`.yml"
run
ok "names an unusual file without echoing its name" '[ "$RC" = 1 ] && [ "$OUTPUT" = ".github/workflows/<name not shown>" ]'

echo "A workflow file conflicted without markers:"
rm -rf "$W" "$DIR" "$CLONE"; mkdir -p "$W/.github/workflows" "$DIR"
git init -q -b main "$W"
echo base > "$W/.github/workflows/ci.yml"; g add -A; g commit -q -m base
g checkout -q -b feature; echo feature > "$W/.github/workflows/ci.yml"; g commit -q -a -m feature
g checkout -q main; g rm -q .github/workflows/ci.yml; g commit -q -m main
g checkout -q feature
HEAD_SHA=$(g rev-parse HEAD); MAIN_SHA=$(g rev-parse main)
g merge -q --no-edit main >/dev/null 2>&1
g add -A; g commit -q --no-edit # keeps the side git left in place
COMMIT=$(g rev-parse HEAD)
g bundle create -q "$DIR/refresh.bundle" HEAD "^$HEAD_SHA" "^$MAIN_SHA" 2>/dev/null
g reset -q --hard "$HEAD_SHA"
git clone -q --no-local "$W" "$CLONE" 2>/dev/null
git -C "$CLONE" checkout -q -b scratch "$MAIN_SHA"
refresh_json resolved
run
ok "is refused when it keeps one side of a modify/delete conflict" '[ "$RC" = 1 ] && [ "$OUTPUT" = ".github/workflows/ci.yml" ]'

echo "What the result says it is does not decide whether it is checked:"
build '' .github/workflows/ci.yml
refresh_json updated
run
ok "a resolution calling itself updated is still refused" '[ "$RC" = 1 ] && [ "$OUTPUT" = ".github/workflows/ci.yml" ]'
build '' .github/workflows/ci.yml
refresh_json bogus
run
ok "an outcome the guard does not know is an error" '[ "$RC" = 2 ] && [ -n "$OUTPUT" ]'
build '' .github/workflows/ci.yml
jq 'del(.outcome)' "$DIR/refresh.json" > "$DIR/x" && mv "$DIR/x" "$DIR/refresh.json"
run
ok "a result with no outcome is an error" '[ "$RC" = 2 ] && [ -n "$OUTPUT" ]'

echo "A merge of something that is not main:"
build '' src/a.txt
g checkout -q -b rogue main
echo sneaky > "$W/.github/workflows/rogue.yml"
g add -A; g commit -q -m rogue
g checkout -q feature
g merge -q --no-edit -X theirs rogue >/dev/null 2>&1
COMMIT=$(g rev-parse HEAD)
g bundle create -q "$DIR/refresh.bundle" HEAD "^$HEAD_SHA" "^$MAIN_SHA" 2>/dev/null
g reset -q --hard "$HEAD_SHA"
refresh_json updated
run
ok "is an error, not a pass" '[ "$RC" = 2 ] && grep -qF "not a commit of main" <<<"$OUTPUT"'

echo "A result that is not one merge commit of the starting head:"
build '' src/a.txt
reshape "$HEAD_SHA"
run
ok "a commit with one parent is an error" '[ "$RC" = 2 ] && grep -qF "$NOT_ONE_MERGE" <<<"$OUTPUT"'
build '' src/a.txt
g checkout -q -b third "$MAIN_SHA"; echo third > "$W/src/third.txt"; g add -A; g commit -q -m third
g checkout -q feature
reshape "$HEAD_SHA" "$MAIN_SHA" "$(g rev-parse third)"
run
ok "a merge of three commits is an error" '[ "$RC" = 2 ] && grep -qF "$NOT_ONE_MERGE" <<<"$OUTPUT"'
build '' src/a.txt
reshape "$MAIN_SHA" "$HEAD_SHA"
run
ok "a merge whose first parent is not the starting head is an error" '[ "$RC" = 2 ] && grep -qF "$NOT_ONE_MERGE" <<<"$OUTPUT"'

echo "What main brought in is not the resolution's:"
build ''
refresh_json updated
run
main_changed=$(g diff --name-only "$HEAD_SHA" "$MAIN_SHA")
ok "a merge with no resolution is let through, though main changed a workflow file" '[ "$RC" = 0 ] && [ -z "$OUTPUT" ] && grep -qF .github/workflows/main-only.yml <<<"$main_changed"'
build '' .github/workflows/ci.yml
refresh_json unresolved
run
ok "a refresh that gave up is let through, since nothing will be pushed" '[ "$RC" = 0 ] && [ -z "$OUTPUT" ]'

echo "What the guard cannot read:"
build '' src/a.txt
rm "$DIR/refresh.bundle"
run
ok "a resolution with no bundle is an error, not a pass" '[ "$RC" = 2 ] && [ -n "$OUTPUT" ]'
build '' src/a.txt
rm "$DIR/refresh.json"
run
ok "a directory with no refresh result is an error" '[ "$RC" = 2 ] && [ -n "$OUTPUT" ]'
build '' src/a.txt
printf 'not json' > "$DIR/refresh.json"
run
ok "a result that is not JSON is an error" '[ "$RC" = 2 ] && [ -n "$OUTPUT" ]'
build '' src/a.txt
jq '.head = "0000000000000000000000000000000000000001"' "$DIR/refresh.json" > "$DIR/x" && mv "$DIR/x" "$DIR/refresh.json"
run
ok "a result naming a head the commit does not merge into is an error" '[ "$RC" = 2 ] && grep -qF "$NOT_ONE_MERGE" <<<"$OUTPUT"'
OUTPUT="$(cd "$CLONE" && bash "$SCRIPT" 2>&1)"; RC=$?
ok "no directory is refused" '[ "$RC" = 2 ] && grep -qF usage <<<"$OUTPUT"'

echo
echo "RESULT: $pass passed, $fail failed"
# Declared exactly, never as a floor: a deleted block or an emptied loop list lowers the count with
# no failure to show for it (CONVENTIONS.md, Testing). Change it together with the cases.
declared=21
[ "$((pass + fail))" -eq "$declared" ] || { echo "FAIL: declared $declared cases, ran $((pass + fail))" >&2; exit 1; }
[ "$fail" = 0 ]
