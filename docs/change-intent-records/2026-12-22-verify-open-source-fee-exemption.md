# Verify's open source fee exemption

**Intent:** Keep the snapshot library, Verify, updating past version 33 (issue #709). From version 33, Verify fails the build unless it declares the project's [maintenance fee](https://github.com/VerifyTests/Verify/blob/main/docs/maintenance-fee.md) status.

**Behaviour:** The build and suite run as before. Verify logs the exemption as a message, not a warning.

**Constraints:** The exemption is time-bounded, at most 12 months ahead of the build date. From the month after `Verify_SponsorshipExemptionUntil` in `src/Directory.Build.props`, every build fails with `SC021`, an old tag rebuilt included, until the date is moved on. The claim rests on NetPace generating no revenue; if that changes, the declaration must change with it.

**Decisions:** Claim the `OpenSource` exemption, which the maintainer confirmed NetPace qualifies for. Rejected: staying on Verify 31.x, released before the fee's 1 September 2026 cut-off, because it freezes the snapshot library. Rejected: sponsoring, which the terms do not ask of an exempt project. Rejected: opting out, which logs a breach-of-licence warning that the warnings-as-errors build fails on.

**Date:** 2026-12-22
