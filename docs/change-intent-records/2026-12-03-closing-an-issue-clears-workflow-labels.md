# Closing an issue clears its workflow labels

**Intent:** Keep the chain's labels on open issues only, however an issue came to be closed.

**Behaviour:** Specified by [issue #605](https://github.com/FrankRay78/NetPace/issues/605) and its confirmed decisions, which hold the choice of one trigger and of the closed check in the script.

**Supersedes:** [`2026-10-18-merge-clears-issue-workflow-labels`](2026-10-18-merge-clears-issue-workflow-labels.md): its merge-only scope, its merged check, and its trigger decision with the accepted fork and stale-branch gaps. Its failed-write decision still holds, a close having already happened just as a merge had.

**Constraints:** GitHub starts no run for a close made with a workflow's own `GITHUB_TOKEN`.

**Date:** 2026-12-03
