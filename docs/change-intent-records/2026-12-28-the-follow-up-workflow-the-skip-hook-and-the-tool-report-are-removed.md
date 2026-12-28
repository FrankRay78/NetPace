# The Follow-up Workflow, The Skipped-Test Hook And The Tool Report Are Removed

**Intent:** Stop maintaining harness pieces that are barely used or repeat a check made elsewhere.

**Behaviour:** See [issue #714](https://github.com/FrankRay78/NetPace/issues/714).

**Constraints:** The first CI review keeps its sandbox and permission limits, and the ban on skipped tests stands.

**Decisions:**

- Remove the follow-up workflow. Rejected: keeping it. It was rarely used, and it was the one CI agent that read review-thread replies, which anyone can post. Nothing here ships the record of a round run by hand.
- Remove the commit hook. Rejected: keeping it. The required `build` check makes the same scan however the commit was made, so a skip is now found on the pull request rather than at the commit.
- Move the scan to `scripts/`. Rejected: leaving it under `.claude/hooks/` once nothing hooks it.
- Remove the tool report and its installer. Rejected: keeping them. `claude plugin` and `rtk gain` cover what is still wanted.
- Keep `review-pr.yml`'s concurrency group, without `queue: max`. Rejected: removing the group too, since its post check counts reviews and a second run's would pass for the first's.

**Supersedes:** [Review rounds record what they cost](2026-10-28-review-rounds-record-what-they-cost.md) — the `review-followup` label, the shared concurrency group and the workflow's cap check. [Asking context-mode for its own counters](2026-09-05-context-mode-counter-source.md) — the whole record.

**Date:** 2026-12-28
