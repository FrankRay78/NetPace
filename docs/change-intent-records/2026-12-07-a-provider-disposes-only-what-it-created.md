# A Provider Disposes Only What It Created

**Intent:** Let a long-running host release a speed test provider's connections, and settle it before 1.0 freezes the public surface of `NetPace.Core`.

**Behaviour:** See [issue #652](https://github.com/FrankRay78/NetPace/issues/652), whose confirmed decisions record how test doubles dispose and how ownership is tested.

**Constraints:**

- `ISpeedTestService : IDisposable` is public API: every implementation must have a `Dispose`.
- A supplied `HttpClient` belongs to the caller. A provider never disposes it.
- A wrapper such as `FaultySpeedTester` never disposes a service it was handed.

**Decisions:**

- Put disposal on the interface. Rejected: only on the concrete providers, which leaves a consumer holding an `ISpeedTestService` unable to `using` it.
- Offer `IDisposable` only. Rejected: `IAsyncDisposable` as well, since nothing a provider holds needs asynchronous release.
- Test ownership through an internal constructor that takes the handler under the provider's own client. Rejected: a loopback listener, which is timing-dependent and tests .NET's connection pool rather than ownership.

**Date:** 2026-12-07
