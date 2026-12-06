#!/usr/bin/env bash
#
# refresh-guard.sh — before a refresh's resolution is pushed, say whether it changes a workflow
# file. Used by .github/workflows/refresh-pr.yml's push job, which holds a credential that can write
# workflow files and so must never push a workflow file an agent wrote.
#
# Only the resolution's own changes count, not what main brought in. A branch's merge with main
# changes a workflow file whenever main has changed one since, and that is main's change, which the
# credential has to be able to push. The resolution is every file git's own merge of the same two
# commits leaves conflicted, whatever the refresh's merge commit now holds there, and anything else in
# that commit which differs from git's merge, as a forged result would. gaffer's refresh-pr.sh push
# refuses the latter itself, but this guard does not rely on it.
#
# The agent that makes the resolution cannot edit .github/workflows (refresh-pr.yml gives it no
# permission to), so a conflicted workflow file normally comes back unresolved and nothing is
# pushed. This is the check that holds when the result is not trustworthy.
#
#   Usage:  refresh-guard.sh <dir>     run in a checkout holding the starting head and an up-to-date
#                                      origin/main; <dir> is what refresh-pr.sh merge left: refresh.json
#                                      and refresh.bundle
#   Output: one line per workflow file the resolution changes. A name with anything beyond letters,
#           digits and `._/-` is not echoed, because the name comes from the pull request.
#   Exit:   0 let through (nothing printed); 1 refused (the files, printed); 2 not decidable, which
#           is not let through
#
# Prerequisites: git 2.43 or later, jq. Tests: scripts/refresh-guard.tests.sh.

set -uo pipefail

WORKFLOWS='.github/workflows/'

fail() { echo "refresh-guard: $*" >&2; exit 2; }

[ $# -eq 1 ] || { echo "usage: refresh-guard.sh <dir>" >&2; exit 2; }
dir=$(cd "$1" 2>/dev/null && pwd) || fail "$1 is not a directory."
file="$dir/refresh.json"
[ -f "$file" ] || fail "$dir holds no refresh result."
jq -e '.schema == 1' "$file" >/dev/null 2>&1 || fail "$file is not a refresh result."

# gaffer's push treats `updated` as it does `resolved`, so the claimed label cannot excuse either.
outcome=$(jq -r '.outcome | strings' "$file")
case $outcome in
  current|unresolved) exit 0 ;;
  updated|resolved) ;;
  *) fail "$file names no known outcome." ;;
esac

head=$(jq -r '.head | strings' "$file")
[[ $head =~ ^([0-9a-f]{40}|[0-9a-f]{64})$ ]] || fail "$file names no starting head."
[ -f "$dir/refresh.bundle" ] || fail "$dir holds no merge commit to check."

tmp=$(mktemp -d) || fail "mktemp failed."
trap 'rm -rf "$tmp"' EXIT

git fetch -q "$dir/refresh.bundle" HEAD 2>"$tmp/fetch" || fail "the merge commit could not be read: $(tr -s '[:space:]' ' ' <"$tmp/fetch")"
commit=$(git rev-parse --verify -q 'FETCH_HEAD^{commit}') || fail "the merge commit could not be read."
parents=$(git rev-list --parents -n 1 "$commit") || fail "git could not read the merge commit."
read -r -a words <<<"$parents"
[ "${#words[@]}" = 3 ] && [ "${words[1]}" = "$head" ] \
  || fail "the result is not one merge commit of the starting head."
second=${words[2]}
git merge-base --is-ancestor "$second" origin/main \
  || fail "the merge's second parent is not a commit of main."

# The same repeat of the merge gaffer's refresh-pr.sh makes, with the branch's own attributes.
GIT_ATTR_SOURCE=$head git -c core.attributesFile=/dev/null merge-tree --write-tree --name-only \
  --no-messages -z "$head" "$second" >"$tmp/merge-tree" 2>"$tmp/merge-tree.err"
rc=$?
[ "$rc" -le 1 ] || fail "git could not repeat the merge: $(tr -s '[:space:]' ' ' <"$tmp/merge-tree.err")"
# The tree, then the files left conflicted. A modify/delete or binary conflict's file need not differ
# from the tree, which already holds one side of it.
mapfile -d '' merged <"$tmp/merge-tree"
tree=${merged[0]-}
[ -n "$tree" ] || fail "git could not repeat the merge."

git diff-tree -r --no-renames --name-only -z "$tree" "$commit^{tree}" >"$tmp/differing" \
  || fail "git could not compare the result with the repeated merge."
for path in "${merged[@]:1}"; do printf '%s\0' "$path"; done >>"$tmp/differing"
LC_ALL=C sort -zu -o "$tmp/differing" "$tmp/differing" || fail "the file list could not be sorted."

refused=0
while IFS= read -r -d '' path; do
  case $path in
    "$WORKFLOWS"*)
      refused=1
      if [[ $path =~ ^[A-Za-z0-9._/-]+$ ]]; then printf '%s\n' "$path"
      else printf '%s<name not shown>\n' "$WORKFLOWS"; fi ;;
  esac
done <"$tmp/differing"

[ "$refused" = 0 ] || exit 1
exit 0
