#!/usr/bin/env bash
#
# pr-review-costs.tests.sh — standalone test matrix for pr-review-costs.sh.
#
# The script's job is deciding which closed pull requests the page lacks, and what each one's row
# says. All of that is provable from outside with a stub `gh` first
# on PATH and the script's `--page` mode, so nothing reaches GitHub and the committed page is never
# touched. Exits
# non-zero on any failure.
#
# The stub serves closed pull requests from prs.json, and each one's changed files and reviews from
# files-<n>.json and reviews-<n>.json, running the script's own `--jq` filters against them so the
# filter picking out marked reviews is the one under test. Every call is logged, which is how a
# case proves a listed pull request was not fetched again. A gh-fail-files file fails the files call.
#
# What this matrix does not run is the default page path, which would write into the repository;
# a real run, read in the diff, is its check.
#
#   Usage:  scripts/pr-review-costs.tests.sh

set -uo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SCRIPT="$HERE/pr-review-costs.sh"

SB="$(mktemp -d)"
trap 'rm -rf "$SB"' EXIT

mkdir -p "$SB/bin"
cat > "$SB/bin/gh" <<'STUB'
#!/usr/bin/env bash
{ for a in "$@"; do printf '%s|' "$a"; done; printf '\n'; } >> "$STUB_DIR/gh-log"
args=("$@")
opt() { local i; for ((i = 0; i < ${#args[@]}; i++)); do [ "${args[i]}" = "$1" ] && printf '%s\n' "${args[i+1]}"; done; }
case "$1 $2" in
  "pr list") cat "$STUB_DIR/prs.json" ;;
  "api --paginate")
    n=$(grep -oE 'pulls/[0-9]+' <<<"$3" | cut -d/ -f2)
    case "$3" in
      */files)
        [ -f "$STUB_DIR/gh-fail-files" ] && { echo "gh: HTTP 502: Bad Gateway" >&2; exit 1; }
        jq -r "$(opt --jq)" "$STUB_DIR/files-$n.json" ;;
      */reviews) jq -r "$(opt --jq)" "$STUB_DIR/reviews-$n.json" ;;
    esac ;;
  *) echo "stub gh: unexpected call: $*" >&2; exit 1 ;;
esac
STUB
chmod +x "$SB/bin/gh"

pass=0; fail=0; OUTPUT=; RC=
ok() { if eval "$2"; then echo "  ok   $1"; pass=$((pass+1)); else echo "  FAIL $1 -- rc=$RC output:[$OUTPUT]"; fail=$((fail+1)); fi; }

fresh() { export STUB_DIR="$SB/case"; rm -rf "$STUB_DIR"; mkdir -p "$STUB_DIR"; PAGE="$STUB_DIR/page.md"; }
run() { run_args --page "$PAGE"; }
run_args() { OUTPUT="$(PATH="$SB/bin:$PATH" bash "$SCRIPT" "$@" 2>&1)"; RC=$?; }
# row <n> — the page's row for pull request <n>.
row() { grep -E "^\| \[#$1\]" "$PAGE"; }
# col <n> <k> — the k-th cell (1-based) of pull request <n>'s row, trimmed.
# Escaped pipes in a title are set aside first, so a title is one cell however it reads.
cells_of() { sed 's/\\|/\x01/g' | awk -F'|' -v k="$1" '{ s = $(k + 1); gsub(/^ +| +$/, "", s); gsub(/\x01/, "\\|", s); print s }'; }
col() { row "$1" | cells_of "$2"; }

FOOTER='\n\n<!-- pr-cost-footer -->\n\n---\n\n| Round | Tokens | API cost |\n| --- | --- | --- |'
# pr <n> <closed> <merged-or-null> <footer rows> [title] — one closed pull request, as gh pr list
# gives it, opened by the maintainer from a branch of this repository. PR_CRLF=true gives the
# description CRLF line endings, as GitHub returns one saved in the web UI; PR_INTRO replaces the
# text above the footer; PR_AUTHOR and PR_CROSS=true change who opened it and from where.
pr() {
  local body="${PR_INTRO:-Why}${4:+$FOOTER$4}"
  jq -n --argjson n "$1" --arg c "$2" --argjson m "$3" --arg b "$(printf "$body")" --arg t "${5:-Change $1}" \
    --argjson crlf "${PR_CRLF:-false}" --arg a "${PR_AUTHOR:-FrankRay78}" --argjson x "${PR_CROSS:-false}" \
    '{number: $n, title: $t, url: "https://example.test/pull/\($n)", closedAt: $c, mergedAt: $m,
      author: {login: $a}, isCrossRepository: $x,
      body: (if $crlf then ($b | gsub("\n"; "\r\n")) else $b end)}'
}
prs() { jq -s . > "$STUB_DIR/prs.json"; }
files() { printf '%s' "$2" > "$STUB_DIR/files-$1.json"; }
reviews() { printf '%s' "$2" > "$STUB_DIR/reviews-$1.json"; }
# review <body> [login] — one review, as the reviews API gives it; posted by the review bot unless
# another login is named.
review() { jq -cn --arg b "$(printf "$1")" --arg u "${2:-github-actions[bot]}" '{user: {login: $u}, body: $b}'; }
VERDICT="[$(review 'Summary\nRisk tier: High · Merge with no human review: no\n<!-- review-pr -->')]"
ONE_ROUND='\n| PR Review | 6,432,360 | $5.34 |\n| Total | 6,432,360 | $5.34 |'

echo "A new page:"
fresh
{ pr 10 2027-01-01T10:00:00Z '"2027-01-01T10:00:00Z"' "$ONE_ROUND"
  pr 12 2027-01-03T10:00:00Z '"2027-01-03T10:00:00Z"' "$ONE_ROUND"
  pr 11 2027-01-02T10:00:00Z '"2027-01-02T10:00:00Z"' "$ONE_ROUND"
  pr 9 2026-12-30T10:00:00Z '"2026-12-30T10:00:00Z"' ''; } | prs
for n in 10 11 12; do files $n '[]'; reviews $n "$VERDICT"; done
run
ok "succeeds and names the rows it added" '[ "$RC" = 0 ] && grep -qF "added 3 row(s)" <<<"$OUTPUT" && grep -qF "#10" <<<"$OUTPUT" && grep -qF "#12" <<<"$OUTPUT"'
ok "lists them newest first" '[ "$(grep -oE "^\| \[#[0-9]+" "$PAGE" | tr -d "|[# " | paste -sd,)" = "12,11,10" ]'
ok "leaves out a pull request with no cost footer" '! row 9 >/dev/null && ! grep -q "pulls/9/" "$STUB_DIR/gh-log"'
ok "opens with a note telling agents it is not guidance" '[ "$(head -c 13 "$PAGE")" = "<!-- Agents: " ]'
ok "carries a header row" 'grep -qF "| PR | Title | Closed | Code | Tests | Docs | Risk | No-human merge | Human review | Build | Verify | Raise PR | Pre-review | Chain subtotal | Review | Follow-up 1 | Follow-up 2+ | Review subtotal | Refresh | Total cost | Total tokens |" "$PAGE"'

echo "A second run:"
sed -i 's/| High |/| Low (hand-corrected) |/' "$PAGE"
: > "$STUB_DIR/gh-log"
{ pr 10 2027-01-01T10:00:00Z '"2027-01-01T10:00:00Z"' "$ONE_ROUND"
  pr 12 2027-01-03T10:00:00Z '"2027-01-03T10:00:00Z"' "$ONE_ROUND"
  pr 11 2027-01-02T10:00:00Z '"2027-01-02T10:00:00Z"' "$ONE_ROUND"
  pr 13 2027-01-02T12:00:00Z '"2027-01-02T12:00:00Z"' "$ONE_ROUND"; } | prs
files 13 '[]'; reviews 13 "$VERDICT"
run
ok "adds only the pull request not yet listed" '[ "$RC" = 0 ] && grep -qF "added 1 row(s)" <<<"$OUTPUT" && grep -qE ": #13\.$" <<<"$OUTPUT"'
ok "does not fetch a listed pull request again" '! grep -qE "pulls/(10|11|12)/" "$STUB_DIR/gh-log"'
ok "keeps a hand-corrected row as it was" '[ "$(col 10 7)" = "Low (hand-corrected)" ]'
ok "slots the new row in by its closed date" '[ "$(grep -oE "^\| \[#[0-9]+" "$PAGE" | tr -d "|[# " | paste -sd,)" = "12,13,11,10" ]'
cp "$PAGE" "$STUB_DIR/before.md"; : > "$STUB_DIR/gh-log"
run
ok "a run with nothing new changes nothing" '[ "$RC" = 0 ] && grep -qF "nothing new" <<<"$OUTPUT" && cmp -s "$PAGE" "$STUB_DIR/before.md" && ! grep -q "pulls/" "$STUB_DIR/gh-log"'

echo "Bad arguments:"
fresh
REAL_PAGE="$HERE/../docs/metrics/pr-review-costs.md"
real_sum() { cat "$REAL_PAGE" "${REAL_PAGE%.md}.csv" 2>/dev/null | cksum; }
before=$(real_sum)
run_args --page
ok "--page with no file is refused, touching nothing" '[ "$RC" = 2 ] && grep -qF usage <<<"$OUTPUT" && [ "$(real_sum)" = "$before" ] && [ ! -s "$STUB_DIR/gh-log" ]'
run_args --bogus
ok "an unknown argument is refused, touching nothing" '[ "$RC" = 2 ] && grep -qF usage <<<"$OUTPUT" && [ "$(real_sum)" = "$before" ] && [ ! -s "$STUB_DIR/gh-log" ]'

echo "One pull request's row:"
fresh
pr 20 2027-01-04T09:00:00Z null $'\n| PR Review | 10,508,842 | $10.24 |\n| Review 1 | 3,140,638 | $2.96 |\n| Review 2 | 2,782,760 | $2.67 |\n| Total | 16,432,240 | $15.87 |' "Change | 20" | prs
files 20 '[{"filename":"src/NetPace.Core/A.cs","additions":90,"deletions":40},{"filename":"scripts/x.sh","additions":9,"deletions":2},
  {"filename":"src/NetPace.Core.Tests/ATests.cs","additions":900,"deletions":100},{"filename":"src/NetPace.Console.Tests/Expectations/x.verified.txt","additions":5,"deletions":0},
  {"filename":"scripts/x.tests.sh","additions":50,"deletions":0},{"filename":"docs/a.md","additions":22,"deletions":13}]'
reviews 20 "[$(review 'an author reply, no marker' FrankRay78),$(review '`Risk tier: Medium · Merge with no human review: yes`\n<!-- review-pr -->'),$(review 'Risk tier: High · Merge with no human review: no\n<!-- review-pr -->')]"
run
ok "the number and the title are cells of their own" '[ "$(col 20 1)" = "[#20](https://example.test/pull/20)" ] && [ "$(col 20 2)" = "Change \\| 20 *(not merged)*" ]'
ok "code size is lines added plus deleted for everything not a test or docs" '[ "$(col 20 4)" = "141" ]'
ok "tests count test projects, their snapshots and shell matrices, grouped in thousands" '[ "$(col 20 5)" = "1,055" ]'
ok "docs count Markdown" '[ "$(col 20 6)" = "35" ]'
ok "risk and verdict come from the first marked review, backticks or not" '[ "$(col 20 7)" = Medium ] && [ "$(col 20 8)" = yes ]'
ok "each round lands in its own column" '[ "$(col 20 15)" = "\$10.24" ] && [ "$(col 20 16)" = "\$2.96" ] && [ "$(col 20 17)" = "\$2.67" ]'
ok "the review subtotal and total cost are summed from the cells, tokens in millions are the footer's" '[ "$(col 20 18)" = "\$15.87" ] && [ "$(col 20 20)" = "\$15.87" ] && [ "$(col 20 21)" = "16.4M" ]'
ok "the closed date is the day it closed" '[ "$(col 20 3)" = 2027-01-04 ]'

echo "Whose reviews count:"
fresh
{ pr 21 2027-01-04T09:00:00Z '"2027-01-04T09:00:00Z"' "$ONE_ROUND"
  pr 22 2027-01-04T09:00:00Z '"2027-01-04T09:00:00Z"' "$ONE_ROUND"; } | prs
files 21 '[]'; files 22 '[]'
reviews 21 "[$(review 'Summary, no tier\n<!-- review-pr -->'),$(review 'Risk tier: High · Merge with no human review: no\n<!-- review-pr -->')]"
reviews 22 "[$(review 'Risk tier: Low · Merge with no human review: yes\n<!-- review-pr -->' someone),$(review 'Risk tier: High · Merge with no human review: no\n<!-- review-pr -->')]"
run
ok "a first review with no tier leaves risk and verdict empty, not a later round's" '[ -z "$(col 21 7)" ] && [ -z "$(col 21 8)" ]'
ok "a marked review not posted by the review bot is passed over" '[ "$(col 22 7)" = High ] && [ "$(col 22 8)" = no ]'

echo "Who is listed:"
fresh
FENCED='An example:\n\n```\n<!-- pr-cost-footer -->\n\n---\n\n| Review 1 | 1 | $999.99 |\n```'
{ PR_AUTHOR=someone pr 60 2027-01-04T09:00:00Z '"2027-01-04T09:00:00Z"' "$ONE_ROUND"
  PR_CROSS=true pr 61 2027-01-04T09:00:00Z '"2027-01-04T09:00:00Z"' "$ONE_ROUND"
  PR_INTRO='Quotes `<!-- pr-cost-footer -->` and nothing more' pr 62 2027-01-04T09:00:00Z '"2027-01-04T09:00:00Z"' ''
  PR_INTRO="$FENCED" pr 63 2027-01-04T09:00:00Z '"2027-01-04T09:00:00Z"' "$ONE_ROUND"; } | prs
files 63 '[]'; reviews 63 "$VERDICT"
run
ok "leaves out a pull request someone else opened" '[ "$RC" = 0 ] && ! row 60 >/dev/null && ! grep -q "pulls/60/" "$STUB_DIR/gh-log"'
ok "leaves out a pull request from a fork" '! row 61 >/dev/null && ! grep -q "pulls/61/" "$STUB_DIR/gh-log"'
ok "leaves out a description that only quotes the marker" '! row 62 >/dev/null && ! grep -q "pulls/62/" "$STUB_DIR/gh-log"'
ok "reads the real footer, not an example of one above it" '[ -z "$(col 63 16)" ] && [ "$(col 63 15)" = "\$5.34" ]'

echo "Gaps:"
fresh
{ pr 30 2027-01-04T09:00:00Z '"2027-01-04T09:00:00Z"' $'\n| PR Review | unknown | unknown |\n| Total | unknown | unknown |'
  PR_CRLF=true pr 31 2027-01-03T09:00:00Z '"2027-01-03T09:00:00Z"' "$ONE_ROUND"; } | prs
files 30 '[{"filename":"README.md","additions":1,"deletions":1}]'
reviews 30 '[]'; files 31 '[]'; reviews 31 "$VERDICT"
run
ok "a kind of file not touched is an empty cell" '[ -z "$(col 30 4)" ] && [ -z "$(col 30 5)" ] && [ "$(col 30 6)" = 2 ]'
ok "no marked review leaves risk, verdict and level empty" '[ -z "$(col 30 7)" ] && [ -z "$(col 30 8)" ] && [ -z "$(col 30 9)" ]'
ok "a figure the footer could not report is an empty cell, and so is every sum made from it" '[ -z "$(col 30 15)" ] && [ -z "$(col 30 18)" ] && [ -z "$(col 30 20)" ] && [ -z "$(col 30 21)" ]'
ok "and an empty cell keeps every later cell in its column" '[ "$(row 30 | grep -o "|" | wc -l)" = 22 ]'
ok "a description with CRLF line endings still has its footer read" '[ "$(col 31 15)" = "\$5.34" ] && [ "$(col 31 20)" = "\$5.34" ] && [ "$(col 31 21)" = 6.4M ]'

echo "The totals row:"
fresh
# Listed out of date order, so the order on the page is the script's sort. #51's title carries a
# pipe, a quote and a comma: the pipe is escaped on the page and has to be set aside again by every
# reader of the row, and the quote and comma have to survive the CSV's quoting.
{ pr 52 2027-01-02T09:00:00Z null $'\n| PR Review | 2,000,000 | $1.00 |\n| Review 1 | unknown | unknown |\n| Total | 2,000,000 + unknown | $1.00 + unknown |'
  pr 50 2027-01-04T09:00:00Z '"2027-01-04T09:00:00Z"' $'\n| PR Review | 2,000,000 | $5.34 |\n| Review 1 | 1,000,000 | $1.10 |\n| Total | 3,000,000 | $6.44 |'
  pr 51 2027-01-03T09:00:00Z '"2027-01-03T09:00:00Z"' $'\n| PR Review | 1,500,000 | $1,026.00 |\n| Total | 1,500,000 | $1,026.00 |' 'Say "hi", a | b'; } | prs
files 50 '[{"filename":"a.cs","additions":1000,"deletions":2},{"filename":"x.tests.sh","additions":5,"deletions":0}]'
files 51 '[{"filename":"b.cs","additions":3,"deletions":4}]'
files 52 '[{"filename":"c.md","additions":1,"deletions":1}]'
reviews 50 "$VERDICT"; reviews 51 "[$(review 'Risk tier: Low · Merge with no human review: yes\n<!-- review-pr -->')]"; reviews 52 '[]'
run
TOTAL() { grep -F "| **Total" "$PAGE" | cells_of "$1"; }
ok "sorts newest first, a piped title included, on the page and in the CSV" '[ "$(cut -d, -f1 "${PAGE%.md}.csv" | paste -sd,)" = "PR,50,51,52" ] && [ "$(grep -oE "^\| \[#[0-9]+" "$PAGE" | tr -d "|[# " | paste -sd,)" = "50,51,52" ]'
ok "sits last" '[ "$(tail -1 "$PAGE" | cut -c1-13)" = "| **Total** |" ]'
ok "sums each size column" '[ "$(TOTAL 4)" = "**1,009**" ] && [ "$(TOTAL 5)" = "**5**" ] && [ "$(TOTAL 6)" = "**2**" ]'
ok "leaves title, date, risk, verdict and human-review level empty" '[ "$(TOTAL 1)" = "**Total**" ] && [ -z "$(TOTAL 2)$(TOTAL 3)$(TOTAL 7)$(TOTAL 8)$(TOTAL 9)" ]'
ok "a partial footer total keeps its known part, and an unreported round is empty" '[ "$(col 52 15)" = "\$1.00" ] && [ -z "$(col 52 16)" ] && [ "$(col 52 18)" = "\$1.00" ] && [ "$(col 52 20)" = "\$1.00" ] && [ "$(col 52 21)" = 2.0M ]'
ok "sums each round, reading a cost of \$1,000 or more whole" '[ "$(TOTAL 15)" = "**\$1,032.34**" ] && [ "$(TOTAL 16)" = "**\$1.10**" ] && [ -z "$(TOTAL 17)" ]'
ok "sums the review subtotal, total cost and tokens" '[ "$(TOTAL 18)" = "**\$1,033.44**" ] && [ "$(TOTAL 20)" = "**\$1,033.44**" ] && [ "$(TOTAL 21)" = "**6.5M**" ]'
ok "leaves the chain columns empty when no row has a chain figure" '[ -z "$(TOTAL 10)$(TOTAL 11)$(TOTAL 12)$(TOTAL 13)$(TOTAL 14)" ]'
sed -i 's/| \$1.00 | 2.0M |/| $2.00 | 2.0M |/' "$PAGE"
run
ok "is recomputed from the rows as they stand, once" '[ "$(TOTAL 20)" = "**\$1,034.44**" ] && [ "$(grep -c "| \*\*Total" "$PAGE")" = 1 ]'

echo "Every stage of the cycle:"
fresh
CHAIN=$'\n| Build | 1,000,000 | $3.00 |\n| Verify | 2,000,000 | $1.50 |\n| Raise PR | 500,000 | $0.50 |\n| Pre-review | 250,000 | $0.25 |'
REVIEWS=$'\n| PR Review | 5,000,000 | $5.00 |\n| Review 1 | 1,000,000 | $1.00 |\n| Review 2 | 500,000 | $0.50 |\n| Review 3 | 250,000 | $0.25 |'
# The footer's own Total (99.99) deliberately disagrees with its rows: the page adds up its own cells.
{ pr 100 2027-01-05T09:00:00Z '"2027-01-05T09:00:00Z"' "$CHAIN$REVIEWS"$'\n| Total | 10,500,000 | $99.99 |'
  pr 101 2027-01-04T09:00:00Z '"2027-01-04T09:00:00Z"' $'\n| Build | 1,000,000 | $2.00 |\n| PR Review | 1,000,000 | $2.00 |\n| PR Review | 1,000,000 | $1.00 |\n| Review 1 | 500,000 | $0.50 |\n| Review 1 | 500,000 | $0.25 |\n| Total | 4,000,000 | $5.75 |'
  pr 102 2027-01-03T09:00:00Z '"2027-01-03T09:00:00Z"' $'\n| PR Review | 1,000,000 | $4.00 |\n| Total | 1,000,000 | $4.00 |'
  pr 103 2027-01-02T09:00:00Z '"2027-01-02T09:00:00Z"' $'\n| Verify | unknown | unknown |\n| Pre-review | 1,000,000 | $1.00 |\n| Total | 1,000,000 + unknown | $1.00 + unknown |'; } | prs
for n in 100 101 102 103; do files $n '[]'; reviews $n "$VERDICT"; done
run
# SCENARIO: Page shows every stage
ok "each chain stage's cost lands in its own column, with a chain subtotal" '[ "$(col 100 10)" = "\$3.00" ] && [ "$(col 100 11)" = "\$1.50" ] && [ "$(col 100 12)" = "\$0.50" ] && [ "$(col 100 13)" = "\$0.25" ] && [ "$(col 100 14)" = "\$5.25" ]'
ok "each review round has its column, a later round summed into Follow-up 2+, with a review subtotal" '[ "$(col 100 15)" = "\$5.00" ] && [ "$(col 100 16)" = "\$1.00" ] && [ "$(col 100 17)" = "\$0.75" ] && [ "$(col 100 18)" = "\$6.75" ]'
ok "total cost is the subtotals added, not the footer's Total, and tokens are the footer's" '[ "$(col 100 20)" = "\$12.00" ] && [ "$(col 100 21)" = "10.5M" ]'
ok "rows repeating a name are summed into that name's column" '[ "$(col 101 10)" = "\$2.00" ] && [ "$(col 101 15)" = "\$3.00" ] && [ "$(col 101 16)" = "\$0.75" ] && [ "$(col 101 18)" = "\$3.75" ] && [ "$(col 101 20)" = "\$5.75" ]'
ok "a pull request the chain did not build has empty chain cells, not zeros" '[ -z "$(col 102 10)$(col 102 11)$(col 102 12)$(col 102 13)$(col 102 14)" ] && [ "$(col 102 15)" = "\$4.00" ] && [ "$(col 102 20)" = "\$4.00" ] && [ "$(row 102 | grep -o "|" | wc -l)" = 22 ]'
ok "a stage whose figure is unknown is an empty cell, and the sums keep what is known" '[ -z "$(col 103 11)" ] && [ "$(col 103 13)" = "\$1.00" ] && [ "$(col 103 14)" = "\$1.00" ] && [ -z "$(col 103 18)" ] && [ "$(col 103 20)" = "\$1.00" ]'
ok "the bottom row sums every cost column" '[ "$(TOTAL 10)" = "**\$5.00**" ] && [ "$(TOTAL 11)" = "**\$1.50**" ] && [ "$(TOTAL 12)" = "**\$0.50**" ] && [ "$(TOTAL 13)" = "**\$1.25**" ] && [ "$(TOTAL 14)" = "**\$8.25**" ]'
ok "and the review columns, review subtotal, total cost and tokens" '[ "$(TOTAL 15)" = "**\$12.00**" ] && [ "$(TOTAL 16)" = "**\$1.75**" ] && [ "$(TOTAL 17)" = "**\$0.75**" ] && [ "$(TOTAL 18)" = "**\$14.50**" ] && [ "$(TOTAL 20)" = "**\$22.75**" ] && [ "$(TOTAL 21)" = "**16.5M**" ]'
CSV="${PAGE%.md}.csv"
# csvline <n> — pull request <n>'s CSV line, exactly as written.
csvline() { grep -E "^$1," "$CSV"; }
ok "the CSV holds the same figures under the chain and subtotal columns" '[ "$(head -1 "$CSV")" = "PR,Url,Title,Merged,Closed,CodeLines,TestLines,DocsLines,Risk,NoHumanMerge,HumanReview,BuildCost,VerifyCost,RaisePrCost,PreReviewCost,ChainSubtotalCost,ReviewCost,FollowUp1Cost,FollowUp2Cost,ReviewSubtotalCost,RefreshCost,TotalCost,TotalTokensMillions" ] && [ "$(csvline 100)" = "100,https://example.test/pull/100,\"Change 100\",true,\"2027-01-05\",,,,\"High\",\"no\",\"\",3.00,1.50,0.50,0.25,5.25,5.00,1.00,0.75,6.75,,12.00,10.5" ] && [ "$(csvline 102)" = "102,https://example.test/pull/102,\"Change 102\",true,\"2027-01-03\",,,,\"High\",\"no\",\"\",,,,,,4.00,,,4.00,,4.00,1.0" ]'

echo "Refreshes:"
fresh
# A refresh is a cost row of its own, `Refresh`, which gaffer's record publishes beside the chain's and
# the reviews'. The footer's own Total (9.99) deliberately disagrees with its rows, as above.
{ pr 140 2027-01-05T09:00:00Z '"2027-01-05T09:00:00Z"' $'\n| Build | 1,000,000 | $3.00 |\n| PR Review | 5,000,000 | $5.00 |\n| Refresh | 800,000 | $0.80 |\n| Total | 6,800,000 | $9.99 |'
  pr 141 2027-01-04T09:00:00Z '"2027-01-04T09:00:00Z"' $'\n| PR Review | 1,000,000 | $2.00 |\n| Refresh | 400,000 | $0.40 |\n| Refresh | 600,000 | $0.60 |\n| Total | 2,000,000 | $3.00 |'
  pr 142 2027-01-03T09:00:00Z '"2027-01-03T09:00:00Z"' $'\n| PR Review | 1,000,000 | $2.00 |\n| Total | 1,000,000 | $2.00 |'
  pr 143 2027-01-02T09:00:00Z '"2027-01-02T09:00:00Z"' $'\n| Refresh | unknown | unknown |\n| PR Review | 1,000,000 | $1.00 |\n| Total | 1,000,000 + unknown | $1.00 + unknown |'; } | prs
for n in 140 141 142 143; do files $n '[]'; reviews $n "$VERDICT"; done
run
CSV="${PAGE%.md}.csv"
ok "a refresh's cost lands in its own column" '[ "$(col 140 19)" = "\$0.80" ] && [ "$(col 140 15)" = "\$5.00" ] && [ "$(col 140 10)" = "\$3.00" ]'
ok "a refresh is in neither the chain's subtotal nor the review subtotal" '[ "$(col 140 14)" = "\$3.00" ] && [ "$(col 140 18)" = "\$5.00" ]'
ok "total cost adds the refresh to the chain and review subtotals, and tokens are the footer's" '[ "$(col 140 20)" = "\$8.80" ] && [ "$(col 140 21)" = "6.8M" ]'
ok "refreshes repeated in one footer are summed into the one column" '[ "$(col 141 19)" = "\$1.00" ] && [ "$(col 141 20)" = "\$3.00" ]'
ok "a pull request with no refresh has an empty cell, not zero, and the total is unchanged" '[ -z "$(col 142 19)" ] && [ "$(col 142 20)" = "\$2.00" ]'
ok "a refresh whose figure is unknown is an empty cell, and the total keeps what is known" '[ -z "$(col 143 19)" ] && [ "$(col 143 20)" = "\$1.00" ]'
ok "a row keeps every cell in its column" '[ "$(row 142 | grep -o "|" | wc -l)" = 22 ]'
ok "the bottom row sums the refresh column and the total cost with it" '[ "$(grep -F "| **Total" "$PAGE" | cells_of 19)" = "**\$1.80**" ] && [ "$(grep -F "| **Total" "$PAGE" | cells_of 20)" = "**\$14.80**" ]'
ok "the CSV carries the refresh cost beside the review subtotal" '[ "$(grep -E "^140," "$CSV")" = "140,https://example.test/pull/140,\"Change 140\",true,\"2027-01-05\",,,,\"High\",\"no\",\"\",3.00,,,,3.00,5.00,,,5.00,0.80,8.80,6.8" ]'
ok "the key under the table describes the Refresh column" 'grep -E "^- \*\*Refresh\*\*" "$PAGE" | grep -qF "main"'

echo "Where the page starts:"
fresh
{ pr 110 2026-12-02T23:00:00Z '"2026-12-02T23:00:00Z"' "$ONE_ROUND"
  pr 111 2026-12-03T00:00:00Z '"2026-12-03T00:00:00Z"' "$ONE_ROUND"; } | prs
files 110 '[]'; reviews 110 "$VERDICT"; files 111 '[]'; reviews 111 "$VERDICT"
run
ok "lists a pull request closed on the start date, and none closed before it" '[ "$RC" = 0 ] && row 111 >/dev/null && ! row 110 >/dev/null && ! grep -q "pulls/110/" "$STUB_DIR/gh-log"'

echo "A footer row with no column:"
fresh
pr 120 2027-01-06T09:00:00Z '"2027-01-06T09:00:00Z"' $'\n| PR Review | 1,000,000 | $2.00 |\n| Audit | 1,000,000 | $9.00 |\n| Review 0 | 1,000,000 | $7.00 |\n| Total | 3,000,000 | $18.00 |' | prs
files 120 '[]'; reviews 120 "$VERDICT"
run
ok "a row whose name has no column is left out of the cost sums, and its tokens stay in Total tokens" '[ "$(col 120 15)" = "\$2.00" ] && [ -z "$(col 120 16)" ] && [ -z "$(col 120 17)" ] && [ "$(col 120 18)" = "\$2.00" ] && [ "$(col 120 20)" = "\$2.00" ] && [ "$(col 120 21)" = "3.0M" ]'

echo "The CSV beside the page:"
fresh
{ pr 52 2027-01-02T09:00:00Z null $'\n| PR Review | 2,000,000 | $1.00 |\n| Review 1 | unknown | unknown |\n| Total | 2,000,000 + unknown | $1.00 + unknown |'
  pr 50 2027-01-04T09:00:00Z '"2027-01-04T09:00:00Z"' $'\n| PR Review | 2,000,000 | $5.34 |\n| Review 1 | 1,000,000 | $1.10 |\n| Total | 3,000,000 | $6.44 |'
  pr 51 2027-01-03T09:00:00Z '"2027-01-03T09:00:00Z"' $'\n| PR Review | 1,500,000 | $1,026.00 |\n| Total | 1,500,000 | $1,026.00 |' 'Say "hi", a | b'; } | prs
files 50 '[{"filename":"a.cs","additions":1000,"deletions":2},{"filename":"x.tests.sh","additions":5,"deletions":0}]'
files 51 '[{"filename":"b.cs","additions":3,"deletions":4}]'
files 52 '[{"filename":"c.md","additions":1,"deletions":1}]'
reviews 50 "$VERDICT"; reviews 51 "[$(review 'Risk tier: Low · Merge with no human review: yes\n<!-- review-pr -->')]"; reviews 52 '[]'
run
sed -i 's/| \$1.00 |  | \$1.00 | 2.0M |/| $1.00 |  | $2.00 | 2.0M |/' "$PAGE"
run
# csv <n> <k> — the k-th field of pull request <n>'s CSV line, quotes and all; only for a line whose
# title holds no comma.
csv() { csvline "$1" | cut -d, -f"$2"; }
ok "is linked from the page, above the table" '[ "$(grep -n "(page.csv)" "$PAGE" | cut -d: -f1)" -lt "$(grep -n "^| PR |" "$PAGE" | cut -d: -f1)" ]'
ok "holds a header and one line per row, newest first, with no totals" '[ "$(cut -d, -f1 "$CSV" | paste -sd,)" = "PR,50,51,52" ]'
ok "writes every field of a row in its column" '[ "$(csvline 50)" = "50,https://example.test/pull/50,\"Change 50\",true,\"2027-01-04\",1002,5,,\"High\",\"no\",\"\",,,,,,5.34,1.10,,6.44,,6.44,3.0" ]'
ok "quotes a title, doubling its quotes, with its pipe unescaped" '[ "$(csvline 51 | cut -d, -f1-5)" = "51,https://example.test/pull/51,\"Say \"\"hi\"\", a | b\",true" ]'
ok "reads a hand correction made on the page" '[ "$(csv 52 22)" = 2.00 ]'
ok "keeps the known part of a partial figure, and an unreported round empty" '[ "$(csv 52 17)" = 1.00 ] && [ -z "$(csv 52 18)" ] && [ "$(csv 52 23)" = 2.0 ]'
ok "reads a cost of \$1,000 or more whole" '[ "$(csvline 51 | awk -F, "{ print \$(NF - 6) }")" = 1026.00 ]'
ok "states merged as true or false, with the title bare" '[ "$(csv 50 4)" = true ] && [ "$(csv 52 4)" = false ] && [ "$(csv 52 3)" = "\"Change 52\"" ]'

echo "Text in the CSV:"
fresh
SQ="'"
pr 70 2027-01-04T09:00:00Z '"2027-01-04T09:00:00Z"' "$ONE_ROUND" '=HYPERLINK("x")' | prs
files 70 '[]'; reviews 70 "[$(review 'Risk tier: High, see notes · Merge with no human review: no\n<!-- review-pr -->')]"
run
ok "quotes every text field, so a comma in one moves nothing" '[ "$(csvline 70)" = "70,https://example.test/pull/70,\"$SQ=HYPERLINK(\"\"x\"\")\",true,\"2027-01-04\",,,,\"High, see notes\",\"no\",\"\",,,,,,5.34,,,5.34,,5.34,6.4" ]'
ok "and a field a spreadsheet would read as a formula is opened with a quote mark" '[ "$(csvline 70 | cut -d, -f3 | cut -c1-3)" = "\"$SQ=" ]'

echo "The human-review level:"
fresh
{ pr 80 2027-01-04T09:00:00Z '"2027-01-04T09:00:00Z"' "$ONE_ROUND"
  pr 81 2027-01-03T09:00:00Z '"2027-01-03T09:00:00Z"' "$ONE_ROUND"; } | prs
files 80 '[]'; files 81 '[]'
reviews 80 "[$(review 'Summary\nRisk tier: Medium · Human review: Light\n<!-- review-pr -->')]"
reviews 81 "$VERDICT"
run
# SCENARIO: A new row records the human-review level
ok "a review stating a level fills Human review, and leaves No-human merge empty" '[ "$(col 80 7)" = Medium ] && [ -z "$(col 80 8)" ] && [ "$(col 80 9)" = Light ] && [ "$(col 80 15)" = "\$5.34" ]'
ok "and the CSV carries the same values" '[ "$(csvline 80)" = "80,https://example.test/pull/80,\"Change 80\",true,\"2027-01-04\",,,,\"Medium\",\"\",\"Light\",,,,,,5.34,,,5.34,,5.34,6.4" ]'
# SCENARIO: An older review is still read
ok "a review stating the old verdict fills No-human merge, and leaves Human review empty" '[ "$(col 81 7)" = High ] && [ "$(col 81 8)" = no ] && [ -z "$(col 81 9)" ]'
ok "and the CSV carries the same values" '[ "$(csvline 81 | cut -d, -f9-11)" = "\"High\",\"no\",\"\"" ]'
ok "the key under the table describes both columns" 'grep -E "\*\*No-human merge\*\*" "$PAGE" | grep -qF "**Human review**"'

echo "Rows already on the page:"
fresh
cat > "$PAGE" <<'OLD'
| PR | Title | Closed | Code | Tests | Docs | Risk | No-human merge | Human review | Build | Verify | Raise PR | Pre-review | Chain subtotal | Review | Follow-up 1 | Follow-up 2+ | Review subtotal | Refresh | Total cost | Total tokens |
| --- | --- | --- | ---: | ---: | ---: | --- | --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| [#90](https://example.test/pull/90) | Older change | 2027-01-01 | 12 | 34 | 5 | Medium | yes |  |  |  |  |  |  | $5.00 | $1.00 |  | $6.00 |  | $6.00 | 7.0M |
| [#91](https://example.test/pull/91) | Older unmerged *(not merged)* | 2027-01-02 |  |  | 3 | Low | no |  |  |  |  |  |  | $2.00 |  |  | $2.00 |  | $2.00 | 1.5M |
OLD
OLDROWS=$(grep -E '^\| \[#9[01]\]' "$PAGE")
{ pr 90 2027-01-01T09:00:00Z '"2027-01-01T09:00:00Z"' "$ONE_ROUND"
  pr 91 2027-01-02T09:00:00Z null "$ONE_ROUND"
  pr 92 2027-01-03T09:00:00Z '"2027-01-03T09:00:00Z"' "$ONE_ROUND"; } | prs
files 92 '[]'; reviews 92 "[$(review 'Risk tier: High · Human review: Detailed\n<!-- review-pr -->')]"
run
# SCENARIO: An older row keeps its recorded verdict
ok "rows already listed keep every value they recorded, and their empty Human review cell" '[ "$RC" = 0 ] && [ "$(grep -E "^\| \[#9[01]\]" "$PAGE" | sort)" = "$(sort <<<"$OLDROWS")" ] && [ "$(col 90 8)" = yes ] && [ -z "$(col 90 9)" ]'
ok "and the new row sits beside them" '[ "$(col 92 9)" = Detailed ] && [ "$(grep -oE "^\| \[#[0-9]+" "$PAGE" | tr -d "|[# " | paste -sd,)" = "92,91,90" ]'
ok "the CSV carries those rows the same values" '[ "$(csvline 90)" = "90,https://example.test/pull/90,\"Older change\",true,\"2027-01-01\",12,34,5,\"Medium\",\"yes\",\"\",,,,,,5.00,1.00,,6.00,,6.00,7.0" ] && [ "$(csvline 91 | cut -d, -f4,9-11,17)" = "false,\"Low\",\"no\",\"\",2.00" ]'
ok "and the totals count them" '[ "$(TOTAL 20)" = "**\$13.34**" ]'

echo "A failing call:"
fresh
pr 40 2027-01-04T09:00:00Z '"2027-01-04T09:00:00Z"' "$ONE_ROUND" | prs
reviews 40 "$VERDICT"; touch "$STUB_DIR/gh-fail-files"
printf 'existing page\n' > "$PAGE"
run
ok "fails, naming the pull request" '[ "$RC" != 0 ] && grep -qF "#40" <<<"$OUTPUT"'
ok "and leaves the page as it was" '[ "$(cat "$PAGE")" = "existing page" ]'

echo
echo "$pass passed, $fail failed"
[ "$fail" -eq 0 ]
