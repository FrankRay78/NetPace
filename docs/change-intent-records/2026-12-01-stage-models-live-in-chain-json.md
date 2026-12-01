# Stage models live in .gaffer/chain.json

**Intent:** One file says what model and effort every unattended stage runs on, the CI workflows and gaffer's chain alike, so the two can no longer drift apart as the table and the settings file had (workflows on `opus`, the chain on `claude-opus-5`).

**Behaviour:** The `stages` of [`.gaffer/chain.json`](../../.gaffer/chain.json) holds a row for every stage. Each Claude workflow runs gaffer's `chain/stage-flags.sh <stage>`, from gaffer's `main`, which reads main's copy of the file. [`scripts/workflow-models.tests.sh`](../../scripts/workflow-models.tests.sh) fails if a workflow names a stage with no full row, writes a model or effort of its own, or does not pass its lookup on. Every stage is `sonnet` at `high`.

**Supersedes:** [`2026-10-29-one-table-for-stage-models`](2026-10-29-one-table-for-stage-models.md) — `scripts/stage-models.tsv` and NetPace's own `stage-flags.sh`, and the constraint in [`2026-11-01-netpace-schedules-gaffers-chain`](2026-11-01-netpace-schedules-gaffers-chain.md) that the table still binds the CI workflows. Its other decisions stand: runners decide a stage's model and commands their subagents', a stage with no row fails rather than defaults, and main's copy is read.

**Decisions:**

- The lookup is gaffer's, not NetPace's. Rejected: keeping a NetPace script that reads the JSON, a second copy of the rules the chain already applies to the same file.

**Date:** 2026-12-01
