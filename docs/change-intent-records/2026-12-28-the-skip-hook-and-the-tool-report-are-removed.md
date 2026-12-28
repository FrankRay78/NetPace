# The Skipped-Test Hook And The Tool Report Are Removed

**Intent:** Stop maintaining harness pieces that are barely used or repeat a check made elsewhere.

**Behaviour:** See [issue #714](https://github.com/FrankRay78/NetPace/issues/714).

**Constraints:** The ban on skipped tests stands.

**Decisions:**

- Remove the commit hook. Rejected: keeping it. The required `build` check makes the same scan however the commit was made, so a skip is now found on the pull request rather than at the commit.
- Move the scan to `scripts/`. Rejected: leaving it under `.claude/hooks/` once nothing hooks it.
- Remove the tool report and its installer. Rejected: keeping them. `claude plugin` and `rtk gain` cover what is still wanted.
- Keep the follow-up review workflow, though it is rarely used. Rejected: running each round by hand. A round judges fixes and replies, so it should run isolated from the session that wrote them, as the first review does, and a round run by hand ships no record. The cost accepted is a CI agent that reads review-thread replies, which anyone can post; it runs only when the maintainer adds the label.

**Supersedes:** [Asking context-mode for its own counters](2026-09-05-context-mode-counter-source.md) — the whole record.

**Date:** 2026-12-28
