# NetPace runs on gaffer's stage models

**Intent:** Every unattended stage, workflows and chain alike, runs on the model and effort gaffer's `defaults/chain.json` gives it, so NetPace writes no model of its own that can drift, as its table and settings file had.

**Behaviour:** [`.gaffer/chain.json`](../../.gaffer/chain.json) has no `stages`; each workflow runs gaffer's lookup (gaffer's `docs/chain.md` → *Workflow stages*), guarded by [`scripts/workflow-models.tests.sh`](../../scripts/workflow-models.tests.sh).

**Supersedes:** [`2026-10-29-one-table-for-stage-models`](2026-10-29-one-table-for-stage-models.md), and the constraint in [`2026-11-01-netpace-schedules-gaffers-chain`](2026-11-01-netpace-schedules-gaffers-chain.md) that the table binds the workflows. A stage with no row now runs on gaffer's row rather than failing.

**Decisions:**

- No `stages` rows. Rejected: a row per stage pinning gaffer's own values, a second copy that holds NetPace back when gaffer moves. The cost: a change to gaffer's defaults moves NetPace's stages with no NetPace pull request.
- The lookup is gaffer's. Rejected: a NetPace script reading the JSON, a second copy of the chain's rules.

**Date:** 2026-12-02
