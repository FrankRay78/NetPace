#!/usr/bin/env bash
#
# refresh-select.tests.sh — standalone test matrix for refresh-select.sh.
#
# The script decides which open pull requests a push to main refreshes, so what is provable from
# outside is which numbers it prints for a given set of pull requests, and which it never reads
# further. A stub `gh` first on PATH serves the open pull requests from prs.json, holding only the
# `--json` fields asked for, the compare reply from compare-<sha>, and each pull request's comments
# from comments-<n>.json, running the script's own `--jq` filters so those under test are the real ones. Every
# call is logged, which is how a case proves a pull request that is not refreshed was not looked
# into. A gh-fail file makes every call fail. Exits non-zero on any failure.
#
#   Usage:  scripts/refresh-select.tests.sh

set -uo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SCRIPT="$HERE/refresh-select.sh"

SB="$(mktemp -d)"
trap 'rm -rf "$SB"' EXIT

mkdir -p "$SB/bin"
cat > "$SB/bin/gh" <<'STUB'
#!/usr/bin/env bash
{ for a in "$@"; do printf '%s|' "$a"; done; printf '\n'; } >> "$STUB_DIR/gh-log"
[ -f "$STUB_DIR/gh-fail" ] && { echo "gh: HTTP 502: Bad Gateway" >&2; exit 1; }
args=("$@")
opt() { local i; for ((i = 0; i < ${#args[@]}; i++)); do [ "${args[i]}" = "$1" ] && printf '%s\n' "${args[i+1]}"; done; }
case "$1 $2" in
  "pr list") jq -c --arg fields "$(opt --json)" '($fields | split(",")) as $f
      | map(with_entries(select(.key as $k | $f | index($k))))' "$STUB_DIR/prs.json" ;;
  "api repos/"*)
    case "$2" in
      */compare/main...*) jq -r "$(opt --jq)" "$STUB_DIR/compare-${2##*...}" ;;
      *) echo "stub gh: unexpected call: $*" >&2; exit 1 ;;
    esac ;;
  "api --paginate")
    n=$(grep -oE 'issues/[0-9]+' <<<"$3" | cut -d/ -f2)
    [ -f "$STUB_DIR/gh-fail-comments" ] && { echo "gh: HTTP 502: Bad Gateway" >&2; exit 1; }
    jq -r "$(opt --jq)" "$STUB_DIR/comments-$n.json" ;;
  *) echo "stub gh: unexpected call: $*" >&2; exit 1 ;;
esac
STUB
chmod +x "$SB/bin/gh"

pass=0; fail=0; OUTPUT=; RC=
ok() { if eval "$2"; then echo "  ok   $1"; pass=$((pass+1)); else echo "  FAIL $1 -- rc=$RC output:[$OUTPUT]"; fail=$((fail+1)); fi; }

fresh() { export STUB_DIR="$SB/case"; rm -rf "$STUB_DIR"; mkdir -p "$STUB_DIR"; : > "$STUB_DIR/gh-log"; }
run() { OUTPUT="$(GH_REPO=example/repo PATH="$SB/bin:$PATH" bash "$SCRIPT" 2>"$STUB_DIR/stderr")"; RC=$?; }

# A head is forty hex digits; sha <n> is the one pull request <n> has.
sha() { printf '%040x' "$1"; }
# pr <n> [key=value ...] — one open pull request as gh pr list gives it: opened by the maintainer from
# a branch of this repository into main, ready for review. Set author=, draft=true, cross=true or
# base= to change that. Writes the pull request on stdout; prs collects them.
pr() {
  local n=$1 author=FrankRay78 draft=false cross=false base=main kv; shift
  for kv in "$@"; do
    case $kv in
      author=*) author=${kv#author=} ;; draft=*) draft=${kv#draft=} ;;
      cross=*) cross=${kv#cross=} ;; base=*) base=${kv#base=} ;;
    esac
  done
  jq -cn --argjson n "$n" --arg h "$(sha "$n")" --arg a "$author" --argjson d "$draft" --argjson x "$cross" --arg b "$base" \
    '{number: $n, headRefOid: $h, baseRefName: $b, isDraft: $d, isCrossRepository: $x, author: {login: $a}}'
}
prs() { jq -s . > "$STUB_DIR/prs.json"; }
# behind <n> <commits> — how far pull request <n>'s head is behind main.
behind() { printf '{"ahead_by":5,"behind_by":%s}\n' "$2" > "$STUB_DIR/compare-$(sha "$1")"; }
comments() { printf '%s' "$2" > "$STUB_DIR/comments-$1.json"; }
# comment <body> <login> <created_at> — one comment, as the comments API gives it.
comment() { jq -cn --arg b "$(printf "$1")" --arg u "$2" --arg t "$3" '{user: {login: $u}, body: $b, created_at: $t}'; }
# gave_up <n> [login] [created_at] — a give-up comment naming pull request <n>'s head.
gave_up() { comment "<!-- gaffer-refresh-failed head=$(sha "$1") -->\nThe refresh could not bring this branch up to date." "${2:-github-actions[bot]}" "${3:-2027-01-01T00:00:00Z}"; }
touched() { grep -qF "$1" "$STUB_DIR/gh-log"; }

echo "Which pull requests are refreshed:"
fresh
{ pr 10; pr 11 draft=true; pr 12 cross=true; pr 13 author=someone-else; pr 14 base=release; pr 15; pr 16; } | prs
for n in 10 11 12 13 14 15 16; do behind "$n" 3; comments "$n" '[]'; done
behind 16 0
run
ok "prints the open, ready pull requests the maintainer opened from this repository that are behind main" '[ "$RC" = 0 ] && [ "$OUTPUT" = "[10,15]" ]'
ok "never looks into a draft, a fork's, someone else's or one into another branch" '! touched "$(sha 11)" && ! touched "$(sha 12)" && ! touched "$(sha 13)" && ! touched "$(sha 14)" && ! touched "issues/11/" && ! touched "issues/12/" && ! touched "issues/13/" && ! touched "issues/14/"'
ok "leaves out one already level with main, without reading its comments" '! echo "$OUTPUT" | grep -q 16 && ! touched "issues/16/"'
ok "asks only for the open pull requests into main" 'grep -F "pr|list|" "$STUB_DIR/gh-log" | grep -qF -- "--state|open|" && grep -F "pr|list|" "$STUB_DIR/gh-log" | grep -qF -- "--base|main|"'

echo "Nothing to refresh:"
fresh
{ pr 20 draft=true; pr 21; } | prs
behind 21 0; comments 21 '[]'
run
ok "prints an empty list, not nothing" '[ "$RC" = 0 ] && [ "$OUTPUT" = "[]" ]'
fresh
echo '[]' > "$STUB_DIR/prs.json"
run
ok "prints an empty list when no pull request is open" '[ "$RC" = 0 ] && [ "$OUTPUT" = "[]" ]'

echo "A pull request the refresh gave up on:"
fresh
{ pr 30; pr 31; pr 32; pr 33; pr 34; } | prs
for n in 30 31 32 33 34; do behind "$n" 2; done
comments 30 "[$(gave_up 30)]"
comments 31 "[$(gave_up 99)]"
comments 32 "[$(gave_up 32 stranger)]"
comments 33 "[$(gave_up 33 'github-actions[bot]' 2027-01-01T00:00:00Z),$(comment "<!-- gaffer-refresh-failed head=$(sha 98) -->\nA later give-up, on another head." 'github-actions[bot]' 2027-01-02T00:00:00Z)]"
comments 34 "[$(comment "A note that quotes <!-- gaffer-refresh-failed head=$(sha 34) --> mid-sentence." 'github-actions[bot]' 2027-01-01T00:00:00Z)]"
run
ok "skips one whose head is the one its latest give-up comment names" '! echo "$OUTPUT" | jq -e "index(30)" >/dev/null'
ok "refreshes it again once its head is not the one the comment names" 'echo "$OUTPUT" | jq -e "index(31)" >/dev/null'
ok "ignores a give-up marker written by anyone but the workflow's own account" 'echo "$OUTPUT" | jq -e "index(32)" >/dev/null'
ok "reads the latest give-up comment, not an older one that names the current head" 'echo "$OUTPUT" | jq -e "index(33)" >/dev/null'
ok "reads the marker only where it opens the comment" 'echo "$OUTPUT" | jq -e "index(34)" >/dev/null'
ok "prints the numbers in order" '[ "$OUTPUT" = "[31,32,33,34]" ]'

echo "A failing call:"
fresh
{ pr 40; } | prs
behind 40 1; comments 40 '[]'
touch "$STUB_DIR/gh-fail"
run
ok "fails, printing no list" '[ "$RC" != 0 ] && [ -z "$OUTPUT" ] && [ -s "$STUB_DIR/stderr" ]'
fresh
{ pr 41; } | prs
comments 41 '[]'
run
ok "fails, printing no list, when how far a head is behind cannot be read" '[ "$RC" != 0 ] && [ -z "$OUTPUT" ]'

fresh
{ pr 42; } | prs
behind 42 1; comments 42 '[]'; touch "$STUB_DIR/gh-fail-comments"
run
ok "fails, printing no list, when a pull request's comments cannot be read, rather than refreshing it unchecked" '[ "$RC" != 0 ] && [ -z "$OUTPUT" ]'

echo "Without a repository:"
fresh
OUTPUT="$(env -u GH_REPO PATH="$SB/bin:$PATH" bash "$SCRIPT" 2>&1)"; RC=$?
ok "is refused, reading nothing" '[ "$RC" != 0 ] && grep -qF GH_REPO <<<"$OUTPUT" && [ ! -s "$STUB_DIR/gh-log" ]'

echo
echo "RESULT: $pass passed, $fail failed"
# Declared exactly, never as a floor: a deleted block or an emptied loop list lowers the count with
# no failure to show for it (CONVENTIONS.md, Testing). Change it together with the cases.
declared=16
[ "$((pass + fail))" -eq "$declared" ] || { echo "FAIL: declared $declared cases, ran $((pass + fail))" >&2; exit 1; }
[ "$fail" = 0 ]
