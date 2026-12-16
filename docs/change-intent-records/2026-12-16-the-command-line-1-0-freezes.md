# The Command Line 1.0 Freezes

**Intent:** Settle option names and output fields while they can still change without breaking anyone who was promised stability.

**Behaviour:** See issue #672.

**Constraints:** From 1.0.0, option names, CSV columns and JSON fields are frozen. `--test` is outside that promise: it may change or go in any release.

**Decisions:**

- `netpace servers` has no `-f`, so `-f` only ever means `--file`. Rejected: a message naming `--fastest`, as the renamed size options have. There are no real users yet.
- `--test` stays, hidden, in every build. Rejected: removing it or leaving it out of releases, since the maintainer checks released binaries with it.
- `--local-ipaddress` keeps its spelling.
- A pre-1.0 issue or pull request no longer states what it breaks, and review does not ask. Rejected: keeping that duty. Individual breaks are tracked from after the 1.0 launch.

**Date:** 2026-12-16
