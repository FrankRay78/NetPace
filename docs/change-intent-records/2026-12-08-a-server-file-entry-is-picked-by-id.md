# A Server File Entry Is Picked By ID

**Intent:** Let a user pin one server from their own list and see in the log which it was, which matters most for LibreSpeed, where a file is the only list.

**Behaviour:** See issue #655 and its confirmed decisions.

**Supersedes:** [2026-12-04-a-server-is-named-by-id](2026-12-04-a-server-is-named-by-id.md): a file entry's ID is no longer only a label, since `--server-id` resolves it, and it is no longer for Ookla entries alone.

**Constraints:** A file ID takes the same range as `--server-id`, 1 or more, so every ID a file accepts can be named.

**Decisions:**

- Entries may share an ID, and the first wins. Rejected: refusing the file, because users number their servers as they wish and such files already run.
- Rejected: screening the entries that share an ID as a group. `--server-id` names one server and skips screening.
- Rejected: a lookup in `NetPace.Core`. The file is a CLI feature, and a library consumer can already pick by `IServer.Id`.

**Date:** 2026-12-08
