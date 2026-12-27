# CSV Columns Are Read By Name

**Intent:** Say what 1.0.0 promises a script about CSV columns.

**Behaviour:** See issue #716. A new column is a minor change, wherever it is placed.

**Constraints:** Semantic versioning is the whole compatibility promise: no separate policy and no deprecation period.

**Decisions:**

- A column keeps its name across minor releases, not its position, so a script that must survive upgrades reads by name. Rejected: promising positions, which would stop a new figure [sitting beside the measurement it belongs to](2026-11-09-latency-figures-sit-beside-the-measurement.md).

**Supersedes:** [The Command Line 1.0 Freezes](2026-12-16-the-command-line-1-0-freezes.md) — its frozen CSV columns are frozen by name, and new ones may appear.

**Date:** 2026-12-27
