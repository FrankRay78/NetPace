# xunit v3 without the Microsoft Testing Platform

**Intent:** Move both test projects to xunit v3 and `Verify.XunitV3` (issue #698) while `dotnet test ./src` and its `--filter "FullyQualifiedName~…"` form keep working as `CONVENTIONS.md` → *Build, test and format* states them.

**Behaviour:** The suite runs and passes as before, and no committed snapshot is renamed.

**Constraints:** The `xunit.v3` metapackage pulls in the Microsoft Testing Platform, and on the .NET 10 SDK `dotnet test` then refuses to run until `global.json` opts in to the new runner. Under that runner xunit's `--filter` is not the VSTest filter the single-test command and `release-binaries.yml` use.

**Decisions:** Both projects reference `xunit.v3.mtp-off`, which is xunit v3 on VSTest. Rejected: `xunit.v3` with the `global.json` opt-in, because it changes the test command, the filter syntax and every consumer of them for no gain the suite needs. Moving to the platform later is a separate decision.

Verify.XunitV3 names a theory's snapshot after its arguments, where Verify.Xunit did not. The theories that share one snapshot across their cases (`DisableRequireUniquePrefix()`) also call `IgnoreParameters()`, so their verified file names stay as they are. A failing case still writes a `.received.txt` carrying its arguments in the name, so accept it by copying its content into the shared `.verified.txt`, not by renaming it.

**Date:** 2026-12-21
