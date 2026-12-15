# The NetPace.Core Public Surface Is A Committed List

**Intent:** Settle what `NetPace.Core` exposes before 1.0.0 freezes it, and make any later change to it show up in a pull request.

**Behaviour:** See issue #671. `src/NetPace.Core/PublicAPI.Shipped.txt` lists every public member, and the build fails when the surface and the list disagree.

**Constraints:**

- An interface a consumer can use as a seam stays public. Our implementation of it goes internal, unless a consumer needs it directly.
- What comes back through `ISpeedTestService` is readable without knowing the provider. Only the settings given to a provider may be specific to it.
- The analyzer is build-only (`PrivateAssets="all"`), so consumers never receive it.

**Decisions:**

- `OoklaServer` internal as a whole. Rejected: keeping `Country` and `Host` public, because without them it offers nothing `Server` does not.
- Proxy settings deleted. Rejected: making them internal, because nothing but the library's own tests set them. A consumer supplies an `HttpClient` with a proxy. The client the library creates still ignores the system proxy.
- Zero parallel tasks refused when the test starts. Rejected: at construction, because then a bad upload count would also stop downloads.
- RS0026 and RS0027 switched off. Rejected: collapsing the `CancellationToken` overloads, which the issue leaves out of scope.

**Date:** 2026-12-15
