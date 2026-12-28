# CSV Columns Keep Their Positions

**Intent:** Say what 1.0.0 promises a script about CSV columns.

**Behaviour:** See issue #716. Built-in columns keep their names and positions until a major version. A minor version may add one only after the last built-in column, before any `--custom-field` columns.

**Constraints:** Semantic versioning is the whole compatibility promise: no separate policy and no deprecation period.

**Decisions:**

- Positions are promised as well as names. An inserted column would make a script that reads by position record the wrong figure without failing, and `--no-csv-header` output has no names to read by. Rejected: promising names alone, which would let a new figure [sit beside the measurement it belongs to](2026-11-09-latency-figures-sit-beside-the-measurement.md) in a minor version.
- A new column goes before the custom columns, which move along but keep their position from the end of the row. Rejected: adding it after them, where its own position would depend on how many custom fields a run was given.

**Supersedes:** [The Command Line 1.0 Freezes](2026-12-16-the-command-line-1-0-freezes.md) — its frozen CSV columns stay frozen by name and position, but new ones may be added after them.

**Date:** 2026-12-28
