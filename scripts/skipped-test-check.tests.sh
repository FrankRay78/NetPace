#!/usr/bin/env bash
#
# skipped-test-check.tests.sh — standalone matrix for skipped-test-check.sh.
#
# The check greps a project root's src/, so every case builds a throwaway root and runs the real,
# unmodified script on it. No fixture ever touches the repo's own src/.
#
# A case must fail when the check breaks. Exit 1 (found) and exit 2 (could not scan) are asserted
# apart, and each with its message, so a script stubbed to a bare `exit 1` or `exit 2` does not
# pass, and nor does real detection turning into a spurious failure to scan.
#
# Exits non-zero on any failure. Run after any edit to the check.
#
#   Usage:  bash scripts/skipped-test-check.tests.sh

set -uo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
CHECK="$HERE/skipped-test-check.sh"

# One parent-scoped root holds every sandbox, so cleanup cannot be defeated by subshells (a
# `TMPDIRS+=(…)` inside `$(sandbox …)` mutates a subshell's copy and leaks every fixture).
# u+rwX first: the scan-error case deliberately leaves an unreadable file behind.
ROOT="$(mktemp -d)"
cleanup() { chmod -R u+rwX "$ROOT" 2>/dev/null; rm -rf "$ROOT"; }
trap cleanup EXIT

pass=0; fail=0
ok() { if eval "$2"; then echo "  ok   $1"; pass=$((pass+1)); else echo "  FAIL $1 -- rc=$RC out:[$(printf '%s' "$OUTPUT" | head -2)]"; fail=$((fail+1)); fi; }

# sandbox CONTENT [RELPATH] — build a throwaway project root whose src/ holds CONTENT; echo it.
# Returns empty on any setup failure; run_check turns that into a loud FAIL.
sandbox() {
  local t rel; t="$(mktemp -d -p "$ROOT")" || return 1
  rel="${2:-src/Sample.Tests/SampleTests.cs}"
  mkdir -p "$t/$(dirname "$rel")" || return 1
  printf '%s\n' "$1" > "$t/$rel" || return 1
  [ -s "$t/$rel" ] || return 1   # a partially-failed setup (ENOSPC/quota) must not read as clean
  printf '%s' "$t"
}

# empty_sandbox — a project root with NO src/ tree.
empty_sandbox() { mktemp -d -p "$ROOT"; }

# run_check SANDBOX — run the check on that project root.
run_check() {
  [ -n "$1" ] && [ -d "$1" ] || { OUTPUT="SANDBOX SETUP FAILED"; RC=99; return; }
  OUTPUT="$(bash "$CHECK" "$1" 2>&1)"; RC=$?
}

clean()       { [ "$RC" = "0" ]; }
names()       { printf '%s' "$OUTPUT" | grep -qF -- "$1"; }
found()       { [ "$RC" = "1" ] && names 'Banned skipped-test constructs found'; }
not_scanned() { [ "$RC" = "2" ] && names 'failing closed'; }

CLEAN='public class SampleTests { [Fact] public void Works() { Assert.True(true); } }'
DIRTY='class T { void M(){ Skip.If(x); } }'

echo "The skip family — each must be found:"
run_check "$(sandbox 'class T { void M(){ Skip.If(cond, "why"); } }')";        ok "Skip.If"           'found'
# `If` is a prefix of `IfNot` in the regex, so this asserts the OUTCOME; it cannot isolate the
# IfNot alternative (removing it from BANNED_RE leaves this green — by design, not by oversight).
run_check "$(sandbox 'class T { void M(){ Skip.IfNot(cond, "why"); } }')";     ok "Skip.IfNot (via the If prefix)" 'found'
run_check "$(sandbox 'class T { void M(){ Skip.Always("why"); } }')";          ok "Skip.Always"       'found'
run_check "$(sandbox 'class T { void M(){ Skip.Unless(cond, "why"); } }')";    ok "Skip.Unless"       'found'
run_check "$(sandbox 'class T { void M(){ Assert.Skip("why"); } }')";          ok "Assert.Skip"       'found'
run_check "$(sandbox 'class T { [SkippableFact] void M(){} }')";               ok "[SkippableFact]"   'found'
run_check "$(sandbox 'class T { [SkippableTheory] void M(){} }')";             ok "[SkippableTheory]" 'found'
run_check "$(sandbox 'class T { [Fact(Skip = "not ready")] void M(){} }')";    ok "[Fact(Skip=\"str\")]"  'found'
run_check "$(sandbox 'class T { [Theory(Skip="s")] void M(){} }')";            ok "[Theory(Skip=\"s\")] no-space" 'found'
run_check "$(sandbox 'class T { [Fact(Skip = GateReason)] void M(){} }')";     ok "[Fact(Skip=identifier)]" 'found'
run_check "$(sandbox 'class T { void M(){ throw new SkipException("x"); } }')"; ok "SkipException"    'found'
# xUnit v3's conditional-skip properties, which the repo's xunit v3 test projects accept.
run_check "$(sandbox 'class T { [Fact(SkipUnless = nameof(StackIsUp))] void M(){} }')"; ok "[Fact(SkipUnless=…)] (xUnit v3)" 'found'
run_check "$(sandbox 'class T { [Fact(SkipWhen = nameof(IsCi))] void M(){} }')";       ok "[Fact(SkipWhen=…)] (xUnit v3)"   'found'
run_check "$(sandbox 'class T { void M(){ Assert.Skip("why"); } }')"
ok "the offending file, line number and text are named" 'names "src/Sample.Tests/SampleTests.cs:1:" && names "Assert.Skip(\"why\")"'
_sb="$(sandbox $'class A { void M(){ Skip.If(x); } }\nclass B { void M(){ Assert.Skip("y"); } }')"; printf '%s\n' "$DIRTY" > "$_sb/src/Sample.Tests/Other.cs"
run_check "$_sb"
ok "every offending line is named" 'found && names "SampleTests.cs:1:" && names "SampleTests.cs:2:" && names "Other.cs:1:"'
run_check "$(sandbox $'class T { void M(){ Assert.Skip("caf\xe9"); } }')"
ok "a line that is not valid UTF-8 is named" 'found && names "SampleTests.cs:1:"'

echo ""
echo "Exclusion by PATH, not by line content:"
# Filtering grep's output would test the whole `path:lineno:content` line, so a construct whose
# SOURCE TEXT names /bin/ or /obj/ would filter itself out — and a dependency-probe skip naming an
# absolute path is the likeliest real skip there is.
run_check "$(sandbox 'class T { void M(){ Skip.If(!File.Exists("/bin/bash"), "no bash"); } }')"; ok "Skip.If with \"/bin/…\" in the string" 'found'
run_check "$(sandbox 'class T { void M(){ Assert.Skip("see /obj/notes"); } }')";                 ok "Assert.Skip with \"/obj/…\" in the string" 'found'
run_check "$(sandbox "$DIRTY" 'src/Sample.Tests/bin/Debug/G.cs')";   ok "real bin/ dir excluded" 'clean'
run_check "$(sandbox "$DIRTY" 'src/Sample.Tests/obj/Debug/G.cs')";   ok "real obj/ dir excluded" 'clean'
run_check "$(sandbox "$DIRTY" 'src/robin/objects/T.cs')";            ok "'robin'/'objects' NOT over-excluded" 'found'

echo ""
echo "Clean tree — must pass:"
run_check "$(sandbox "$CLEAN")";                                               ok "ordinary test file" 'clean'
run_check "$(sandbox 'class T { void M(){ var p = list.Skip(2).Take(3); } }')"; ok "LINQ .Skip(2) (no '=')" 'clean'
# Differs from a banned construct ONLY by case, so it fails if the scan ever loses -E for -iE.
run_check "$(sandbox 'class T { void M(){ assert.skip("x"); } }')";            ok "lowercase assert.skip (regex is case-sensitive)" 'clean'
run_check "$(sandbox 'Do not use Assert.Skip in tests.' 'src/Sample.Tests/README.md')"; ok "banned construct in a .md (only .cs is scanned)" 'clean'

echo ""
echo "Fail closed — a tree that cannot be scanned must never read as clean:"
run_check "$(empty_sandbox)";   ok "no src/ tree → 2" 'not_scanned'
# NOTE: these two cases require a non-root runner; root reads through mode 000 and they will fail.
# That is deliberate — conditioning a test on the environment is the skip pattern the check bans.
_sb="$(sandbox "$CLEAN")"; printf 'class L {}\n' > "$_sb/src/Sample.Tests/Locked.cs"; chmod 000 "$_sb/src/Sample.Tests/Locked.cs"
run_check "$_sb";               ok "unreadable file → 2" 'not_scanned'
ok "…and the message names the offending path" 'names "Locked.cs"'
# A PATH holding the check's other tools but no grep.
MINBIN="$(mktemp -d -p "$ROOT")"
for b in bash dirname; do ln -s "$(env -i bash -c "command -v $b")" "$MINBIN/$b"; done
_sb="$(sandbox "$DIRTY")"
OUTPUT="$(env PATH="$MINBIN" bash "$CHECK" "$_sb" 2>&1)"; RC=$?
ok "no grep → 2" 'not_scanned'

echo ""
echo "Root resolution — with no argument, the tree scanned is the one the script sits in:"
# CI passes no argument. CLAUDE_PROJECT_DIR points elsewhere in each case, so the case fails if
# the environment can redirect the scan.
own_root() {
  local t; t="$(sandbox "$1")" || return 1
  mkdir -p "$t/scripts" && cp "$CHECK" "$t/scripts/" || return 1
  printf '%s' "$t"
}
run_own() {
  [ -n "$1" ] && [ -d "$1" ] || { OUTPUT="SANDBOX SETUP FAILED"; RC=99; return; }
  OUTPUT="$(cd "$ROOT" && env CLAUDE_PROJECT_DIR="$2" bash "$1/scripts/skipped-test-check.sh" 2>&1)"; RC=$?
}
run_own "$(own_root "$DIRTY")" "$(sandbox "$CLEAN")"; ok "its own dirty tree is found"      'found'
run_own "$(own_root "$CLEAN")" "$(sandbox "$DIRTY")"; ok "another dirty tree is not scanned" 'clean'

echo ""
echo "KNOWN OVER-BLOCKS — deliberate, pinned so a future 'tighten this' sees the trade:"
# BANNED_RE carries a bare `Skip…=` to catch [Fact(Skip = GateReason)], where the reason is an
# identifier. That breadth also matches ordinary C# assigning to something named Skip. Over-blocking
# is the safe failure — loud, and fixed by a rename — where a false pass is silent non-coverage.
run_check "$(sandbox 'class T { void M(){ var q = new Page { Skip = 10, Take = 5 }; } }')"
ok "pagination initializer { Skip = 10 }" 'found'
run_check "$(sandbox 'class T { void M(){ int Skip = 0; } }')"
ok "local variable named Skip"            'found'

echo ""
echo "----------------------------------------"
echo "passed: $pass   failed: $fail"
# Exact, never a floor: change it together with the cases (CONVENTIONS.md, Testing).
declared=33
[ "$((pass + fail))" -eq "$declared" ] || { echo "FAIL: declared $declared cases, ran $((pass + fail))" >&2; exit 1; }
[ "$fail" -eq 0 ] || exit 1
