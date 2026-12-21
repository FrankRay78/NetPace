namespace NetPace.Console.Tests;

/// <summary>
/// <c>--server-file</c> names a file listing the servers a run chooses from, in place of Ookla's
/// nearby list: the choice, the name and ID an entry carries, and the failures that stop a run early.
/// </summary>
public sealed partial class NetPaceConsoleTests
{
    public sealed class ServerFile
    {
        /// <summary>
        /// Three entries numbered 1 to 3. The recording tester's screening takes the first, so a
        /// run that measures another can only have been given it by ID.
        /// </summary>
        private const string NumberedEntries =
            """
            [
              { "url": "http://listed1.example/", "name": "Home", "id": 1 },
              { "url": "http://listed2.example/", "name": "Office", "id": 2 },
              { "url": "http://listed3.example/", "name": "Data Centre", "id": 3 }
            ]
            """;

        /// <summary>
        /// The calls a run testing the second of <see cref="NumberedEntries"/> and nothing else makes.
        /// </summary>
        private static readonly string[] secondEntryTested =
        [
            "latency http://listed2.example/",
            "download http://listed2.example/",
            "upload http://listed2.example/",
        ];

        /// <summary>
        /// A temporary path nothing has been written to, fresh on every call.
        /// </summary>
        private static string UnusedTempPath() =>
            Path.Combine(Path.GetTempPath(), $"netpace-servers-{Guid.NewGuid():N}.json");

        /// <summary>
        /// Screening that picks the lowest latency <paramref name="latencyFor"/> gives a candidate.
        /// A candidate it gives <c>null</c> for cannot be reached, so it drops out of selection.
        /// </summary>
        private static Func<IServer[], IProgress<SpeedTestProgress>?, CancellationToken, Task<LatencyTestResult>> ScreeningThatRanks(Func<string, int?> latencyFor) =>
            (servers, _, _) =>
            {
                var fastest = servers
                    .Select(candidate => (Server: candidate, Latency: latencyFor(candidate.Url)))
                    .Where(entry => entry.Latency is not null)
                    .MinBy(entry => entry.Latency);

                if (fastest.Server is null)
                {
                    throw new NoServersAvailableException();
                }

                return Task.FromResult(new LatencyTestResult
                {
                    Server = fastest.Server,
                    LatencyMilliseconds = fastest.Latency!.Value,
                    MinimumLatencyMilliseconds = null,
                    MaximumLatencyMilliseconds = null,
                    JitterMilliseconds = 0
                });
            };

        /// <summary>
        /// A speed tester that measures whatever it is handed, recording every candidate list
        /// screening was given and every time discovery was asked. Screening ranks by latency.
        /// </summary>
        private static (SpeedTestMock mock, List<IServer[]> screened, List<string> discoveries) TesterRanking(Func<string, int?> latencyFor)
        {
            var screened = new List<IServer[]>();
            var discoveries = new List<string>();
            var ranks = ScreeningThatRanks(latencyFor);

            var mock = new SpeedTestMock
            {
                GetServersAsyncFunc = _ =>
                {
                    discoveries.Add(nameof(ISpeedTestService.GetServersAsync));
                    return Task.FromResult(discoveredServers);
                },
                GetFastestServerByLatencyAsyncFunc = (servers, progress, cancellationToken) =>
                {
                    lock (screened)
                    {
                        screened.Add(servers);
                    }

                    return ranks(servers, progress, cancellationToken);
                },
                GetServerLatencyAsyncFunc = (server, _, _) =>
                    Task.FromResult(new LatencyTestResult { Server = server, LatencyMilliseconds = 42, MinimumLatencyMilliseconds = null, MaximumLatencyMilliseconds = null, JitterMilliseconds = 4 }),
                GetServerLatencyByServerUrlAsyncFunc = (url, _, _) =>
                    Task.FromResult(new LatencyTestResult { Server = new Server { Sponsor = Server.UnknownSponsor, Url = url }, LatencyMilliseconds = 42, MinimumLatencyMilliseconds = null, MaximumLatencyMilliseconds = null, JitterMilliseconds = 4 }),
                GetDownloadSpeedAsyncFunc = (_, _, _) => Task.FromResult(ScriptedSpeedTester.Clean(150)),
                GetUploadSpeedAsyncFunc = (_, _, _) => Task.FromResult(ScriptedSpeedTester.Clean(32)),
            };

            return (mock, screened, discoveries);
        }

        private static ServiceCollection ServicesFor(ISpeedTestService speedTester)
        {
            var services = new ServiceCollection();
            services.AddSingleton(speedTester);
            services.AddSingleton<IClock, ClockStub>();
            services.AddSingleton<IWaiter, NoDelayStub>();
            return services;
        }

        private static CommandLineTestHost HostOf(ISpeedTestService speedTester) => GetCommandLineTestHost(ServicesFor(speedTester));

        /// <summary>
        /// A host whose speed tester records every call a run could make before it has a result, so
        /// a test can assert the run never got that far.
        /// </summary>
        private static (CommandLineTestHost host, List<string> serviceCalls) HostRecordingEverything()
        {
            var serviceCalls = new List<string>();

            var speedTester = new SpeedTestMock
            {
                GetServersAsyncFunc = _ =>
                {
                    serviceCalls.Add(nameof(ISpeedTestService.GetServersAsync));
                    return Task.FromResult(discoveredServers);
                },
                GetFastestServerByLatencyAsyncFunc = (_, _, _) =>
                {
                    serviceCalls.Add(nameof(ISpeedTestService.GetFastestServerByLatencyAsync));
                    throw new NotImplementedException(nameof(ISpeedTestService.GetFastestServerByLatencyAsync));
                },
                GetServerLatencyAsyncFunc = (_, _, _) =>
                {
                    serviceCalls.Add(nameof(ISpeedTestService.GetServerLatencyAsync));
                    throw new NotImplementedException(nameof(ISpeedTestService.GetServerLatencyAsync));
                },
                GetServerLatencyByServerUrlAsyncFunc = (_, _, _) =>
                {
                    serviceCalls.Add(nameof(ISpeedTestService.GetServerLatencyAsync));
                    throw new NotImplementedException(nameof(ISpeedTestService.GetServerLatencyAsync));
                },
            };

            return (HostOf(speedTester), serviceCalls);
        }

        [Fact]
        public async Task A_ServerFile_IsChosenFromInsteadOfAskingDiscovery()
        {
            // SCENARIO: A fixed list is used instead of discovery

            // Given a file naming three reachable servers, none of them in the list discovery
            // would have offered.
            using var file = new TempServerFile(
                """
                [
                  { "url": "http://listed1.example/" },
                  { "url": "http://listed2.example/" },
                  { "url": "http://listed3.example/" }
                ]
                """);

            var (mock, screened, discoveries) = TesterRanking(url => url.Contains("listed2", StringComparison.Ordinal) ? 10 : 90);

            // When
            var result = await HostOf(mock).RunAsync(["--csv", "--server-file", file.Path], TestContext.Current.CancellationToken);

            // Then the three listed servers are the candidates, discovery was never asked, and the
            // result is one of them.
            Assert.Equal(0, result.ExitCode);
            Assert.Empty(discoveries);
            Assert.Equal(
                ["http://listed1.example/", "http://listed2.example/", "http://listed3.example/"],
                Assert.Single(screened).Select(server => server.Url).Order());
            Assert.Contains("http://listed2.example/", result.Output, StringComparison.Ordinal);
        }

        [Fact]
        public async Task TheFastestReachableEntry_IsTheOneTested()
        {
            // SCENARIO: The fastest entry in the file is chosen

            // Given a file naming a slow and a fast reachable server.
            using var file = new TempServerFile(
                """
                [{ "url": "http://slow.example/" }, { "url": "http://fast.example/" }]
                """);

            var (mock, _, _) = TesterRanking(url => url.Contains("fast", StringComparison.Ordinal) ? 9 : 120);

            // When
            var result = await HostOf(mock).RunAsync(["--csv", "--server-file", file.Path], TestContext.Current.CancellationToken);

            // Then the fast one is what was tested.
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("http://fast.example/", result.Output, StringComparison.Ordinal);
            Assert.DoesNotContain("http://slow.example/", result.Output, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("--csv")]
        [InlineData("--json")]
        public async Task AnEntrysName_IsShownWhereverTheSponsorIs(string outputFormat)
        {
            // SCENARIO: An entry's name is shown as its sponsor

            // Given a file whose only entry is a self-hosted LibreSpeed server the user has named.
            using var file = new TempServerFile(
                """
                [{ "url": "http://pi.local:8080/", "name": "Home Pi" }]
                """);

            var (mock, _, _) = TesterRanking(_ => 11);

            // When the run tests it as a LibreSpeed server.
            var result = await HostOf(mock).RunAsync(Invocation(outputFormat, "--provider", "librespeed", "--server-file", file.Path), TestContext.Current.CancellationToken);

            // Then the name the user chose is what the output calls the server, in place of the
            // placeholder a server named by URL alone carries.
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("Home Pi", result.Output, StringComparison.Ordinal);
            Assert.DoesNotContain(Server.UnknownSponsor, result.Output, StringComparison.Ordinal);
        }

        [Fact]
        public async Task AnEntrysName_IsShownOnTheScreenAPersonWatches()
        {
            // Given the same named entry, and a run at a terminal, which is the only destination
            // default output names the server on at all.
            using var file = new TempServerFile(
                """
                [{ "url": "http://pi.local:8080/", "name": "Home Pi" }]
                """);

            var (mock, _, _) = TesterRanking(_ => 11);

            var services = new ServiceCollection();
            services.AddSingleton<ISpeedTestService>(mock);
            services.AddSingleton<IClock, ClockStub>();
            services.AddSingleton<IWaiter, NoDelayStub>();

            // When
            var result = await GetInteractiveCommandLineTestHost(services).RunAsync(["--server-file", file.Path], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("Home Pi", result.Output, StringComparison.Ordinal);
        }

        [Fact]
        public async Task AnEntryWithNoName_ShowsTheSamePlaceholderAsAServerNamedByUrl()
        {
            // Given one file entry carrying no name, and the same server named with --server-url.
            using var file = new TempServerFile(
                """
                [{ "url": "http://pi.local:8080/" }]
                """);

            var (listed, _, _) = TesterRanking(_ => 11);
            var (named, _, _) = TesterRanking(_ => 11);

            // When each run is asked for.
            var fromFile = await HostOf(listed).RunAsync(["--csv", "--server-file", file.Path], TestContext.Current.CancellationToken);
            var fromUrl = await HostOf(named).RunAsync(["--csv", "--server-url", "http://pi.local:8080/"], TestContext.Current.CancellationToken);

            // Then the unnamed entry reads as the named server does: whatever the placeholder is,
            // the two agree on it.
            Assert.Equal(0, fromFile.ExitCode);
            Assert.Equal(fromUrl.Output, fromFile.Output);
        }

        [Fact]
        public async Task AnEntryWithNoUrl_FailsTheRunBeforeAnythingIsContacted()
        {
            // SCENARIO: An invalid entry fails the run before testing

            // Given a file whose second of three entries has no url field.
            using var file = new TempServerFile(
                """
                [
                  { "url": "http://listed1.example/" },
                  { "name": "Nameless" },
                  { "url": "http://listed3.example/" }
                ]
                """);

            var (host, serviceCalls) = HostRecordingEverything();

            // When
            var result = await host.RunAsync(["--csv", "--server-file", file.Path], TestContext.Current.CancellationToken);

            // Then nothing was contacted, the run exits non-zero, and the message names the file
            // and points at the entry that is wrong.
            Assert.Empty(serviceCalls);
            Assert.NotEqual(0, result.ExitCode);
            Assert.Empty(result.Output);
            Assert.Contains(file.Path, result.ErrorOutput, StringComparison.Ordinal);
            Assert.Contains("entry 2", result.ErrorOutput, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task AnEntryWithAnUnexpectedField_FailsTheRunNamingThatField()
        {
            // Given a file whose entry carries a field that is neither url nor name.
            using var file = new TempServerFile(
                """
                [{ "url": "http://listed1.example/", "sponsor": "Someone" }]
                """);

            var (host, serviceCalls) = HostRecordingEverything();

            // When
            var result = await host.RunAsync(["--csv", "--server-file", file.Path], TestContext.Current.CancellationToken);

            // Then the run fails before contacting anything, and the field the user wrote is what
            // the message names, so they can find it in their own file.
            Assert.Empty(serviceCalls);
            Assert.NotEqual(0, result.ExitCode);
            Assert.Contains(file.Path, result.ErrorOutput, StringComparison.Ordinal);
            Assert.Contains("sponsor", result.ErrorOutput, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("", "is empty")]
        [InlineData("   \n", "is empty")]
        [InlineData("[]", "lists no servers")]
        [InlineData("{ \"url\": \"http://listed1.example/\" }", "must hold a JSON array")]
        [InlineData("[{ \"url\": \"http://listed1.example/\" },", "is not valid JSON")]
        [InlineData("not json at all", "is not valid JSON")]
        [InlineData("[\"http://listed1.example/\"]", "is not a server")]
        [InlineData("[{ \"url\": 8080 }]", "something other than text")]
        [InlineData("[{ \"url\": \"http://a.example/\", \"url\": \"http://b.example/\" }]", "more than once")]
        [InlineData("[{ \"url\": \"http://a.example/\", \"name\": 5 }]", "something other than text")]
        [InlineData("[{ \"url\": \"http://a.example/\", \"name\": null }]", "something other than text")]
        [InlineData("[{ \"url\": \"http://a.example/\", \"name\": \"A\", \"name\": \"B\" }]", "more than once")]
        [InlineData("[{ \"url\": \"http://a.example/\", \"id\": \"1234\" }]", "\"id\" as something other than a whole number")]
        [InlineData("[{ \"url\": \"http://a.example/\", \"id\": 1.5 }]", "\"id\" as something other than a whole number")]
        [InlineData("[{ \"url\": \"http://a.example/\", \"id\": null }]", "\"id\" as something other than a whole number")]
        [InlineData("[{ \"url\": \"http://a.example/\", \"id\": 99999999999 }]", "\"id\" as something other than a whole number")]
        [InlineData("[{ \"url\": \"http://a.example/\", \"id\": 1, \"id\": 2 }]", "\"id\" more than once")]
        public async Task AMalformedServerFile_FailsTheRunBeforeAnythingIsContacted(string json, string cause)
        {
            // Given a file that is not a list of server entries: empty, not JSON, not a list, or a
            // list of something other than an entry.
            using var file = new TempServerFile(json);

            var (host, serviceCalls) = HostRecordingEverything();

            // When
            var result = await host.RunAsync(["--csv", "--server-file", file.Path], TestContext.Current.CancellationToken);

            // Then nothing was contacted, the run exits 1 whichever way the file is malformed, and
            // the message names the file so the user knows which one to go and look at.
            Assert.Empty(serviceCalls);
            Assert.Equal(1, result.ExitCode);
            Assert.Empty(result.Output);
            Assert.Contains(file.Path, result.ErrorOutput, StringComparison.Ordinal);
            Assert.Contains(cause, result.ErrorOutput, StringComparison.Ordinal);
        }

        [Fact]
        public async Task AnUnreadableServerFile_FailsTheRunBeforeAnythingIsContacted()
        {
            // Given a path naming a directory, which is readable but is not a file to read from.
            var path = UnusedTempPath();
            System.IO.Directory.CreateDirectory(path);

            var (host, serviceCalls) = HostRecordingEverything();

            try
            {
                // When
                var result = await host.RunAsync(["--csv", "--server-file", path], TestContext.Current.CancellationToken);

                // Then
                Assert.Empty(serviceCalls);
                Assert.NotEqual(0, result.ExitCode);
                Assert.Empty(result.Output);
                Assert.Contains(path, result.ErrorOutput, StringComparison.Ordinal);
                Assert.Contains("could not be read", result.ErrorOutput, StringComparison.Ordinal);
            }
            finally
            {
                System.IO.Directory.Delete(path);
            }
        }

        [Fact]
        public async Task AnEntryWhoseValuesAreBlank_ReachesSelectionRatherThanBeingRefused()
        {
            // Given a file whose first entry gives a blank url and name, and whose second names a
            // reachable server.
            using var file = new TempServerFile(
                """
                [{ "url": "", "name": "" }, { "url": "http://reachable.example/" }]
                """);

            var (mock, screened, _) = TesterRanking(url => url.Length == 0 ? null : 12);

            // When
            var result = await HostOf(mock).RunAsync(["--csv", "--server-file", file.Path], TestContext.Current.CancellationToken);

            // Then the blank entry was carried to screening, where it lost as an unreachable server
            // does, and the run measured the entry that answered.
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(
                ["", "http://reachable.example/"],
                Assert.Single(screened).Select(server => server.Url).Order());
            Assert.Contains("http://reachable.example/", result.Output, StringComparison.Ordinal);
        }

        [Fact]
        public async Task AMissingServerFile_FailsTheRunBeforeAnythingIsContacted()
        {
            // Given a path no file was written to.
            var path = UnusedTempPath();
            var (host, serviceCalls) = HostRecordingEverything();

            // When
            var result = await host.RunAsync(["--csv", "--server-file", path], TestContext.Current.CancellationToken);

            // Then
            Assert.Empty(serviceCalls);
            Assert.NotEqual(0, result.ExitCode);
            Assert.Empty(result.Output);
            Assert.Contains(path, result.ErrorOutput, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public async Task ABlankServerFile_IsRefused(string blank)
        {
            // Given --server-file given a value that names no path.
            var (host, serviceCalls) = HostRecordingEverything();

            // When
            var result = await host.RunAsync(["--csv", "--server-file", blank], TestContext.Current.CancellationToken);

            // Then it is refused naming the option, rather than quietly falling back to discovery:
            // the user asked for a file and would get an answer about another set of servers.
            Assert.Empty(serviceCalls);
            Assert.NotEqual(0, result.ExitCode);
            Assert.Contains("--server-file", result.ErrorOutput, StringComparison.Ordinal);
        }

        [Fact]
        public async Task AnUnreachableEntry_LosesToAReachableOne()
        {
            // SCENARIO: Unreachable entries lose, as today

            // Given a file whose first entry cannot be reached and whose second can.
            using var file = new TempServerFile(
                """
                [{ "url": "http://unreachable.example/" }, { "url": "http://reachable.example/" }]
                """);

            var (mock, _, _) = TesterRanking(url => url.Contains("reachable.example", StringComparison.Ordinal) && !url.Contains("unreachable", StringComparison.Ordinal) ? 30 : null);

            // When
            var result = await HostOf(mock).RunAsync(["--csv", "--server-file", file.Path], TestContext.Current.CancellationToken);

            // Then the reachable entry is tested and the run succeeds.
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("http://reachable.example/", result.Output, StringComparison.Ordinal);
        }

        [Fact]
        public async Task NoReachableEntry_FailsAsNoDiscoveredServerDoes()
        {
            // Given a file none of whose entries can be reached, and a discovery run in which
            // none of the discovered servers can be reached either.
            using var file = new TempServerFile(
                """
                [{ "url": "http://unreachable1.example/" }, { "url": "http://unreachable2.example/" }]
                """);

            var (listed, _, _) = TesterRanking(_ => null);
            var (discovered, _, _) = TesterRanking(_ => null);

            // When each run is asked for.
            var fromFile = await HostOf(listed).RunAsync(["--csv", "--server-file", file.Path], TestContext.Current.CancellationToken);
            var fromDiscovery = await HostOf(discovered).RunAsync(["--csv"], TestContext.Current.CancellationToken);

            // Then the user is told the same thing either way: a curated list that nothing answers
            // on is the same dead end as a discovered one.
            Assert.Equal(fromDiscovery.ExitCode, fromFile.ExitCode);
            Assert.Equal(fromDiscovery.ErrorOutput, fromFile.ErrorOutput);
        }

        [Fact]
        public async Task EveryIterationOfARepeatedRun_ChoosesFromTheSameEntries()
        {
            // Given a file naming two servers, and three tests asked for.
            using var file = new TempServerFile(
                """
                [{ "url": "http://listed1.example/" }, { "url": "http://listed2.example/" }]
                """);

            var (mock, screened, discoveries) = TesterRanking(url => url.Contains("listed2", StringComparison.Ordinal) ? 10 : 90);

            // When
            var result = await HostOf(mock).RunAsync(["--csv", "--count", "3", "--server-file", file.Path], TestContext.Current.CancellationToken);

            // Then every test chose from the file's own entries, and none of them asked discovery.
            Assert.Equal(0, result.ExitCode);
            Assert.Empty(discoveries);
            Assert.Equal(3, screened.Count);
            Assert.All(screened, candidates => Assert.Equal(
                ["http://listed1.example/", "http://listed2.example/"],
                candidates.Select(server => server.Url).Order()));
        }

        [Fact]
        public async Task WithLatencySkipped_TheFirstEntryListedIsUsed()
        {
            // Given a file whose first entry is not the fastest, and a run with no latency test to
            // rank the entries by.
            using var file = new TempServerFile(
                """
                [{ "url": "http://listed1.example/" }, { "url": "http://listed2.example/" }]
                """);

            var (mock, screened, discoveries) = TesterRanking(url => url.Contains("listed2", StringComparison.Ordinal) ? 10 : 90);

            // When
            var result = await HostOf(mock).RunAsync(["--csv", "--no-latency", "--server-file", file.Path], TestContext.Current.CancellationToken);

            // Then the first server listed is the one tested, nothing was screened to get there,
            // and discovery was not asked.
            Assert.Equal(0, result.ExitCode);
            Assert.Empty(discoveries);
            Assert.Empty(screened);
            Assert.Contains("http://listed1.example/", result.Output, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("http://named.example/")]
        [InlineData("   ")]
        public async Task AServerFileAndAServerUrlTogether_AreRefused(string serverUrl)
        {
            // Given a valid file and a server named outright, two answers to the same question,
            // even where the one named is blank and so names no server the run could test.
            using var file = new TempServerFile(
                """
                [{ "url": "http://listed1.example/" }]
                """);

            var (host, serviceCalls) = HostRecordingEverything();

            // When
            var result = await host.RunAsync(["--csv", "--server-file", file.Path, "--server-url", serverUrl], TestContext.Current.CancellationToken);

            // Then the run is refused before contacting anything as a usage error, naming both
            // options so the user knows which pair is in conflict.
            Assert.Empty(serviceCalls);
            Assert.Equal(2, result.ExitCode);
            Assert.Contains("--server-file", result.ErrorOutput, StringComparison.Ordinal);
            Assert.Contains("--server-url", result.ErrorOutput, StringComparison.Ordinal);
        }

        [Fact]
        public async Task ALibreSpeedRun_IsSatisfiedByAServerFileAlone()
        {
            // Given a LibreSpeed run whose servers come from a file rather than from --server-url,
            // which is the only way it could name one before.
            using var file = new TempServerFile(
                """
                [{ "url": "http://pi.local:8080/", "name": "Home Pi" }]
                """);

            var (mock, _, _) = TesterRanking(_ => 11);

            // When
            var result = await HostOf(mock).RunAsync(["--csv", "--provider", "librespeed", "--server-file", file.Path], TestContext.Current.CancellationToken);

            // Then the run goes ahead rather than being refused for having no server named.
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("http://pi.local:8080/", result.Output, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData(1234)]
        [InlineData(1)]
        [InlineData(int.MaxValue)]
        public async Task AnEntrysId_IsRecordedAsWrittenWithoutLookingAnythingUp(int id)
        {
            // Given a file whose entry gives an ID of the user's own choosing.
            using var file = new TempServerFile($$"""[{ "url": "http://listed1.example/", "id": {{id}} }]""");

            var (mock, _, discoveries) = TesterRanking(_ => 11);

            // When
            var csv = await HostOf(mock).RunAsync(["--csv", "--server-file", file.Path], TestContext.Current.CancellationToken);
            var json = await HostOf(mock).RunAsync(["--json", "--server-file", file.Path], TestContext.Current.CancellationToken);

            // Then both formats record it, and Ookla's list was never asked about it.
            Assert.Equal(0, csv.ExitCode);
            Assert.Empty(discoveries);
            Assert.Equal(
                id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                CsvOutput.Field(CsvOutput.Records(csv.Output), "ServerId"));
            Assert.Contains($"\"ServerId\":{id},", json.Output, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("--csv")]
        [InlineData("--json")]
        public async Task ALibreSpeedEntrysId_IsRecordedWhenNotPickedById(string format)
        {
            // Given a LibreSpeed server given an ID, in a run that picks nothing by ID.
            using var file = new TempServerFile(
                """
                [{ "url": "http://pi.local:8080/", "id": 7 }]
                """);

            var (mock, _, _) = TesterRanking(_ => 11);

            // When
            var result = await HostOf(mock).RunAsync([format, "--provider", "librespeed", "--server-file", file.Path], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(7, ServerIdIn(format, result.Output));
        }

        /// <summary>
        /// A speed tester recording every call the run makes, by name and server URL.
        /// </summary>
        private static (SpeedTestMock mock, List<string> calls) TesterRecordingCalls()
        {
            var calls = new List<string>();

            LatencyTestResult Measured(IServer server) =>
                new() { Server = server, LatencyMilliseconds = 42, MinimumLatencyMilliseconds = null, MaximumLatencyMilliseconds = null, JitterMilliseconds = 4 };

            var mock = new SpeedTestMock
            {
                GetServersAsyncFunc = _ =>
                {
                    calls.Add("discover");
                    return Task.FromResult(discoveredServers);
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

        /// <summary>
        /// The <c>ServerId</c> a CSV or JSON result carries.
        /// </summary>
        private static int ServerIdIn(string format, string output)
        {
            if (format == "--csv")
            {
                return int.Parse(CsvOutput.Field(CsvOutput.Records(output), "ServerId"), System.Globalization.CultureInfo.InvariantCulture);
            }

            using var document = System.Text.Json.JsonDocument.Parse(output);
            return document.RootElement.GetProperty("ServerId").GetInt32();
        }

        [Theory]
        [InlineData("--csv")]
        [InlineData("--json")]
        public async Task ServerId_WithAServerFile_TestsThatEntryUnscreened(string format)
        {
            // SCENARIO: A server-file entry is picked by ID

            // Given
            using var file = new TempServerFile(NumberedEntries);
            var (mock, calls) = TesterRecordingCalls();

            // When
            var result = await HostOf(mock).RunAsync([format, "--server-file", file.Path, "--server-id", "2"], TestContext.Current.CancellationToken);

            // Then only the entry with that ID is contacted, and the result names it.
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(secondEntryTested, calls);
            Assert.Contains("Office", result.Output, StringComparison.Ordinal);
            Assert.Contains("http://listed2.example/", result.Output, StringComparison.Ordinal);
            Assert.Equal(2, ServerIdIn(format, result.Output));
        }

        [Fact]
        public async Task ServerId_WithAServerFileAtATerminal_NamesTheEntry()
        {
            // SCENARIO: A server-file entry is picked by ID

            // Given
            using var file = new TempServerFile(NumberedEntries);
            var (mock, calls) = TesterRecordingCalls();

            // When
            var result = await GetInteractiveCommandLineTestHost(ServicesFor(mock)).RunAsync(["--server-file", file.Path, "--server-id", "2"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(secondEntryTested, calls);
            Assert.Contains("Office", result.Output, StringComparison.Ordinal);
            Assert.Contains("http://listed2.example/", result.Output, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("--csv")]
        [InlineData("--json")]
        [InlineData("--simple")]
        [InlineData("--minimal")]
        [InlineData("--no-latency")]
        public async Task ServerId_NotInTheServerFile_RunsNoTestAndExitsOne(string option)
        {
            // SCENARIO: An ID missing from the server file is refused

            // Given
            using var file = new TempServerFile(NumberedEntries);
            var (mock, calls) = TesterRecordingCalls();

            // When
            var result = await HostOf(mock).RunAsync([option, "--server-file", file.Path, "--server-id", "9"], TestContext.Current.CancellationToken);

            // Then nothing is contacted or written, and the user is sent to the file rather than
            // to Ookla's nearby list.
            Assert.Equal(1, result.ExitCode);
            Assert.Empty(calls);
            Assert.Empty(result.Output);
            Assert.Contains("Server 9", result.ErrorOutput, StringComparison.Ordinal);
            Assert.Contains(file.Path, result.ErrorOutput, StringComparison.Ordinal);
            Assert.DoesNotContain("netpace servers", result.ErrorOutput, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("--csv")]
        [InlineData("--json")]
        public async Task ServerId_WithALibreSpeedServerFile_TestsThatEntryAndRecordsItsId(string format)
        {
            // SCENARIO: A LibreSpeed server-file entry is picked by ID

            // Given
            using var file = new TempServerFile(NumberedEntries);
            var (mock, calls) = TesterRecordingCalls();

            // When
            var result = await HostOf(mock).RunAsync([format, "--provider", "librespeed", "--server-file", file.Path, "--server-id", "2"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(secondEntryTested, calls);
            Assert.Equal(2, ServerIdIn(format, result.Output));
        }

        [Fact]
        public async Task ServerId_SharedByTwoEntries_PicksTheFirstOfThem()
        {
            // SCENARIO: The first of two entries sharing an ID is picked

            // Given
            using var file = new TempServerFile(
                """
                [
                  { "url": "http://listed1.example/", "id": 1 },
                  { "url": "http://listed2.example/", "id": 4 },
                  { "url": "http://listed3.example/", "id": 4 }
                ]
                """);
            var (mock, calls) = TesterRecordingCalls();

            // When
            var result = await HostOf(mock).RunAsync(["--csv", "--server-file", file.Path, "--server-id", "4"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(secondEntryTested, calls);
        }

        [Fact]
        public async Task ServerId_WithAServerFileAndNoLatency_StillTestsThatEntry()
        {
            // Given
            using var file = new TempServerFile(NumberedEntries);
            var (mock, calls) = TesterRecordingCalls();

            // When
            var result = await HostOf(mock).RunAsync(["--csv", "--no-latency", "--server-file", file.Path, "--server-id", "2"], TestContext.Current.CancellationToken);

            // Then the named entry is tested rather than the first listed.
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(["download http://listed2.example/", "upload http://listed2.example/"], calls);
        }

        [Fact]
        public async Task ServerId_WithAServerFileAndAServerUrl_IsRefused()
        {
            // Given
            using var file = new TempServerFile(NumberedEntries);
            var (host, serviceCalls) = HostRecordingEverything();

            // When
            var result = await host.RunAsync(["--csv", "--server-file", file.Path, "--server-id", "2", "--server-url", "http://named.example/"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(2, result.ExitCode);
            Assert.Empty(serviceCalls);
            Assert.Contains("--server-url", result.ErrorOutput, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("--server-id=abc", true)]
        [InlineData("--server-id=0", true)]
        [InlineData("--server-id=0", false)]
        public async Task ServerId_ThatIsNotAnIdWithAServerFile_PointsAtTheFilesIds(string serverId, bool fileFirst)
        {
            // Given
            using var file = new TempServerFile(NumberedEntries);
            var (host, serviceCalls) = HostRecordingEverything();
            string[] fileOption = ["--server-file", file.Path];

            // When, with the two options in either order
            var result = await host.RunAsync(fileFirst ? ["--csv", .. fileOption, serverId] : ["--csv", serverId, .. fileOption], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(2, result.ExitCode);
            Assert.Empty(serviceCalls);
            Assert.Contains("--server-id", result.ErrorOutput, StringComparison.Ordinal);
            Assert.Contains("\"id\"", result.ErrorOutput, StringComparison.Ordinal);
            Assert.Contains(file.Path, result.ErrorOutput, StringComparison.Ordinal);
            Assert.DoesNotContain("netpace servers", result.ErrorOutput, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("ookla", "0")]
        [InlineData("ookla", "-1")]
        [InlineData("ookla", "\"5\"")]
        [InlineData("librespeed", "0")]
        [InlineData("librespeed", "-1")]
        [InlineData("librespeed", "\"5\"")]
        public async Task AnEntrysIdThatIsNotOneOrMore_FailsTheRunNamingTheEntry(string provider, string id)
        {
            // Given a file whose second entry gives something that is not an ID.
            using var file = new TempServerFile(
                $$"""
                [{ "url": "http://listed1.example/", "id": 1 }, { "url": "http://listed2.example/", "id": {{id}} }]
                """);

            var (host, serviceCalls) = HostRecordingEverything();

            // When
            var result = await host.RunAsync(["--csv", "--provider", provider, "--server-file", file.Path], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(1, result.ExitCode);
            Assert.Empty(serviceCalls);
            Assert.Empty(result.Output);
            Assert.Contains(file.Path, result.ErrorOutput, StringComparison.Ordinal);
            Assert.Contains("Entry 2", result.ErrorOutput, StringComparison.Ordinal);
            Assert.Contains("\"id\"", result.ErrorOutput, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Help_AdvertisesTheServerFileOption()
        {
            // Given
            var (host, _) = HostRecordingEverything();

            // When
            var result = await host.RunAsync(["--help"], TestContext.Current.CancellationToken);

            // Then the option a user has to discover from --help is in it.
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("--server-file", result.Output, StringComparison.Ordinal);
        }

        /// <summary>
        /// A server file written as given rather than composed, so a test can hand the reader
        /// whatever it wants to, and deleted when the test finishes.
        /// </summary>
        private sealed class TempServerFile : IDisposable
        {
            public TempServerFile(string json)
            {
                Path = UnusedTempPath();
                System.IO.File.WriteAllText(Path, json);
            }

            public string Path { get; }

            public void Dispose()
            {
                if (System.IO.File.Exists(Path))
                {
                    System.IO.File.Delete(Path);
                }
            }
        }
    }
}
