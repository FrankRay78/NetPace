# A Run Connects From A Chosen Local Address

**Intent:** Let a machine with more than one uplink test over the one the user picks.

**Behaviour:** See [issue #636](https://github.com/FrankRay78/NetPace/issues/636), whose confirmed decisions record the option name, the exit codes, the library setting and unbound name lookups.

**Constraints:**

- `SpeedTestSettings.LocalIPAddress` is public API and `--local-ipaddress` is a contract. A provider given the setting builds its own HTTP client, so a supplied one is refused.
- The address is the connection's source only. The host's routing still picks the interface.
- The `LocalIPAddress` field reports the given address as given, loopback included. Its never-loopback rule ([`2026-12-05-the-local-address-says-it-is-local`](2026-12-05-the-local-address-says-it-is-local.md)) holds only when no address is given.

**Decisions:**

- Check the address against the machine's network interfaces. Rejected: a trial bind, which some hosts allow for addresses they do not carry.
- Use a `SocketsHttpHandler` connect callback only when an address is given. Rejected: using it for every run, which would move runs without the option onto new code.
- Both commands share one option instance. Rejected: one each, which silently drops an address typed before `servers`.

**Date:** 2026-12-05
