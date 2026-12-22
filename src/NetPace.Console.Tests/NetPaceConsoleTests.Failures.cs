using NetPace.Core.Clients.Ookla;

namespace NetPace.Console.Tests;

/// <summary>
/// CLI behaviour for surfacing transfer failures: counts appear in every output
/// format, the exit code reflects only NetPace's health by default, and <c>--fail-on</c> opts in to
/// a failure exit code.
/// </summary>
public sealed partial class NetPaceConsoleTests
{
    public sealed class Failures
    {
        private static CommandLineTestHost HostWith(ISpeedTestService service)
        {
            var services = new ServiceCollection();
            services.AddSingleton(service);
            services.AddSingleton<IClock, ClockStub>();
            services.AddSingleton<IWaiter, NoDelayStub>();
            return new CommandLineTestHost(services);
        }

        [Fact]
        public async Task All_Upload_Requests_Failed_Exits_Zero_By_Default()
        {
            // SCENARIO: A run with failed requests ends on its annotated result

            // Given a server is found and latency measures, but every upload request fails.
            var service = new ScriptedSpeedTester { UploadFactory = _ => ScriptedSpeedTester.AllFailed(32) };
            var host = HostWith(service);

            // When (default settings)
            var result = await host.RunAsync([], TestContext.Current.CancellationToken);

            // Then the process succeeds and the failure is visible as a count annotation on the
            // upload token.
            Assert.Equal(0, result.ExitCode);
            await Verify(result.Output);
        }

        [Fact]
        public async Task All_Upload_Requests_Failed_Still_Reports_What_They_Delivered()
        {
            // Given a server is found and latency measures, but every upload request fails after
            // delivering some data - the shape a link produces when a server keeps cutting its
            // transfers off, and the one a reported figure counting delivered bytes makes possible.
            var service = new ScriptedSpeedTester { UploadFactory = _ => ScriptedSpeedTester.AllFailedWithBytes(32) };
            var host = HostWith(service);

            // When (default settings)
            var result = await host.RunAsync([], TestContext.Current.CancellationToken);

            // Then a real speed is shown beside the failure count rather than a zero: the counts
            // are what say the test failed, not the figure.
            Assert.Equal(0, result.ExitCode);
            await Verify(result.Output);
        }

        [Theory]
        [InlineData("--csv")]
        [InlineData("--json")]
        [InlineData("--simple")]
        [InlineData("--minimal")]
        public async Task All_Requests_Failed_With_Bytes_Reports_The_Same_Figure_In_Every_Format(string format)
        {
            // Given the same all-failed-but-delivering upload.
            var service = new ScriptedSpeedTester { UploadFactory = _ => ScriptedSpeedTester.AllFailedWithBytes(32) };
            var host = HostWith(service);

            // When
            var result = await host.RunAsync([format], TestContext.Current.CancellationToken);

            // Then every format carries the delivered figure beside the counts that say the test
            // failed, so the formats do not disagree about what the link did.
            Assert.Equal(0, result.ExitCode);
            await Verify(result.Output).UseParameters(format);
        }

        [Fact]
        public async Task FailOn_Total_Exits_Four_When_Every_Request_Failed_Despite_Delivering_Bytes()
        {
            // Given every upload request fails after delivering some data, so the figure is real
            // while the test is not.
            var service = new ScriptedSpeedTester { UploadFactory = _ => ScriptedSpeedTester.AllFailedWithBytes(32) };
            var host = HostWith(service);

            // When
            var result = await host.RunAsync(["--fail-on", "Total"], TestContext.Current.CancellationToken);

            // Then --fail-on still fails the run: it reads the request counts, not the figure, so a
            // speed beside zero successes does not mask a total failure.
            Assert.Equal(4, result.ExitCode);
        }

        [Theory]
        [InlineData("Total")]
        [InlineData("Partial")]
        public async Task FailOn_Exits_Four_When_The_Measurement_Never_Ran(string failOn)
        {
            // A measurement that never completed is worse than an all-failed one, so it has to
            // satisfy the stricter Partial threshold as well as Total.

            // Given discovery throws, so nothing is measured.
            var mock = new SpeedTestMock
            {
                GetServersAsyncFunc = _ => throw new HttpRequestException("No such host is known"),
            };
            var host = HostWith(mock);

            // When
            var result = await host.RunAsync(["--fail-on", failOn], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(4, result.ExitCode);
        }

        [Fact]
        public async Task Network_IOException_Exits_Zero_By_Default()
        {
            // Regression: HttpIOException derives from System.IO.IOException, so a type-based
            // operational-fault check misread a reset connection as NetPace's own fault and exited 1.

            // Given the latency probe fails the way a dropped connection surfaces.
            var mock = new SpeedTestMock
            {
                GetServerLatencyByServerUrlAsyncFunc = (_, _, _) => throw new HttpIOException(HttpRequestError.ResponseEnded, "The response ended prematurely"),
            };
            var host = HostWith(mock);

            // When
            var result = await host.RunAsync(["--server-url", "http://unreachable.example/upload.php"], TestContext.Current.CancellationToken);

            // Then the network condition is reported as data, not as a NetPace fault.
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("The response ended prematurely", result.ErrorOutput);
        }

        [Fact]
        public async Task Unwritable_Output_File_Reports_The_Path_Literally()
        {
            // Regression: the top-level handler passed the exception message to Spectre.Console
            // unescaped, so a path containing square brackets was parsed as markup and crashed.

            // Given a --file target that cannot be opened for writing, whose path contains markup
            // characters.
            var unwritable = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName(), "out[1].csv");
            var host = HostWith(new ScriptedSpeedTester());

            // When
            var result = await host.RunAsync(["--file", unwritable], TestContext.Current.CancellationToken);

            // Then the path renders literally and the process reports the fault.
            Assert.Equal(1, result.ExitCode);
            Assert.Contains("out[1].csv", result.ErrorOutput);
        }

        [Fact]
        public async Task Partial_Failure_Is_Annotated_On_The_Token()
        {
            // Given some download requests fail but the test still measured throughput.
            var service = new ScriptedSpeedTester { DownloadFactory = _ => ScriptedSpeedTester.Partial(150, 5) };
            var host = HostWith(service);

            // When
            var result = await host.RunAsync([], TestContext.Current.CancellationToken);

            // Then the token names how many of the requests failed.
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("5 of 150 requests failed", result.Output);
        }

        [Fact]
        public async Task Json_All_Failed_Self_Describes_Through_The_Counts()
        {
            // Given every upload request fails.
            var service = new ScriptedSpeedTester { UploadFactory = _ => ScriptedSpeedTester.AllFailed(32) };
            var host = HostWith(service);

            // When
            var result = await host.RunAsync(["--json"], TestContext.Current.CancellationToken);

            // Then the JSON carries the counts alongside a zero speed - the schema stays the same
            // shape whether or not the test succeeded, matching normal and CSV output.
            Assert.Equal(0, result.ExitCode);
            await Verify(result.Output);
        }

        [Fact]
        public async Task Json_Omits_Only_The_Fields_Of_A_Test_That_Did_Not_Run()
        {
            // Given the upload test is skipped and every download request fails.
            var service = new ScriptedSpeedTester { DownloadFactory = _ => ScriptedSpeedTester.AllFailed(32) };
            var host = HostWith(service);

            // When
            var result = await host.RunAsync(["--json", "--no-upload"], TestContext.Current.CancellationToken);

            // Then the skipped upload contributes no fields at all, while the all-failed download
            // reports a zero speed and its counts - the two outcomes stay distinguishable.
            Assert.Equal(0, result.ExitCode);
            await Verify(result.Output);
        }

        [Fact]
        public async Task Csv_All_Failed_Row_Distinguishes_Total_Failure()
        {
            // Given every upload request fails.
            var service = new ScriptedSpeedTester { UploadFactory = _ => ScriptedSpeedTester.AllFailed(32) };
            var host = HostWith(service);

            // When
            var result = await host.RunAsync(["--csv"], TestContext.Current.CancellationToken);

            // Then the data row carries UploadSuccessCount=0 and UploadFailureCount=32 beside the zero
            // speed.
            Assert.Equal(0, result.ExitCode);
            await Verify(result.Output);
        }

        [Fact]
        public async Task Simple_All_Failed_Annotates_The_Token()
        {
            var service = new ScriptedSpeedTester { UploadFactory = _ => ScriptedSpeedTester.AllFailed(32) };
            var host = HostWith(service);

            // When
            var result = await host.RunAsync(["--simple"], TestContext.Current.CancellationToken);

            // Then the Upload line carries the failure.
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("32 of 32 requests failed", result.Output);
        }

        [Fact]
        public async Task FailOn_Total_Exits_Four_On_All_Failed_Test()
        {
            var service = new ScriptedSpeedTester { UploadFactory = _ => ScriptedSpeedTester.AllFailed(32) };
            var host = HostWith(service);

            // When
            var result = await host.RunAsync(["--fail-on", "Total"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(4, result.ExitCode);
        }

        [Theory]
        [InlineData("--csv", false)]
        [InlineData("--csv", true)]
        [InlineData("--json", false)]
        [InlineData("--json", true)]
        public async Task FailOn_Total_Exits_Four_On_All_Failed_Test_In_Machine_Formats(string format, bool downloadFails)
        {
            // --fail-on reads the outcome each writer returns, so a writer that drops a result
            // silently disables the exit-code policy for its own format. Every format has to trip
            // on the same all-failed measurement, and each direction is exercised separately so a
            // writer that carried only one of the two measurements still fails this test.

            // Given every request of one direction fails.
            var service = downloadFails
                ? new ScriptedSpeedTester { DownloadFactory = _ => ScriptedSpeedTester.AllFailed(32) }
                : new ScriptedSpeedTester { UploadFactory = _ => ScriptedSpeedTester.AllFailed(32) };
            var host = HostWith(service);

            // When
            var result = await host.RunAsync([format, "--fail-on", "Total"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(4, result.ExitCode);
        }

        [Fact]
        public async Task FailOn_None_Exits_Zero_On_All_Failed_Test()
        {
            var service = new ScriptedSpeedTester { UploadFactory = _ => ScriptedSpeedTester.AllFailed(32) };
            var host = HostWith(service);

            // When (explicit default)
            var result = await host.RunAsync(["--fail-on", "None"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(0, result.ExitCode);
        }

        [Fact]
        public async Task FailOn_Partial_Exits_Four_When_Any_Request_Failed()
        {
            var service = new ScriptedSpeedTester { DownloadFactory = _ => ScriptedSpeedTester.Partial(150, 5) };
            var host = HostWith(service);

            // When
            var result = await host.RunAsync(["--fail-on", "Partial"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(4, result.ExitCode);
        }

        [Fact]
        public async Task FailOn_Total_Exits_Zero_On_Partial_Failure()
        {
            var service = new ScriptedSpeedTester { DownloadFactory = _ => ScriptedSpeedTester.Partial(150, 5) };
            var host = HostWith(service);

            // When
            var result = await host.RunAsync(["--fail-on", "Total"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(0, result.ExitCode);
        }

        [Fact]
        public async Task Quiet_All_Failed_Signals_Through_The_Exit_Code()
        {
            // --quiet asks for no output at all, so the counts go unseen. --fail-on is how a quiet
            // consumer detects failure.

            var service = new ScriptedSpeedTester { UploadFactory = _ => ScriptedSpeedTester.AllFailed(32) };
            var host = HostWith(service);

            // When
            var result = await host.RunAsync(["--quiet", "--fail-on", "Total"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(4, result.ExitCode);
            Assert.Empty(result.Output);
        }

        [Fact]
        public async Task Unreachable_User_Specified_Server_Exits_Zero()
        {
            // An unreachable --server-url is a network condition, not a NetPace fault: it must exit 0.

            // Given a user-specified server whose latency probe throws (host down).
            var mock = new SpeedTestMock
            {
                GetServerLatencyByServerUrlAsyncFunc = (_, _, _) => throw new HttpRequestException("Could not open socket"),
            };
            var host = HostWith(mock);

            // When run with the default latency probe enabled.
            var result = await host.RunAsync(["--server-url", "http://unreachable.example/upload.php"], TestContext.Current.CancellationToken);

            // Then the reason reaches the error stream and the process exits 0 (not 1).
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("Could not open socket", result.ErrorOutput);
        }

        [Fact]
        public async Task Operational_Fault_During_A_Run_Exits_One()
        {
            // The one deliberate deviation from main: a network condition is reported and exits 0,
            // but a fault in NetPace itself must still fail the process rather than be swallowed.

            var mock = new SpeedTestMock
            {
                GetServersAsyncFunc = _ => throw new IOException("disk gone"),
            };
            var host = HostWith(mock);

            // When
            var result = await host.RunAsync([], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(1, result.ExitCode);
        }

        [Fact]
        public async Task FailOn_Is_FailFast_Under_Count()
        {
            // Given the first iteration already all-fails.
            var service = new ScriptedSpeedTester { UploadFactory = _ => ScriptedSpeedTester.AllFailed(32) };
            var host = HostWith(service);

            // When run with --count under --fail-on total.
            var result = await host.RunAsync(["--count", "5", "--fail-on", "Total", "--simple"], TestContext.Current.CancellationToken);

            // Then it exits 4 at the first triggering measurement - the snapshot carries one
            // run's lines, not five runs'.
            Assert.Equal(4, result.ExitCode);
            await Verify(result.Output);
        }

        [Fact]
        public async Task FailOn_Is_FailFast_When_The_Measurement_Never_Ran()
        {
            // Given discovery throws on every iteration.
            var mock = new SpeedTestMock
            {
                GetServersAsyncFunc = _ => throw new HttpRequestException("No such host is known"),
            };
            var host = HostWith(mock);

            // When run with --count under --fail-on total.
            var result = await host.RunAsync(["--count", "5", "--fail-on", "Total", "--simple"], TestContext.Current.CancellationToken);

            // Then the process stops at the first iteration rather than reporting all five.
            Assert.Equal(4, result.ExitCode);
            Assert.Equal(1, Occurrences(result.ErrorOutput, "No such host is known"));
        }
    }
}
