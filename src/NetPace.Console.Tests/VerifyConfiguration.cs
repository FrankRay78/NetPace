using System.Runtime.CompilerServices;
using DiffEngine;

namespace NetPace.Console.Tests;

public static class VerifyConfiguration
{
    [ModuleInitializer]
    public static void Init()
    {
        Verifier.UseProjectRelativeDirectory("Expectations");

        // Spectre pads help screens and tables to the console width. Kept, that padding is
        // invisible but compared exactly, so a snapshot resolved or written by hand fails on it.
        // docs/change-intent-records/2026-12-07-snapshots-carry-no-trailing-whitespace.md
        VerifierSettings.ScrubLinesWithReplace(line => line.TrimEnd());

        // Suppress auto-launching the diff viewer when a Verify snapshot test fails.
        // Without this, vim/code launches per-failure in CI/headless runs and can leave
        // .swp files behind; we want clean failures instead.
        DiffRunner.Disabled = true;
    }
}
