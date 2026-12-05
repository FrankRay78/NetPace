# The Local Address Field Says It Is Local

**Intent:** Stop the CSV column and JSON field holding the machine's local address being read as the public one, by naming it `LocalIPAddress` before 1.0 freezes field names.

**Behaviour:** See [issue #643](https://github.com/FrankRay78/NetPace/issues/643), which holds the reasoning in its confirmed decisions.

**Constraints:** `LocalIPAddress` is an interface contract. It never holds a loopback address, and stays empty where the machine has no other. Reporting a public address would need a field of its own.

**Decisions:**

- Rename the field, not only document it. Rejected: keeping `IPAddress`, which reads as speedtest-cli's `IP Address` column, a public address.
- Skip loopback in the same change. Rejected: a pure rename with a separate bug, which would have left `LocalIPAddress` free to hold an address that identifies no machine.

**Date:** 2026-12-05
