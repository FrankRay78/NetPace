using Microsoft.Extensions.DependencyInjection;
using NetPace.Console.Diagnostics;

namespace NetPace.Console.Tests;

public sealed partial class NetPaceConsoleTests
{
    /// <summary>
    /// <c>--diagnostics</c>: a second stream carrying how the run went, in every output format,
    /// leaving the result on the first stream exactly as it was.
    /// </summary>
    public sealed class Diagnostics
    {
        /// <summary>
        /// The output formats this suite runs the diagnostic stream against, by the switch that
        /// selects each. The default format is selected by no switch at all.
        /// </summary>
        public static TheoryData<string> OutputFormats() => new("", "--minimal", "--simple", "--csv", "--json");

        [Theory]
        [MemberData(nameof(OutputFormats))]
        public async Task Diagnostics_LeaveTheResultStreamByteIdentical(string outputFormat)
        {
            // Given the same invocation twice, once with --diagnostics and once without.
            // When both run.
            var without = await DiagnosticHost().RunAsync(Invocation(outputFormat), TestContext.Current.CancellationToken);
            var with = await DiagnosticHost().RunAsync(Invocation(outputFormat, "--diagnostics"), TestContext.Current.CancellationToken);

            // Then the result is untouched - a script piping the result cannot tell the difference.
            Assert.Equal(without.Output, with.Output);
            Assert.Equal(without.ExitCode, with.ExitCode);
        }

        [Theory]
        [MemberData(nameof(OutputFormats))]
        public async Task Without_Diagnostics_NothingIsWrittenToTheDiagnosticStream(string outputFormat)
        {
            // Given an invocation that does not ask for diagnostics.
            // When it runs.
            var result = await DiagnosticHost().RunAsync(Invocation(outputFormat), TestContext.Current.CancellationToken);

            // Then the diagnostic stream carries nothing at all.
            Assert.Equal(string.Empty, result.DiagnosticOutput);
        }

        [Theory]
        [InlineData("--csv")]
        [InlineData("--json")]
        [InlineData("--simple")]
        [InlineData("--minimal")]
        public async Task Every_OutputFormat_ProducesTheSameDiagnostics(string outputFormat)
        {
            // Given the minimal, simple, CSV and JSON formats pass no progress reporter at all,
            // diagnostics must not ride on one. --minimal and --simple turn the under-load probes
            // off in a real run, but this stub reports its probe records whatever the settings say,
            // so here they match too.
            // When each runs with --diagnostics, alongside the default format.
            var expected = await DiagnosticHost().RunAsync(["--diagnostics"], TestContext.Current.CancellationToken);
            var actual = await DiagnosticHost().RunAsync([outputFormat, "--diagnostics"], TestContext.Current.CancellationToken);

            // Then the format produces the default format's record set, line for line. Only the
            // record of the arguments differs, because the arguments do.
            Assert.Equal(WithoutInvocation(expected.DiagnosticOutput), WithoutInvocation(actual.DiagnosticOutput));
        }

        [Fact]
        public async Task Diagnostics_IdentifyTheRunAndTheMachineItRanOn()
        {
            // Given a run invoked with several switches.
            // When it runs with diagnostics.
            var result = await DiagnosticHost().RunAsync(["--json", "--no-upload", "--diagnostics"], TestContext.Current.CancellationToken);

            // Then the record set says when, as what, on what, and how it was asked to run. The
            // snapshot carries the whole set, so a change anywhere in the record format lands here.
            await Verify(result.DiagnosticOutput);
        }

        [Fact]
        public async Task Diagnostics_RecordAUserSpecifiedServer()
        {
            // Given the user named the server.
            // When the run goes ahead with diagnostics.
            var result = await DiagnosticHost().RunAsync(["--csv", "--server-url", DiagnosticSpeedTester.Url, "--diagnostics"], TestContext.Current.CancellationToken);

            // Then the route says so, and no screening figure is claimed - nothing was screened.
            await Verify(result.DiagnosticOutput);
        }

        [Fact]
        public async Task Diagnostics_RecordAFirstInListServerAndOmitTheLatencyFigure()
        {
            // Given --no-latency without --server-url, so the first server offered is used.
            // When the run goes ahead with diagnostics.
            var result = await DiagnosticHost().RunAsync(["--csv", "--no-latency", "--diagnostics"], TestContext.Current.CancellationToken);

            // Then the route says so, and no latency figure is reported at all.
            await Verify(result.DiagnosticOutput);
        }

        [Fact]
        public async Task Diagnostics_SayWhichTestsRan()
        {
            // Given a run with the download test switched off.
            // When it runs with diagnostics.
            var result = await DiagnosticHost().RunAsync(["--csv", "--no-download", "--diagnostics"], TestContext.Current.CancellationToken);

            // Then the tests that ran are named, and the one that did not is absent.
            await Verify(result.DiagnosticOutput);
        }

        [Fact]
        public async Task Diagnostics_RecordEveryRequestAndTheAutoSelectedRoute()
        {
            // Given a run whose every test issues more than one request, and no --server-url, so
            // screening chooses the route.
            // When it runs with diagnostics.
            var result = await DiagnosticHost().RunAsync(["--csv", "--diagnostics"], TestContext.Current.CancellationToken);

            // Then each request has its own record and the test's summary agrees with them, and the
            // chosen route is named with the screening figure the choice was based on - not the
            // measured figure, which appears in the latency test's own records.
            await Verify(result.DiagnosticOutput);
        }

        [Fact]
        public async Task An_AllFailedUploadTest_NamesTheCauseWithoutReRunningTheTest()
        {
            // Regression bar for #245: a server that rejects every upload reported 0 bps and
            // nothing else. The diagnostics must name the rejection cause from that one run.

            // Given a server that rejects every upload.
            // When the run goes ahead with diagnostics.
            var result = await DiagnosticHost(failEveryUpload: true).RunAsync(["--csv", "--diagnostics"], TestContext.Current.CancellationToken);

            // Then the cause is attributable to the requests that failed, and it is on the record -
            // no second run, no hand-patched build. The rejection is a measurement outcome, so the
            // run still exits 0.
            Assert.Equal(0, result.ExitCode);
            await Verify(result.DiagnosticOutput);
        }

        [Fact]
        public async Task Diagnostics_AreWrittenUnderQuietAndAreKeptOutOfTheFileTarget()
        {
            // Given --quiet with a file target, which together suppress the console entirely.
            var outputFile = Path.Combine(Path.GetTempPath(), $"netpace-diagnostics-{Guid.NewGuid():N}.txt");

            try
            {
                // When the run goes ahead with diagnostics.
                var result = await DiagnosticHost().RunAsync(["--simple", "--quiet", "--file", outputFile, "--diagnostics"], TestContext.Current.CancellationToken);

                // Then diagnostics still reach the diagnostic stream, and never the file target.
                Assert.Contains("event=run.start", result.DiagnosticOutput, StringComparison.Ordinal);
                Assert.DoesNotContain("event=", await System.IO.File.ReadAllTextAsync(outputFile, TestContext.Current.CancellationToken), StringComparison.Ordinal);
            }
            finally
            {
                System.IO.File.Delete(outputFile);
            }
        }

        [Fact]
        public async Task Under_Count_TheRunLevelRecordsAppearOnceAndTheTestsPerIteration()
        {
            // Given three iterations of the same test.
            // When they run with diagnostics.
            var result = await DiagnosticHost().RunAsync(["--simple", "--count", "3", "--diagnostics"], TestContext.Current.CancellationToken);

            // Then the run is described once, and each iteration contributes its own test records.
            Assert.Equal(1, CountLines(result.DiagnosticOutput, "event=run.start"));
            Assert.Equal(1, CountLines(result.DiagnosticOutput, "event=run.invocation"));
            Assert.Equal(1, CountLines(result.DiagnosticOutput, "event=run.end"));
            Assert.Equal(3, CountLines(result.DiagnosticOutput, "event=test.start test=download"));
            Assert.Equal(3, CountLines(result.DiagnosticOutput, "event=server.selected"));
        }

        [Fact]
        public async Task Diagnostics_RecordTheExitCodeOfAFailedRun()
        {
            // Given a run told to exit non-zero on a totally failed measurement.
            // When every upload fails.
            var result = await DiagnosticHost(failEveryUpload: true).RunAsync(["--simple", "--fail-on", "Total", "--diagnostics"], TestContext.Current.CancellationToken);

            // Then the diagnostics record the code the process actually exited with.
            Assert.Equal(4, result.ExitCode);
            Assert.Contains("event=run.end exit=4", result.DiagnosticOutput, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Every_DiagnosticRecordIsOneLine()
        {
            // Given a run whose failure reasons are long and would wrap at any terminal width.
            // When it runs with diagnostics.
            var result = await DiagnosticHost(failEveryUpload: true).RunAsync(["--csv", "--diagnostics"], TestContext.Current.CancellationToken);

            // Then every line is a complete record, so grepping a subset loses nothing.
            var lines = result.DiagnosticOutput.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            Assert.NotEmpty(lines);
            Assert.All(lines, line => Assert.StartsWith("ts=", line, StringComparison.Ordinal));
            Assert.All(lines, line => Assert.Contains(" event=", line, StringComparison.Ordinal));
        }

        [Fact]
        public async Task Under_Loop_TheRunLevelRecordsAppearOnceAndTheTestsPerIteration()
        {
            // Given a loop that cancels itself after two waits. Every run mode flushes from the one
            // shared site in the run block, so this checks that site through --loop.
            using var cancellation = new CancellationTokenSource();
            var services = new ServiceCollection();
            services.AddSingleton<ISpeedTestService>(new DiagnosticSpeedTester());
            services.AddSingleton<IClock, ClockStub>();
            services.AddSingleton<IWaiter>(new SelfCancellingWaiter(2, cancellation));
            var host = new CommandLineTestHost(services);

            // When it runs with diagnostics.
            var result = await host.RunAsync(["--simple", "--loop", "--diagnostics"], cancellation.Token);

            // Then the run is described once however many iterations it made, and each iteration
            // contributes its own test records.
            Assert.Equal(1, CountLines(result.DiagnosticOutput, "event=run.start"));
            Assert.Equal(1, CountLines(result.DiagnosticOutput, "event=run.invocation"));
            Assert.Equal(1, CountLines(result.DiagnosticOutput, "event=run.end"));
            Assert.Equal(2, CountLines(result.DiagnosticOutput, "event=test.start test=download"));
        }

        [Fact]
        public async Task Diagnostics_RecordEachProbeAndKeepItOutOfTheTransferTotals()
        {
            // SCENARIO: The diagnostic log keeps probes out of the transfer totals

            // Given a run whose download and upload each send an under-load latency probe.
            // When it runs with diagnostics.
            var result = await DiagnosticHost().RunAsync(["--diagnostics"], TestContext.Current.CancellationToken);
            var lines = result.DiagnosticOutput.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

            // Then each probe has a record of its own, identifiable as a probe rather than as one
            // of the transfer's requests.
            Assert.Equal(1, CountLines(result.DiagnosticOutput, "event=probe test=download"));
            Assert.Equal(1, CountLines(result.DiagnosticOutput, "event=probe test=upload"));

            // And each transfer's summary still totals exactly its own request records, so the two
            // keep reconciling.
            foreach (var test in new[] { "download", "upload" })
            {
                var requests = lines.Count(line => line.Contains($"event=request test={test}", StringComparison.Ordinal));
                var summary = lines.Single(line => line.Contains($"event=test.end test={test}", StringComparison.Ordinal));

                Assert.True(requests > 0, $"the {test} test recorded no requests to reconcile against");
                Assert.Contains($"requests={requests}", summary, StringComparison.Ordinal);
            }
        }

        [Fact]
        public async Task A_RunThatFailsOutright_StillWritesItsDiagnostics()
        {
            // Given a run that fails with an operational fault - NetPace's own health rather than a
            // network condition - so it propagates out of the command instead of being reported as
            // a measurement outcome.
            var services = new ServiceCollection();
            services.AddSingleton<ISpeedTestService>(new DiagnosticSpeedTester
            {
                SelectionFault = new IOException("the device is not ready")
            });
            services.AddSingleton<IClock, ClockStub>();
            services.AddSingleton<IWaiter, NoDelayStub>();

            // When it runs with diagnostics.
            var result = await new CommandLineTestHost(services).RunAsync(["--simple", "--diagnostics"], TestContext.Current.CancellationToken);

            // Then the records written before the fault still reach the stream, and run.end reports
            // the code the process exited with - a run that failed is when its diagnostics matter
            // most, so losing them to the fault would defeat the switch.
            Assert.Equal(1, result.ExitCode);
            Assert.Contains("event=run.start", result.DiagnosticOutput, StringComparison.Ordinal);
            Assert.Contains("event=run.end exit=1", result.DiagnosticOutput, StringComparison.Ordinal);
        }

        [Fact]
        public async Task A_DiagnosticStreamThatCannotBeWritten_DoesNotChangeTheRunsOutcome()
        {
            // Given a diagnostic stream that rejects every write, and a measurement that otherwise
            // succeeds.
            var services = new ServiceCollection();
            services.AddSingleton(new DiagnosticOutput(new UnwritableWriter()));
            services.AddSingleton<ISpeedTestService>(new DiagnosticSpeedTester());
            services.AddSingleton<IClock, ClockStub>();
            services.AddSingleton<IWaiter, NoDelayStub>();

            // When the run flushes its diagnostics.
            var result = await new CommandLineTestHost(services).RunAsync(["--simple", "--diagnostics"], TestContext.Current.CancellationToken);

            // Then the measurement still reports its result and exits 0: diagnostics are a second
            // stream, so one that cannot be written does not decide the run's exit code. Before
            // this was guarded, the write failure escaped and the run exited 1. Nor is the failure
            // reported: the records were bound for the error stream, so there is nowhere left to
            // say so, and a report there would only add a line the user did not ask for.
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("Ping:", result.Output, StringComparison.Ordinal);
            Assert.Empty(result.ErrorOutput);
        }

        /// <summary>
        /// A diagnostic stream that rejects every write, standing in for a full disk or a closed
        /// descriptor.
        /// </summary>
        private sealed class UnwritableWriter : StringWriter
        {
            public override void WriteLine(string? value) =>
                throw new IOException("There is not enough space on the disk.");
        }

        private static int CountLines(string text, string value) =>
            text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
                .Count(line => line.Contains(value, StringComparison.Ordinal));
    }
}
