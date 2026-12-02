# NetPace runs on gaffer's stage models

**Intent:** Every unattended stage, the CI workflows and gaffer's chain alike, runs on the model and effort gaffer's `defaults/chain.json` gives it, so NetPace writes no model of its own that can drift, as its table and its settings file had (workflows on `opus`, the chain on `claude-opus-5`).

**Behaviour:** [`.gaffer/chain.json`](../../.gaffer/chain.json) has no `stages`. Each Claude workflow runs gaffer's `chain/stage-flags.sh <stage>` from gaffer's `main`, which reads gaffer's row with main's `.gaffer/chain.json` read over it, as the chain does. A `stages` row added there overrides gaffer's for that stage. [`scripts/workflow-models.tests.sh`](../../scripts/workflow-models.tests.sh) fails if a workflow writes a model or effort of its own, runs a lookup from the checkout, or does not pass its lookup on.

**Supersedes:** [`2026-10-29-one-table-for-stage-models`](2026-10-29-one-table-for-stage-models.md): `scripts/stage-models.tsv`, NetPace's own `stage-flags.sh`, and the constraint in [`2026-11-01-netpace-schedules-gaffers-chain`](2026-11-01-netpace-schedules-gaffers-chain.md) that the table still binds the CI workflows. Still standing: runners decide a stage's model and commands their subagents', and main's copy is read. Its rule that a stage with no row fails does not stand: gaffer's row is now the default, and a row claude could not run on still fails before claude starts.

**Decisions:**

- No `stages` rows. Rejected: a row for every stage pinning today's `sonnet` at `high`, the same values as gaffer's, a second copy that would hold NetPace back when gaffer moves. The cost: a change to gaffer's defaults (FrankRay78/gaffer-claude#117) moves NetPace's stages on their next run, with no NetPace pull request.
- The lookup is gaffer's, not NetPace's. Rejected: keeping a NetPace script that reads the JSON, a second copy of the rules the chain already applies to the same file.

**Date:** 2026-12-02
