# Run Records Go To The Stats Repository

**Intent:** Keep every run record in one place that can be queried across pull requests, and keep no stats logic in NetPace beyond one setting and the jobs that send records on.

**Behaviour:** See [issue #660](https://github.com/FrankRay78/NetPace/issues/660) and FrankRay78/gaffer-claude#143, whose contract this installs.

**Supersedes:** [2026-12-05-review-costs-are-published-when-a-pr-closes](2026-12-05-review-costs-are-published-when-a-pr-closes.md), keeping records as artifacts and publishing tables into the description; and [2026-11-05-review-costs-live-in-the-codebase](2026-11-05-review-costs-live-in-the-codebase.md), the cost page and its exception to issue numbers living in records.

**Constraints:**

- The two secrets reach only the shipping jobs, which check out and run nothing of the pull request's.
- The `stats` entry reached `main` before this change, so the change's own review rounds shipped.

**Decisions:**

- A close workflow on `pull_request`, as publishing was, accepting that a pull request closed unmerged while it conflicts gets no `Closed` record.
- No import of earlier records: the stats repository starts at the switch, and the history stays in past descriptions and in git.

**Date:** 2026-12-08
