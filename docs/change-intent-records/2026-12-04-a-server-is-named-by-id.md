# A Server Is Named By ID

**Intent:** Let a speedtest-cli user keep a pinned server, and let a log say which server each row used.

**Behaviour:** See issue #635 and its confirmed decisions.

**Supersedes:** [2026-11-24-a-server-file-lists-the-candidates](2026-11-24-a-server-file-lists-the-candidates.md) — `--server-id` is back, and an Ookla entry may carry an ID. [2026-11-08-server-option-names-what-it-takes](2026-11-08-server-option-names-what-it-takes.md) — `--server` is no longer registered to name its replacement.

**Constraints:**

- `int? Id` is on the provider-agnostic `IServer`, so every implementer carries it.
- `ServerId` sits ahead of the other server columns, and `selection=` values match option names, because both lock at 1.0.
- A file entry's ID is a label. Nothing resolves it, since users number their servers as they wish.

**Decisions:**

- Rejected: a lookup method on `ISpeedTestService`. Filtering `GetServersAsync` needs no new member on every provider.
- Rejected: resolving the ID before the first test, outside server selection. Inside selection, the lookup keeps the run's time limit, spinner and network-failure handling.

**Date:** 2026-12-04
