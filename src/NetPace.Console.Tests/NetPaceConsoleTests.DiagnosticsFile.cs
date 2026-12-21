using System.Runtime.Versioning;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using NetPace.Console.Diagnostics;

namespace NetPace.Console.Tests;

public sealed partial class NetPaceConsoleTests
{
    /// <summary>
    /// <c>--diagnostics-file</c>: the same records <c>--diagnostics</c> writes, sent to a file the
    /// user names instead of to the error stream, so one file can be attached to a bug report and
    /// the error stream still shows what went wrong.
    /// </summary>
    public sealed class DiagnosticsFile
    {
        /// <summary>
        /// Content standing in for what an earlier run left in the file, recognisable in an
        /// assertion by the words "earlier run" and by being no record NetPace would write.
        /// </summary>
        private const string EarlierRun = "records from an earlier run";

        private static CommandLineTestHost HostWith(IServiceCollection? extra = null)
        {
            var services = extra ?? new ServiceCollection();
            services.AddSingleton<ISpeedTestService>(new DiagnosticSpeedTester());
            services.AddSingleton<IClock, ClockStub>();
            services.AddSingleton<IWaiter, NoDelayStub>();
            return new CommandLineTestHost(services);
        }

        [Fact]
        public async Task DiagnosticsFile_HoldsWhatTheErrorStreamWouldHaveCarried()
        {
            // SCENARIO: Diagnostics written to a named file

            // Given the same run asked for twice, once with the records on the error stream and
            // once with them in a file.
            using var file = new TempDiagnosticsFile();

            // When both run.
            var toStream = await HostWith().RunAsync(["--diagnostics"], TestContext.Current.CancellationToken);
            var toFile = await HostWith().RunAsync(["--diagnostics-file", file.FilePath], TestContext.Current.CancellationToken);

            // Then the file holds the records the error stream would have carried, and the error
            // stream carried none of them. Asserted non-empty first, because two empty record sets
            // would compare equal and this is the only test that this file holds the records.
            var records = WithoutInvocation(await System.IO.File.ReadAllTextAsync(file.FilePath, TestContext.Current.CancellationToken));
            Assert.NotEmpty(records);
            Assert.Equal(WithoutInvocation(toStream.DiagnosticOutput), records);
            Assert.Equal(string.Empty, toFile.DiagnosticOutput);
        }

        [Theory]
        [MemberData(nameof(EveryOutputModeOfASpeedTest), MemberType = typeof(NetPaceConsoleTests))]
        public async Task DiagnosticsFile_LeavesTheResultUntouchedAndTheErrorStreamClear(string outputFormat)
        {
            // Given the same invocation twice, once with diagnostics going to a file and once
            // without diagnostics at all.
            using var file = new TempDiagnosticsFile();

            // When both run.
            var without = await HostWith().RunAsync(Invocation(outputFormat), TestContext.Current.CancellationToken);
            var withFile = await HostWith().RunAsync(Invocation(outputFormat, "--diagnostics-file", file.FilePath), TestContext.Current.CancellationToken);

            // Then the result is untouched in this format, and no record reached the error
            // stream - a script reading either stream cannot tell the difference.
            Assert.Equal(without.Output, withFile.Output);
            Assert.Equal(without.ExitCode, withFile.ExitCode);
            Assert.Equal(string.Empty, withFile.DiagnosticOutput);
            Assert.DoesNotContain("event=", withFile.ErrorOutput, StringComparison.Ordinal);
            Assert.Contains("event=run.start", await System.IO.File.ReadAllTextAsync(file.FilePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }

        [Fact]
        public async Task DiagnosticsFile_SwitchesDiagnosticsOn_AndPassingDiagnosticsTooChangesNothing()
        {
            // Given the file named on its own, and named alongside --diagnostics.
            using var alone = new TempDiagnosticsFile();
            using var withSwitch = new TempDiagnosticsFile();

            // When both run.
            var fileOnly = await HostWith().RunAsync(["--diagnostics-file", alone.FilePath], TestContext.Current.CancellationToken);
            var bothSwitches = await HostWith().RunAsync(["--diagnostics", "--diagnostics-file", withSwitch.FilePath], TestContext.Current.CancellationToken);

            // Then the file was written either way, and the extra switch added nothing to it
            // and sent nothing to the error stream. Asserted non-empty first, because two empty
            // record sets would compare equal and leave the switch's having done nothing unproven.
            var records = WithoutInvocation(await System.IO.File.ReadAllTextAsync(alone.FilePath, TestContext.Current.CancellationToken));
            Assert.NotEmpty(records);
            Assert.Equal(records, WithoutInvocation(await System.IO.File.ReadAllTextAsync(withSwitch.FilePath, TestContext.Current.CancellationToken)));
            Assert.Equal(string.Empty, fileOnly.DiagnosticOutput);
            Assert.Equal(string.Empty, bothSwitches.DiagnosticOutput);
        }

        [Theory]
        [InlineData]
        [InlineData("--file-mode", "Append")]
        [InlineData("--diagnostics-file-mode", "overwrite")]
        public async Task DiagnosticsFile_ReplacesWhateverTheFileHeld(params string[] fileMode)
        {
            // SCENARIO: Overwrite replaces earlier runs' records
            // SCENARIO: Without the mode option the diagnostics file is still replaced

            // Given a file that already holds something, and a run that may ask for append mode -
            // which governs the --file target only and is stated not to reach the diagnostics file.
            // Its last line is unfinished, as a killed run leaves it, which is the one state append
            // mode answers with a leading line break: replacing the file must not borrow it.
            using var file = new TempDiagnosticsFile();
            await System.IO.File.WriteAllTextAsync(file.FilePath, EarlierRun, TestContext.Current.CancellationToken);

            // When a run directs its diagnostics at it.
            await HostWith().RunAsync(["--diagnostics-file", file.FilePath, .. fileMode], TestContext.Current.CancellationToken);

            // Then only this run's records are in it, the first of them on the first line.
            var written = await System.IO.File.ReadAllTextAsync(file.FilePath, TestContext.Current.CancellationToken);
            Assert.DoesNotContain("earlier run", written, StringComparison.Ordinal);
            Assert.StartsWith("ts=", written, StringComparison.Ordinal);
            Assert.Contains("event=run.start", written, StringComparison.Ordinal);
        }

        [Fact]
        public async Task AppendMode_KeepsTheRecordsTheFileAlreadyHeld()
        {
            // SCENARIO: Appended diagnostics keep earlier runs' records

            // Given a file that already holds an earlier run's records.
            using var file = new TempDiagnosticsFile();
            var earlier = EarlierRun + Environment.NewLine;
            await System.IO.File.WriteAllTextAsync(file.FilePath, earlier, TestContext.Current.CancellationToken);

            // When a run directs its diagnostics at it in append mode.
            await HostWith().RunAsync(["--diagnostics-file", file.FilePath, "--diagnostics-file-mode", "append"], TestContext.Current.CancellationToken);

            // Then the earlier records are there as they were, and this run's follow them - which
            // is what lets the two runs be told apart in one file.
            var written = await System.IO.File.ReadAllTextAsync(file.FilePath, TestContext.Current.CancellationToken);
            Assert.StartsWith(earlier, written, StringComparison.Ordinal);
            // The first record follows immediately, with no blank line between the runs: a file
            // already ending on a line ending needs no separating one.
            Assert.StartsWith("ts=", written[earlier.Length..], StringComparison.Ordinal);
            Assert.Contains("event=run.start", written[earlier.Length..], StringComparison.Ordinal);
            Assert.Contains("event=run.invocation", written[earlier.Length..], StringComparison.Ordinal);
        }

        [Fact]
        public async Task AppendMode_StartsTheNewRecordsOnTheirOwnLine_WhenTheFileEndsMidLine()
        {
            // Given a file whose last line was never finished, as a run killed part way through
            // leaves it.
            using var file = new TempDiagnosticsFile();
            await System.IO.File.WriteAllTextAsync(file.FilePath, EarlierRun, TestContext.Current.CancellationToken);

            // When a run appends to it.
            await HostWith().RunAsync(["--diagnostics-file", file.FilePath, "--diagnostics-file-mode", "append"], TestContext.Current.CancellationToken);

            // Then the unfinished line is still a line of its own, so no reader sees the first new
            // record joined onto the end of it.
            var lines = await System.IO.File.ReadAllLinesAsync(file.FilePath, TestContext.Current.CancellationToken);
            Assert.Equal(EarlierRun, lines[0]);
            // Exactly one line break was added, so the records start on the very next line.
            Assert.StartsWith("ts=", lines[1], StringComparison.Ordinal);
            Assert.Contains(lines, line => line.Contains("event=run.start", StringComparison.Ordinal));
        }

        [Theory]
        [InlineData("append")]
        [InlineData("overwrite")]
        public async Task EitherMode_CreatesTheFile_WhenItIsNotThereYet(string mode)
        {
            // Given a path that names no file yet.
            using var file = new TempDiagnosticsFile();
            Assert.False(System.IO.File.Exists(file.FilePath));

            // When a run directs its diagnostics at it in this mode.
            var result = await HostWith().RunAsync(["--diagnostics-file", file.FilePath, "--diagnostics-file-mode", mode], TestContext.Current.CancellationToken);

            // Then the file is there holding this run's records.
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("event=run.start", await System.IO.File.ReadAllTextAsync(file.FilePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("append")]
        [InlineData("overwrite")]
        public async Task EitherMode_WritesTheRecords_WhenTheFileIsThereButEmpty(string mode)
        {
            // Given a file that is there and holds nothing, as an overwrite-mode run killed before
            // its first record reaches the disk leaves it.
            using var file = new TempDiagnosticsFile();
            await System.IO.File.WriteAllTextAsync(file.FilePath, string.Empty, TestContext.Current.CancellationToken);

            // When a run directs its diagnostics at it in this mode.
            var result = await HostWith().RunAsync(["--diagnostics-file", file.FilePath, "--diagnostics-file-mode", mode], TestContext.Current.CancellationToken);

            // Then the records are there, the first of them on the first line: an empty file has
            // nothing for them to be separated from.
            Assert.Equal(0, result.ExitCode);
            var lines = await System.IO.File.ReadAllLinesAsync(file.FilePath, TestContext.Current.CancellationToken);
            Assert.StartsWith("ts=", lines[0], StringComparison.Ordinal);
            Assert.Contains(lines, line => line.Contains("event=run.start", StringComparison.Ordinal));
        }

        [Fact]
        public async Task AppendMode_WritesTheRecordsOnTheFirstLine_ThroughALinkToAnEmptyFile()
        {
            // Given a link to a file that is there and holds nothing.
            using var target = new TempDiagnosticsFile();
            using var link = new TempDiagnosticsFile();
            await System.IO.File.WriteAllTextAsync(target.FilePath, string.Empty, TestContext.Current.CancellationToken);
            System.IO.File.CreateSymbolicLink(link.FilePath, target.FilePath);

            // When a run appends its diagnostics through the link.
            var result = await HostWith().RunAsync(["--diagnostics-file", link.FilePath, "--diagnostics-file-mode", "append"], TestContext.Current.CancellationToken);

            // Then the file the link names starts with the first record, as an empty file named
            // directly does: the link is not mistaken for content.
            Assert.Equal(0, result.ExitCode);
            var lines = await System.IO.File.ReadAllLinesAsync(target.FilePath, TestContext.Current.CancellationToken);
            Assert.StartsWith("ts=", lines[0], StringComparison.Ordinal);
            Assert.Contains(lines, line => line.Contains("event=run.start", StringComparison.Ordinal));
        }

        [Fact]
        public async Task AppendMode_WritesTheRecordsOnTheFirstLine_ThroughALinkWhoseFileIsGone()
        {
            // Given a link whose file has been rotated away, as a scheduled run's log can be.
            using var target = new TempDiagnosticsFile();
            using var link = new TempDiagnosticsFile();
            System.IO.File.CreateSymbolicLink(link.FilePath, target.FilePath);

            // When a run appends its diagnostics through the link.
            var result = await HostWith().RunAsync(["--diagnostics-file", link.FilePath, "--diagnostics-file-mode", "append"], TestContext.Current.CancellationToken);

            // Then a fresh file starts with the first record, with no blank line before it.
            Assert.Equal(0, result.ExitCode);
            var lines = await System.IO.File.ReadAllLinesAsync(target.FilePath, TestContext.Current.CancellationToken);
            Assert.StartsWith("ts=", lines[0], StringComparison.Ordinal);
            Assert.Contains(lines, line => line.Contains("event=run.start", StringComparison.Ordinal));
        }

        [Fact]
        public async Task AppendMode_StartsTheNewRecordsOnTheirOwnLine_ThroughALinkToAFileEndingMidLine()
        {
            // Given a link to a file whose last line was never finished.
            using var target = new TempDiagnosticsFile();
            using var link = new TempDiagnosticsFile();
            await System.IO.File.WriteAllTextAsync(target.FilePath, EarlierRun, TestContext.Current.CancellationToken);
            System.IO.File.CreateSymbolicLink(link.FilePath, target.FilePath);

            // When a run appends its diagnostics through the link.
            var result = await HostWith().RunAsync(["--diagnostics-file", link.FilePath, "--diagnostics-file-mode", "append"], TestContext.Current.CancellationToken);

            // Then the unfinished line keeps a line of its own, as it does when the file is named
            // directly.
            Assert.Equal(0, result.ExitCode);
            var lines = await System.IO.File.ReadAllLinesAsync(target.FilePath, TestContext.Current.CancellationToken);
            Assert.Equal(EarlierRun, lines[0]);
            Assert.StartsWith("ts=", lines[1], StringComparison.Ordinal);
        }

        [Fact]
        public async Task AppendMode_KeepsBothRunsRecords_WhenTwoRunsWriteToOneFile()
        {
            // Given one file and nothing in it yet.
            using var file = new TempDiagnosticsFile();

            // When two separate runs both append their diagnostics to it, as a scheduled task
            // starting NetPace afresh each time does.
            await HostWith().RunAsync(["--diagnostics-file", file.FilePath, "--diagnostics-file-mode", "append"], TestContext.Current.CancellationToken);
            await HostWith().RunAsync(["--diagnostics-file", file.FilePath, "--diagnostics-file-mode", "append"], TestContext.Current.CancellationToken);

            // Then the file holds both runs, each still opening with its own run.start record so
            // the two can be told apart, and no run left a blank line behind it.
            var written = await System.IO.File.ReadAllTextAsync(file.FilePath, TestContext.Current.CancellationToken);
            Assert.Equal(2, Occurrences(written, "event=run.start"));
            Assert.DoesNotContain(await System.IO.File.ReadAllLinesAsync(file.FilePath, TestContext.Current.CancellationToken), string.IsNullOrEmpty);
        }

        [Fact]
        [Trait("Category", "UnixFileModes")]
        [UnsupportedOSPlatform("windows")]
        public async Task AppendMode_StillWritesTheRecords_WhenTheFileCanBeWrittenButNotRead()
        {
            // Given a file NetPace may append to but not read back, as one pre-created for a
            // service account can be, whose last line was never finished. File modes are a Unix
            // permission model, so this fails loudly rather than skipping on Windows
            // (CONVENTIONS.md, Testing: no skipped tests).
            using var file = new TempDiagnosticsFile();
            await System.IO.File.WriteAllTextAsync(file.FilePath, EarlierRun, TestContext.Current.CancellationToken);
            System.IO.File.SetUnixFileMode(file.FilePath, UnixFileMode.UserWrite);

            // When a run appends to it.
            var result = await HostWith().RunAsync(["--diagnostics-file", file.FilePath, "--diagnostics-file-mode", "append"], TestContext.Current.CancellationToken);

            // Then the run goes ahead and the records are there, on their own line - append is no
            // stricter about permissions than the overwrite mode that would have destroyed the
            // file outright.
            Assert.Equal(0, result.ExitCode);

            System.IO.File.SetUnixFileMode(file.FilePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            var lines = await System.IO.File.ReadAllLinesAsync(file.FilePath, TestContext.Current.CancellationToken);
            Assert.Equal(EarlierRun, lines[0]);
            Assert.StartsWith("ts=", lines[1], StringComparison.Ordinal);
            Assert.Contains(lines, line => line.Contains("event=run.start", StringComparison.Ordinal));
        }

        [Fact]
        public async Task EachFileMode_ReachesItsOwnFileOnly()
        {
            // SCENARIO: The diagnostics file mode leaves the results file mode alone

            // Given a results file and a diagnostics file that both already hold content, and the
            // two modes asked for opposite ways round.
            using var diagnostics = new TempDiagnosticsFile();
            using var results = new TempDiagnosticsFile();
            var earlier = EarlierRun + Environment.NewLine;
            await System.IO.File.WriteAllTextAsync(diagnostics.FilePath, earlier, TestContext.Current.CancellationToken);
            await System.IO.File.WriteAllTextAsync(results.FilePath, earlier, TestContext.Current.CancellationToken);

            // When the run writes to both.
            var result = await HostWith().RunAsync([
                "--csv",
                "--file", results.FilePath,
                "--file-mode", "overwrite",
                "--diagnostics-file", diagnostics.FilePath,
                "--diagnostics-file-mode", "append"], TestContext.Current.CancellationToken);

            // Then each file did what its own mode asked for.
            Assert.Equal(0, result.ExitCode);
            Assert.DoesNotContain("earlier run", await System.IO.File.ReadAllTextAsync(results.FilePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
            Assert.StartsWith(earlier, await System.IO.File.ReadAllTextAsync(diagnostics.FilePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("append")]
        [InlineData("overwrite")]
        public async Task A_DiagnosticsFileMode_WithNoDiagnosticsFile_ChangesNothing(string mode)
        {
            // Given the mode named on its own, as --file-mode may be named without --file.
            // When that run and a run with no diagnostics options at all both go ahead.
            var without = await HostWith().RunAsync(["--simple"], TestContext.Current.CancellationToken);
            var withMode = await HostWith().RunAsync(["--simple", "--diagnostics-file-mode", mode], TestContext.Current.CancellationToken);

            // Then it turned nothing on: the result and the exit code are unchanged, and no record
            // reached the error stream either.
            Assert.Equal(without.Output, withMode.Output);
            Assert.Equal(without.ExitCode, withMode.ExitCode);
            Assert.Equal(string.Empty, withMode.DiagnosticOutput);
            Assert.DoesNotContain("event=", withMode.ErrorOutput, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("truncate")]
        [InlineData("Replace")]
        public async Task An_UnrecognisedDiagnosticsFileMode_IsRefused(string value)
        {
            // SCENARIO: An unrecognised diagnostics file mode is rejected

            // Given --diagnostics-file-mode given a value it does not take.
            using var file = new TempDiagnosticsFile();

            // When the run is asked for.
            var result = await HostWith().RunAsync(["--simple", "--diagnostics-file", file.FilePath, "--diagnostics-file-mode", value], TestContext.Current.CancellationToken);

            // Then it is refused as a usage error before any test ran, naming the option and the
            // values it does take, and nothing was measured or written.
            Assert.Equal(2, result.ExitCode);
            Assert.Empty(result.Output);
            Assert.False(System.IO.File.Exists(file.FilePath));
            Assert.Contains("--diagnostics-file-mode", result.ErrorOutput, StringComparison.Ordinal);
            Assert.Contains("append", result.ErrorOutput, StringComparison.Ordinal);
            Assert.Contains("overwrite", result.ErrorOutput, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Errors_StayOnTheErrorStream_WhenDiagnosticsGoToAFile()
        {
            // SCENARIO: Errors stay visible when diagnostics go to a file

            // Given a server that never answers, so the run reports a failure.
            using var file = new TempDiagnosticsFile();
            var services = new ServiceCollection();
            services.AddSingleton<ISpeedTestService>(new SpeedTestMock
            {
                GetServerLatencyByServerUrlAsyncFunc = (_, _, _) => throw new HttpRequestException("No such host is known."),
            });
            services.AddSingleton<IClock, ClockStub>();
            services.AddSingleton<IWaiter, NoDelayStub>();

            // When it runs with its diagnostics going to a file.
            var result = await new CommandLineTestHost(services).RunAsync(["--server-url", "http://unreachable.example/upload.php", "--diagnostics-file", file.FilePath], TestContext.Current.CancellationToken);

            // Then the error is still on the error stream, where the user sees it, and the records
            // are in the file - the tail as well as the head, so the records written after the
            // failed test, up to run.end, reached it too.
            Assert.Contains("No such host is known.", result.ErrorOutput, StringComparison.Ordinal);

            var written = await System.IO.File.ReadAllTextAsync(file.FilePath, TestContext.Current.CancellationToken);
            Assert.Contains("event=run.start", written, StringComparison.Ordinal);
            Assert.Contains($"event=run.end exit={result.ExitCode}", written, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Unwritable_DiagnosticsFile_FailsTheRunNamingThePath()
        {
            // SCENARIO: Diagnostics file cannot be written

            // Given a diagnostics path under a directory that does not exist, and the reason the
            // platform gives for not being able to create a file there.
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName(), "diagnostics.log");
            var reason = Assert.ThrowsAny<IOException>(() => System.IO.File.Create(path)).Message;

            // When the run is asked for.
            var result = await HostWith().RunAsync(["--diagnostics-file", path], TestContext.Current.CancellationToken);

            // Then it fails before measuring anything, saying that the diagnostics file is what it
            // could not write, which path that was and why - a run may name two files, so the
            // message has to say which of them stopped it.
            Assert.Equal(1, result.ExitCode);
            Assert.Empty(result.Output);
            Assert.Contains("diagnostics", result.ErrorOutput, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(path, result.ErrorOutput, StringComparison.Ordinal);
            Assert.Contains(reason, result.ErrorOutput, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public async Task A_BlankDiagnosticsFile_IsRefused(string blank)
        {
            // Given --diagnostics-file given a value that names no path.
            // When the run is asked for.
            var result = await HostWith().RunAsync(["--simple", "--diagnostics-file", blank], TestContext.Current.CancellationToken);

            // Then it is refused naming the option, rather than exiting zero having written no
            // records and said nothing - the user asked for a file and would find none.
            Assert.Equal(2, result.ExitCode);
            Assert.Contains("--diagnostics-file", result.ErrorOutput, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData]
        [InlineData("--quiet")]
        public async Task A_WriteFailurePartWayThrough_IsReportedOnceAndLeavesTheRunAlone(params string[] extra)
        {
            // Given a diagnostics destination that takes the open and then refuses every record,
            // and three iterations, so the run flushes to it more than once. The stub never touches
            // the path, which is only what the run has to name and what the report has to quote.
            using var file = new TempDiagnosticsFile();
            var services = new ServiceCollection();
            services.AddSingleton<IDiagnosticFileOpener>(new UnwritableFileOpener());

            // When the run goes ahead.
            var result = await HostWith(services).RunAsync(["--simple", "--count", "3", "--diagnostics-file", file.FilePath, .. extra], TestContext.Current.CancellationToken);

            // Then the user is warned once which path failed, even under --quiet, which leaves
            // diagnostics alone; as a notice rather than an error, because the run succeeded and a
            // script scanning the error stream for errors must not read it as failed. The result
            // and the exit code are what a run with no diagnostics at all would have produced.
            var without = await HostWith().RunAsync(["--simple", "--count", "3", .. extra], TestContext.Current.CancellationToken);
            Assert.Equal(1, Occurrences(result.NoticeOutput, file.FilePath));
            Assert.Equal(string.Empty, result.ErrorOutput);
            Assert.Equal(without.Output, result.Output);
            Assert.Equal(without.ExitCode, result.ExitCode);
        }

        /// <summary>
        /// A diagnostics file path unique to one test, deleted when that test finishes. Nothing is
        /// created up front, so a test chooses for itself whether the path already holds content.
        /// </summary>
        private sealed class TempDiagnosticsFile : IDisposable
        {
            public string FilePath { get; } = Path.Combine(Path.GetTempPath(), $"netpace-diagnostics-{Guid.NewGuid():N}.log");

            public void Dispose()
            {
                if (System.IO.File.Exists(FilePath))
                {
                    System.IO.File.Delete(FilePath);
                }
            }
        }

        /// <summary>
        /// An opener whose file accepts the open and then refuses every record, standing in for a
        /// destination that fails once the run is under way: a full disk, a share that went away.
        /// </summary>
        /// <remarks>
        /// Refuses the close as well as the writes, because a real <see cref="StreamWriter"/>
        /// flushes what it still holds when it is disposed and raises there too. A stub that
        /// accepted the close would fail only where the code already handles it, and report green
        /// over a run whose last act throws.
        /// </remarks>
        private sealed class UnwritableFileOpener : IDiagnosticFileOpener
        {
            public TextWriter Open(string path, FileMode mode) => new RefusingWriter();

            private sealed class RefusingWriter : TextWriter
            {
                private const string DiskFull = "There is not enough space on the disk.";

                public override Encoding Encoding => Encoding.UTF8;

                public override void Write(char value) => throw new IOException(DiskFull);

                public override void WriteLine(string? value) => throw new IOException(DiskFull);

                public override void Flush() => throw new IOException(DiskFull);

                protected override void Dispose(bool disposing) => throw new IOException(DiskFull);
            }
        }
    }
}
