#!/usr/bin/env bash
#
# skipped-test-check.sh — fails while any skipped-test construct is under src/.
#
# A skipped test reports "green" while checking nothing, so it is silent non-coverage.
# CONVENTIONS.md (Testing, "No skipped tests") states the ban and what to do instead. The `build`
# job in .github/workflows/dotnet.yml runs this on every pull request to main.
#
# It covers the skip FAMILY only (the constructs in BANNED_RE below). The adjacent non-coverage
# patterns, NotImplementedException test stubs and Decision=Pending placeholder traits, are out of
# its scope.
#
# It fails CLOSED: a tree it cannot find or cannot scan is never reported clean.
#
# Exit 0: none found. Exit 1: found, and each line is named. Exit 2: could not scan.
# Tests: scripts/skipped-test-check.tests.sh.
#
#   Usage:  bash scripts/skipped-test-check.sh [project-root]

set -uo pipefail

# The project whose src/ is scanned: the one named, else the one this script sits in.
ROOT="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)}"

# Banned constructs: xUnit runtime skips (Skip.If/IfNot/Always/Unless, Assert.Skip), the
# SkippableFact/Theory family, SkipException, and the attribute-argument family — Skip=,
# plus xUnit v3's conditional SkipUnless=/SkipWhen=. The argument alternative deliberately
# matches a string OR an identifier ([Fact(Skip = GateReason)]), which is why it is a bare
# `Skip…=` rather than something anchored to a quote: breadth here over-blocks (loud, fixable
# by a rename) where narrowness would under-block (silent non-coverage). Note `If` is a prefix of
# `IfNot`, so the IfNot alternative never decides a match; it is kept for readability of intent.
BANNED_RE='Skip\.(If|IfNot|Always|Unless)|Assert\.Skip|Skippable(Fact|Theory)|Skip(Unless|When)?[[:space:]]*=|SkipException'

if [ ! -d "$ROOT/src" ]; then
  echo "skipped-test-check: cannot locate src/ under '$ROOT' — failing closed (exit 2)." >&2
  exit 2
fi

# bin/ and obj/ are excluded by grep during traversal (--exclude-dir), NOT by filtering its
# output afterwards. An output filter tests the whole `path:lineno:content` line, so a banned
# construct whose SOURCE TEXT mentions /bin/ or /obj/ would filter itself out and pass —
# e.g. `Skip.If(!File.Exists("/bin/bash"), …)`, a runtime skip guarding a missing dependency.
hits="$(grep -rnaE --include='*.cs' --exclude-dir=bin --exclude-dir=obj "$BANNED_RE" "$ROOT/src")"
status=$?

# grep: 0 = match, 1 = no match, anything else = error, which it has already described on stderr.
case "$status" in
  0)
    {
      echo "Banned skipped-test constructs found:"
      echo "$hits"
      echo "Fix: see CONVENTIONS.md, Testing, \"No skipped tests\"."
    } >&2
    exit 1
    ;;
  1) exit 0 ;;
  *)
    echo "skipped-test-check: scan of '$ROOT/src' failed — failing closed (exit 2)." >&2
    exit 2
    ;;
esac
