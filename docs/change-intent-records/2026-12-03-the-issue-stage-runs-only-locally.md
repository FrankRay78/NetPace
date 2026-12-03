# The Issue Stage Runs Only Locally

**Intent:** Retire the CI workflows that reviewed and confirmed issues on a label. Issues are drafted, reviewed and confirmed in the terminal with `/gaffer:graft`, so the workflows added risk and did no work.

**Supersedes:** [`2026-09-07-automated-prespec-review`](2026-09-07-automated-prespec-review.md) — running the issue review in CI.

**Supersedes:** [`2026-09-26-automated-prespec-confirmation`](2026-09-26-automated-prespec-confirmation.md) — confirming an issue in CI.

**Supersedes:** [`2026-11-03-no-workflow-guide-of-its-own`](2026-11-03-no-workflow-guide-of-its-own.md) — that the issue-label states live in the header of the issue review workflow.

**Behaviour:** See [issue #633](https://github.com/FrankRay78/NetPace/issues/633).

**Constraints:** No label on an issue starts an agent in CI. Both workflows ran an agent as the Claude app, over issue text anyone can write, and `ready`, which confirmation applied, queues an unattended build.

**Decisions:**

- Rejected hardening the workflows ([#615](https://github.com/FrankRay78/NetPace/issues/615)): it reduces a risk that removal ends, for a route no longer used.
- Rejected keeping them dormant: a label would still start them.
- Rejected writing the remaining label states into a guide or script header: nobody read the table, and each label's GitHub description says what it means.

**Date:** 2026-12-03
