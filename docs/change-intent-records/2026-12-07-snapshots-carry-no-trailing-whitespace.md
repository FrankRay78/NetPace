# Snapshots Carry No Trailing Whitespace

**Intent:** Let a console snapshot be resolved or written with an ordinary text edit, so a refresh agent, or a person whose editor strips trailing whitespace, can carry a help-screen conflict to a green suite.

**Behaviour:** See [issue #656](https://github.com/FrankRay78/NetPace/issues/656), which holds the reasoning.

**Constraints:** Every line of the output under test is trimmed at its end before comparison. The committed snapshot is not, so padding added back to one fails its test.

**Decisions:**

- Trim the output, not widen the refresh agent's permissions. Rejected: letting it rename `.received.txt` to `.verified.txt`, because a Bash rule matches the command's start and cannot limit where `mv` writes.
- Trim every console snapshot. Rejected: trimming only help screens and tables, a setting per test against a trailing space no script format has ever emitted. A trailing space added to CSV, JSON, minimal or simple output would no longer fail a snapshot test.

**Date:** 2026-12-07
