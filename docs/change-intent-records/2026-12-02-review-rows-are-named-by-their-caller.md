# Review Rows Are Named By Their Caller

**Intent:** Show what each pull request's whole automated cycle cost, chain stages and review rounds alike, on one page.

**Behaviour:** See [issue #593](https://github.com/FrankRay78/NetPace/issues/593). The review workflows record rounds with gaffer's `pr-cost-footer.sh`, and `scripts/pr-review-costs.sh` has a column for each chain stage, the first review, the first follow-up, and later follow-ups together.

**Supersedes:** [2026-10-28-review-rounds-record-what-they-cost](2026-10-28-review-rounds-record-what-they-cost.md) — its constraint that only rounds run in GitHub Actions are measurable, and its decisions that the first review's name comes from the rows already written and that both workflows run main's copy of NetPace's own footer script.

**Constraints:**

- A round is recorded only when a workflow hands the script its result. A round run by hand is still unrecorded; this change does not close that gap.
- Only code merged to a trusted `main` runs while a step holds the job's write token: gaffer's, from the read-only clone each workflow already makes, never the PR head's.

**Decisions:**

- Rows are named by their caller: the first review is `PR Review`, and follow-ups are `--series Review`. Counting rows would name the first review after the chain's rows, and numbering follow-ups by the count would shift them.
- Every subtotal and Total cost is the sum of the cells beside it, not the footer's Total, so the table adds up from its own figures. Rejected: reading the footer's Total, which counts rows that have no column.
- The page and CSV restart empty on a fixed date. Rejected: refilling them once by script, because the "only adds rows" rule would otherwise bring every older closed pull request back on its next run.

**Date:** 2026-12-02
