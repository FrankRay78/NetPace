using System.Text.Json;

namespace NetPace.Console.Tests;

/// <summary>
/// Without <c>--server-file</c>, <c>--server-id</c> names an Ookla server by its numeric ID, the ID
/// <c>netpace servers</c> lists and CSV and JSON record against each result.
/// </summary>
public sealed partial class NetPaceConsoleTests
{
    public sealed class ServerId
    {
        private const string NearbyUrl = "http://nearby.example/upload.php";
        private const string NamedUrl = "http://named.example/upload.php";

        /// <summary>
        /// A nearby list of two servers. Screening takes the first it is offered, so a run
        /// that measures 1234 can only have been given it by ID.
        /// </summary>
        private static readonly IServer[] nearby =
        [
            new Server { Id = 1111, Location = "Nearby Town", Sponsor = "Nearby Networks", Url = NearbyUrl },
            new Server { Id = 1234, Location = "Named City", Sponsor = "Named Fibre", Url = NamedUrl },
        ];

        /// <summary>
        /// A speed tester over <see cref="nearby"/> recording every call the run makes, by name.
        /// <paramref name="discovery"/> replaces what asking for the nearby list answers.
        /// </summary>
        private static (SpeedTestMock mock, List<string> calls) Tester(Func<int, IServer[]>? discovery = null)
        {
            var calls = new List<string>();
            var discoveries = 0;

            LatencyTestResult Measured(IServer server) =>
                new() { Server = server, LatencyMilliseconds = 42, MinimumLatencyMilliseconds = null, MaximumLatencyMilliseconds = null, JitterMilliseconds = 4 };

            var mock = new SpeedTestMock
            {
                GetServersAsyncFunc = _ =>
                {
                    calls.Add("discover");
                    discoveries++;
                    return Task.FromResult(discovery?.Invoke(discoveries) ?? nearby);
                },
                GetFastestServerByLatencyAsyncFunc = (servers, _, _) =>
                {
                    calls.Add("screen");
                    return Task.FromResult(Measured(servers[0]));
                },
                GetServerLatencyAsyncFunc = (server, _, _) =>
                {
                    calls.Add($"latency {server.Url}");
                    return Task.FromResult(Measured(server));
                },
                GetServerLatencyByServerUrlAsyncFunc = (url, _, _) =>
                {
                    calls.Add($"latency {url}");
                    return Task.FromResult(Measured(new Server { Sponsor = Server.UnknownSponsor, Url = url }));
                },
                GetDownloadSpeedAsyncFunc = (server, _, _) =>
                {
                    calls.Add($"download {server.Url}");
                    return Task.FromResult(ScriptedSpeedTester.Clean(150));
                },
                GetUploadSpeedAsyncFunc = (server, _, _) =>
                {
                    calls.Add($"upload {server.Url}");
                    return Task.FromResult(ScriptedSpeedTester.Clean(32));
                },
            };

            return (mock, calls);
        }

        private static ServiceCollection ServicesFor(ISpeedTestService speedTester)
        {
            var services = new ServiceCollection();
            services.AddSingleton(speedTester);
            services.AddSingleton<IClock, ClockStub>();
            services.AddSingleton<IWaiter, NoDelayStub>();
            return services;
        }

        private static CommandLineTestHost HostOf(ISpeedTestService speedTester) => new(ServicesFor(speedTester));

        [Theory]
        [InlineData("--csv")]
        [InlineData("--json")]
        public async Task ServerId_InTheNearbyList_TestsThatServerAndNamesIt(string format)
        {
            // SCENARIO: A server named by ID is tested

            // Given
            var (mock, calls) = Tester();

            // When
            var result = await HostOf(mock).RunAsync([format, "--server-id", "1234"], TestContext.Current.CancellationToken);

            // Then the named server is what every measurement ran against, nothing was screened,
            // and the output names its sponsor and location.
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(["discover", $"latency {NamedUrl}", $"download {NamedUrl}", $"upload {NamedUrl}"], calls);
            Assert.Contains("Named Fibre", result.Output, StringComparison.Ordinal);
            Assert.Contains("Named City", result.Output, StringComparison.Ordinal);
        }

        [Fact]
        public async Task ServerId_AtATerminal_NamesTheServerAboveTheResults()
        {
            // SCENARIO: A server named by ID is tested

            // Given
            var (mock, _) = Tester();

            // When
            var result = await GetInteractiveCommandLineTestHost(ServicesFor(mock)).RunAsync(["--server-id", "1234"], TestContext.Current.CancellationToken);

            // Then default output names it as it does a server chosen from the list.
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("Named Fibre", result.Output, StringComparison.Ordinal);
            Assert.Contains(NamedUrl, result.Output, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("--csv")]
        [InlineData("--json")]
        [InlineData("--simple")]
        [InlineData("--minimal")]
        [InlineData("--no-latency")]
        public async Task ServerId_NotInTheNearbyList_RunsNoTestAndExitsOne(string option)
        {
            // SCENARIO: An ID not in the nearby list is refused

            // Given
            var (mock, calls) = Tester();

            // When
            var result = await HostOf(mock).RunAsync([option, "--server-id", "9999"], TestContext.Current.CancellationToken);

            // Then only the list was asked for, no result was written, and the user is told which
            // ID was missing and how to see the ones they can name.
            Assert.Equal(1, result.ExitCode);
            Assert.Equal(["discover"], calls);
            Assert.Empty(result.Output);
            Assert.Contains("9999", result.ErrorOutput, StringComparison.Ordinal);
            Assert.Contains("netpace servers", result.ErrorOutput, StringComparison.Ordinal);
        }

        [Fact]
        public async Task ServerId_NotInTheNearbyListAtATerminal_RunsNoTestAndExitsOne()
        {
            // Given
            var (mock, calls) = Tester();

            // When
            var result = await GetInteractiveCommandLineTestHost(ServicesFor(mock)).RunAsync(["--server-id", "9999"], TestContext.Current.CancellationToken);

            // Then the server is looked for behind the spinner and the run still ends as the
            // operational fault it is.
            Assert.Equal(1, result.ExitCode);
            Assert.Equal(["discover"], calls);
            Assert.Contains("9999", result.ErrorOutput, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("--loop", "--fail-on", "total")]
        [InlineData("--count", "3", "--csv")]
        public async Task ServerId_NotInTheNearbyListOfARepeatingRun_EndsTheRun(params string[] options)
        {
            // Given
            var (mock, calls) = Tester();

            // When
            var result = await HostOf(mock).RunAsync(["--server-id", "9999", .. options], TestContext.Current.CancellationToken);

            // Then the list is looked in once and the run ends there, as the operational fault it
            // is rather than as a failed measurement.
            Assert.Equal(1, result.ExitCode);
            Assert.Equal(["discover"], calls);
            Assert.Equal(1, Occurrences(result.ErrorOutput, "9999"));
        }

        [Fact]
        public async Task ServerId_WithCount_LooksTheIdUpOnceAndReusesTheServer()
        {
            // Given
            var (mock, calls) = Tester();

            // When
            var result = await HostOf(mock).RunAsync(["--csv", "--server-id", "1234", "--count", "3"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(1, calls.Count(call => call == "discover"));
            Assert.Equal(3, calls.Count(call => call == $"download {NamedUrl}"));
        }

        [Fact]
        public async Task ServerId_WhenTheNearbyListCannotBeFetched_RetriesAtTheNextTest()
        {
            // Given the first attempt at the nearby list fails and the second answers.
            var (mock, calls) = Tester(attempt => attempt == 1 ? throw new HttpRequestException("Network is down") : nearby);

            // When
            var result = await HostOf(mock).RunAsync(["--csv", "--server-id", "1234", "--count", "2"], TestContext.Current.CancellationToken);

            // Then the failure is today's network outcome, not a missing ID: it is reported, the
            // exit code is untouched, and the next test looks again and measures.
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("Network is down", result.ErrorOutput, StringComparison.Ordinal);
            Assert.Equal(2, calls.Count(call => call == "discover"));
            Assert.Equal(1, calls.Count(call => call == $"download {NamedUrl}"));
        }

        [Fact]
        public async Task ServerId_WhenTheNearbyListIsEmpty_IsTheNoServersOutcome()
        {
            // Given
            var (mock, _) = Tester(_ => []);

            // When
            var result = await HostOf(mock).RunAsync(["--csv", "--server-id", "1234"], TestContext.Current.CancellationToken);

            // Then an empty list says nothing about the ID, so the run reads as any other run with
            // no server available does.
            Assert.Equal(0, result.ExitCode);
            Assert.Contains(new NoServersAvailableException().Message, result.ErrorOutput, StringComparison.Ordinal);
        }

        [Fact]
        public async Task ServerId_WithNoLatency_TestsTheNamedServerAndSkipsOnlyLatency()
        {
            // Given
            var (mock, calls) = Tester();

            // When
            var result = await HostOf(mock).RunAsync(["--csv", "--no-latency", "--server-id", "1234"], TestContext.Current.CancellationToken);

            // Then the named server is tested rather than the first listed.
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(["discover", $"download {NamedUrl}", $"upload {NamedUrl}"], calls);
        }

        [Theory]
        [InlineData("abc")]
        [InlineData("0")]
        [InlineData("-1")]
        [InlineData("+1")]
        [InlineData("1.5")]
        [InlineData("99999999999")]
        public async Task ServerId_ThatIsNotAnId_IsRefusedBeforeAnyNetworkCall(string value)
        {
            // Given
            var (mock, calls) = Tester();

            // When
            var result = await HostOf(mock).RunAsync(["--csv", $"--server-id={value}"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(2, result.ExitCode);
            Assert.Empty(calls);
            Assert.Empty(result.Output);
            Assert.Contains("--server-id", result.ErrorOutput, StringComparison.Ordinal);
            Assert.Contains("netpace servers", result.ErrorOutput, StringComparison.Ordinal);
            Assert.DoesNotContain("Unrecognized", result.ErrorOutput, StringComparison.Ordinal);
        }

        [Fact]
        public async Task ServerId_WithNoValue_IsRefusedBeforeAnyNetworkCall()
        {
            // Given
            var (mock, calls) = Tester();

            // When
            var result = await HostOf(mock).RunAsync(["--csv", "--server-id="], TestContext.Current.CancellationToken);

            // Then the argument parser refuses it before NetPace's own check, so no hint is given.
            Assert.Equal(2, result.ExitCode);
            Assert.Empty(calls);
            Assert.Empty(result.Output);
            Assert.Contains("--server-id", result.ErrorOutput, StringComparison.Ordinal);
            Assert.DoesNotContain("Unrecognized", result.ErrorOutput, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("--server-url", "http://named.example/")]
        [InlineData("--provider", "librespeed")]
        public async Task ServerId_WithAnotherWayOfNamingAServer_IsRefusedBeforeAnyTestRuns(string option, string value)
        {
            // Given
            var (mock, calls) = Tester();

            // When
            var result = await HostOf(mock).RunAsync(["--csv", "--server-id", "1234", option, value], TestContext.Current.CancellationToken);

            // Then the refusal is a usage error naming both sides of the conflict.
            Assert.Equal(2, result.ExitCode);
            Assert.Empty(calls);
            Assert.Empty(result.Output);
            Assert.Contains("--server-id", result.ErrorOutput, StringComparison.Ordinal);
            Assert.Contains(option, result.ErrorOutput, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("--server-id", "1234", "1234")]
        [InlineData(null, null, "1111")]
        public async Task CsvAndJson_ForAServerWithAnId_CarryIt(string? option, string? value, string expected)
        {
            // SCENARIO: The server ID is logged

            // Given a server named by ID, and one screening chose from the nearby list.
            string[] route = option is null ? [] : [option, value!];

            // When
            var csv = await HostOf(Tester().mock).RunAsync(["--csv", .. route], TestContext.Current.CancellationToken);
            var json = await HostOf(Tester().mock).RunAsync(["--json", .. route], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(expected, CsvOutput.Field(CsvOutput.Records(csv.Output), "ServerId"));
            using var document = JsonDocument.Parse(json.Output);
            Assert.Equal(int.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), document.RootElement.GetProperty("ServerId").GetInt32());
        }

        [Fact]
        public async Task CsvAndJson_ForAServerNamedByUrl_HaveNoId()
        {
            // Given
            string[] route = ["--server-url", NamedUrl];

            // When
            var csv = await HostOf(Tester().mock).RunAsync(["--csv", .. route], TestContext.Current.CancellationToken);
            var json = await HostOf(Tester().mock).RunAsync(["--json", .. route], TestContext.Current.CancellationToken);

            // Then the CSV cell is empty and the JSON field is left out.
            Assert.Equal(string.Empty, CsvOutput.Field(CsvOutput.Records(csv.Output), "ServerId"));
            using var document = JsonDocument.Parse(json.Output);
            Assert.False(document.RootElement.TryGetProperty("ServerId", out _));
        }

        [Theory]
        [InlineData("servers")]
        [InlineData("servers --latency")]
        [InlineData("servers --fastest")]
        public async Task Servers_ShowEachServersId(string commandLine)
        {
            // Given a nearby list holding two servers with an ID and one without.
            var (mock, _) = Tester(_ =>
            [
                .. nearby,
                new Server { Location = "Unnumbered Village", Sponsor = "Unnumbered Net", Url = "http://unnumbered.example/" },
            ]);

            // When
            var result = await HostOf(mock).RunAsync(commandLine.Split(' '), TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(0, result.ExitCode);
            await Verify(result.Output).UseParameters(commandLine);
        }

        [Theory]
        [InlineData("server-id", "1234", "--server-id", "1234")]
        [InlineData("server-url", null, "--server-url", NamedUrl)]
        [InlineData("auto-latency", "1111", null, null)]
        public async Task Diagnostics_RecordTheRouteAndTheIdWhereThereIsOne(string selection, string? id, string? option, string? value)
        {
            // Given
            var (mock, _) = Tester();
            string[] route = option is null ? [] : [option, value!];

            // When
            var result = await HostOf(mock).RunAsync(["--csv", "--diagnostics", .. route], TestContext.Current.CancellationToken);

            // Then
            var record = Assert.Single(result.DiagnosticOutput.Split('\n'), line => line.Contains("event=server.selected", StringComparison.Ordinal));
            Assert.Contains($"selection={selection}", record, StringComparison.Ordinal);

            if (id is null)
            {
                Assert.DoesNotContain(" id=", record, StringComparison.Ordinal);
            }
            else
            {
                Assert.Contains($" id={id} ", record, StringComparison.Ordinal);
            }
        }
    }
}
