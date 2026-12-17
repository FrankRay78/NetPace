# Nothing publishes until the binary release succeeds

**Intent:** Keep a tag with failing tests, a vulnerable dependency or a broken archive from reaching anyone, NuGet included.

**Behaviour:** Specified in [#673](https://github.com/FrankRay78/NetPace/issues/673) and `docs/RELEASING.md`, *Release gating*.

**Supersedes:** [`2026-10-16-tool-package-ships-every-release.md`](2026-10-16-tool-package-ships-every-release.md), in part: the publish still cannot withhold the archives, but the archives now withhold the publish. [`2026-10-18-macos-native-aot.md`](2026-10-18-macos-native-aot.md), decisions 6 and 8: there is no `net10` archive to keep, and the library publishes only once the release succeeds.

**Constraints:**

- Both publishes depend on `release-binaries.yml` by its `name:`.
- nuget.org trusts a workflow file by name, so the publish files stay as they are.
- A branch push can complete a run under that name, so the publishes check out `refs/tags/` only.

**Decisions:**

- `workflow_run` from the release. Rejected: merging the publishes into `release-binaries.yml`, which breaks the trusted publishing policies.
- The gate calls `dotnet.yml` whole. Rejected: copying its test and vulnerability steps, which would drift.

**Date:** 2026-12-17
