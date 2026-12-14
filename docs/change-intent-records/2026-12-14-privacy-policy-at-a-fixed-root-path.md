# A privacy policy at a fixed root path

**Intent:** Meet winget policy 1.5.1 so the first winget submission can merge (#674).

**Behaviour:** [`PRIVACY.md`](../../PRIVACY.md); the `PrivacyUrl` and its contract are in `docs/RELEASING.md`, *winget package*.

**Constraints:**
- The published manifest links `blob/main/PRIVACY.md`, and `wingetcreate update` carries that link into every release, so the path cannot move without breaking it.
- Speed test traffic is plain HTTP. The policy must not claim NetPace transmits personal information, which would bring in policy 1.5.4 (secure transmission).

**Decisions:**
- **Comply, not argue.** 1.5.1 says "should", but it covers a product that *accesses* personal information, and the hostname read qualifies.
- **Keep the hostname and local IP in CSV and JSON.** Dropping them would not remove the obligation, since the moderator also cited the connections to external servers, and they label rows when logs from several machines are combined.
- **Root, not `docs/`.** A policy sits beside `LICENSE` by convention, and `docs/` holds project internals.

**Date:** 2026-12-14
