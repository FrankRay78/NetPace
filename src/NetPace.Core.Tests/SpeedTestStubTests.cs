using System.Diagnostics;
using NetPace.Core.Clients.Testing;

namespace NetPace.Core.Tests;

// SCENARIO: The stub reports its documented values
// SCENARIO: The stub's URL-named server matches the real provider's shape
public sealed class SpeedTestStubTests
{
    private const int DelayMilliseconds = 20;

    // Task.Delay fires on the runtime's coarse timer, so one pause can end a fraction of a millisecond
    // short by the Stopwatch's clock, and ElapsedMilliseconds truncates it to a whole millisecond less.
    // A millisecond per pause absorbs that and still fails a stub that pauses once instead of before
    // every report.
    private const int TimerSlackMilliseconds = 1;

    /// <summary>
    /// Each way a caller can ask the stub for the latency of a server it already holds.
    /// </summary>
    public static TheoryData<string, Func<ISpeedTestService, IServer, IProgress<LatencyTestProgress>, Task<LatencyTestResult>>> LatencyByServerOverloads => new()
    {
        { "server", (stub, server, _) => stub.GetServerLatencyAsync(server) },
        { "server, progress", (stub, server, progress) => stub.GetServerLatencyAsync(server, progress) },
        { "server, progress, diagnostics", (stub, server, progress) => stub.GetServerLatencyAsync(server, progress, null) },
    };

    /// <summary>
    /// Each way a caller can ask the stub for the latency of a server named by URL.
    /// </summary>
    public static TheoryData<string, Func<ISpeedTestService, string, IProgress<LatencyTestProgress>, Task<LatencyTestResult>>> LatencyByUrlOverloads => new()
    {
        { "url", (stub, url, _) => stub.GetServerLatencyAsync(url) },
        { "url, progress", (stub, url, progress) => stub.GetServerLatencyAsync(url, progress) },
        { "url, progress, diagnostics", (stub, url, progress) => stub.GetServerLatencyAsync(url, progress, null) },
    };

    /// <summary>
    /// Each way a caller can ask the stub to screen a list of candidates.
    /// </summary>
    public static TheoryData<string, Func<ISpeedTestService, IServer[], IProgress<SpeedTestProgress>, Task<LatencyTestResult>>> ScreeningOverloads => new()
    {
        { "servers", (stub, servers, _) => stub.GetFastestServerByLatencyAsync(servers) },
        { "servers, progress", (stub, servers, progress) => stub.GetFastestServerByLatencyAsync(servers, progress) },
        { "servers, progress, diagnostics", (stub, servers, progress) => stub.GetFastestServerByLatencyAsync(servers, progress, null) },
    };

    /// <summary>
    /// Each way a caller can ask the stub to measure a download, then an upload.
    /// </summary>
    public static TheoryData<string, Func<ISpeedTestService, IServer, IProgress<SpeedTestProgress>, Task<SpeedTestResult>>> DownloadOverloads => new()
    {
        { "server", (stub, server, _) => stub.GetDownloadSpeedAsync(server) },
        { "server, progress", (stub, server, progress) => stub.GetDownloadSpeedAsync(server, progress) },
        { "server, progress, diagnostics", (stub, server, progress) => stub.GetDownloadSpeedAsync(server, progress, null) },
    };

    public static TheoryData<string, Func<ISpeedTestService, IServer, IProgress<SpeedTestProgress>, Task<SpeedTestResult>>> UploadOverloads => new()
    {
        { "server", (stub, server, _) => stub.GetUploadSpeedAsync(server) },
        { "server, progress", (stub, server, progress) => stub.GetUploadSpeedAsync(server, progress) },
        { "server, progress, diagnostics", (stub, server, progress) => stub.GetUploadSpeedAsync(server, progress, null) },
    };

    [Fact]
    public async Task GetServersAsync_TheStub_ReturnsItsThreeDocumentedServers()
    {
        // Given
        var stub = new SpeedTestStub();

        // When
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // Then
        Assert.Equal(3, servers.Length);
        Assert.Equal(["Location 1", "Location 2", "Location 3"], servers.Select(server => server.Location));
        Assert.Equal(["Test Sponsor 1", "Test Sponsor 2", "Test Sponsor 3"], servers.Select(server => server.Sponsor));
        Assert.Equal(["http://test1.com", "http://test2.com", "http://test3.com"], servers.Select(server => server.Url));
    }

    [Fact]
    public async Task GetServersAsync_CalledTwice_ReturnsTheSameServers()
    {
        // Given
        var stub = new SpeedTestStub();

        // When
        var first = await stub.GetServersAsync(TestContext.Current.CancellationToken);
        var second = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // Then a consumer can measure the same server twice and compare the two runs.
        Assert.Equal(first.Select(server => server.Url), second.Select(server => server.Url));
    }

    [Theory]
    [MemberData(nameof(LatencyByServerOverloads))]
    public async Task GetServerLatencyAsync_EachOverload_ReportsOneHundredMillisecondsPerServerNumber(string overload, Func<ISpeedTestService, IServer, IProgress<LatencyTestProgress>, Task<LatencyTestResult>> measure)
    {
        // Given
        Assert.NotNull(overload);
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // When
        var results = new List<LatencyTestResult>();
        foreach (IServer server in servers)
        {
            results.Add(await measure(stub, server, new NullProgress<LatencyTestProgress>()));
        }

        // Then
        Assert.Equal([100, 200, 300], results.Select(result => result.LatencyMilliseconds));
        Assert.Equal(servers.Select(server => server.Url), results.Select(result => result.Server.Url));
    }

    [Theory]
    [MemberData(nameof(LatencyByServerOverloads))]
    public async Task GetServerLatencyAsync_EachOverload_ReportsTenMillisecondsOfJitterPerServerNumber(string overload, Func<ISpeedTestService, IServer, IProgress<LatencyTestProgress>, Task<LatencyTestResult>> measure)
    {
        // SCENARIO: Test doubles report jitter

        // Given
        Assert.NotNull(overload);
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // When
        var results = new List<LatencyTestResult>();
        foreach (IServer server in servers)
        {
            results.Add(await measure(stub, server, new NullProgress<LatencyTestProgress>()));
        }

        // Then a consumer testing against the stub has a known jitter to show or threshold on, and
        // one that scales with the server number as the latency does.
        Assert.Equal([10, 20, 30], results.Select(result => result.JitterMilliseconds));
    }

    [Theory]
    [MemberData(nameof(ScreeningOverloads))]
    public async Task GetFastestServerByLatencyAsync_EachOverload_ReportsTheWinnersJitter(string overload, Func<ISpeedTestService, IServer[], IProgress<SpeedTestProgress>, Task<LatencyTestResult>> screen)
    {
        // SCENARIO: Test doubles report jitter

        // Given
        Assert.NotNull(overload);
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // When
        var result = await screen(stub, servers, new NullProgress<SpeedTestProgress>());

        // Then screening reports the same jitter the winner reports when measured, so a consumer is
        // not shown two different figures for one run.
        var measured = await stub.GetServerLatencyAsync(result.Server, TestContext.Current.CancellationToken);
        Assert.Equal(measured.JitterMilliseconds, result.JitterMilliseconds);
        Assert.Equal(10, result.JitterMilliseconds);
    }

    [Theory]
    [MemberData(nameof(LatencyByServerOverloads))]
    public async Task GetServerLatencyAsync_AServerTheStubDoesNotHold_ReportsOneThousandMilliseconds(string overload, Func<ISpeedTestService, IServer, IProgress<LatencyTestProgress>, Task<LatencyTestResult>> measure)
    {
        // Given
        Assert.NotNull(overload);
        var stub = new SpeedTestStub();
        var unknown = new Server { Location = "Elsewhere", Sponsor = "Someone Else", Url = "http://elsewhere.com" };

        // When
        var result = await measure(stub, unknown, new NullProgress<LatencyTestProgress>());

        // Then
        Assert.Equal(1000, result.LatencyMilliseconds);
        Assert.Same(unknown, result.Server);
    }

    [Theory]
    [MemberData(nameof(LatencyByUrlOverloads))]
    public async Task GetServerLatencyAsync_AUrlTheStubHolds_ReportsThatServersLatency(string overload, Func<ISpeedTestService, string, IProgress<LatencyTestProgress>, Task<LatencyTestResult>> measure)
    {
        // Given
        Assert.NotNull(overload);
        var stub = new SpeedTestStub();

        // When
        var result = await measure(stub, "http://test2.com", new NullProgress<LatencyTestProgress>());

        // Then the URL is matched against the stub's own list, so the figure agrees with the one
        // the same server reports when passed directly.
        Assert.Equal(200, result.LatencyMilliseconds);
    }

    [Theory]
    [MemberData(nameof(LatencyByUrlOverloads))]
    public async Task GetServerLatencyAsync_AUrlTheStubDoesNotHold_ReportsOneThousandMilliseconds(string overload, Func<ISpeedTestService, string, IProgress<LatencyTestProgress>, Task<LatencyTestResult>> measure)
    {
        // Given
        Assert.NotNull(overload);
        var stub = new SpeedTestStub();

        // When
        var result = await measure(stub, "http://elsewhere.com", new NullProgress<LatencyTestProgress>());

        // Then
        Assert.Equal(1000, result.LatencyMilliseconds);
    }

    [Theory]
    [MemberData(nameof(LatencyByUrlOverloads))]
    public async Task GetServerLatencyAsync_AServerNamedByUrl_ReportsNoLocation(string overload, Func<ISpeedTestService, string, IProgress<LatencyTestProgress>, Task<LatencyTestResult>> measure)
    {
        // Given
        Assert.NotNull(overload);
        var stub = new SpeedTestStub();

        // When
        var result = await measure(stub, "http://elsewhere.com", new NullProgress<LatencyTestProgress>());

        // Then the server carries the URL asked for and the sponsor placeholder, and nothing
        // stands in for a location the caller never supplied — the shape the real provider builds.
        Assert.Equal("http://elsewhere.com", result.Server.Url);
        Assert.Equal("[Unknown]", result.Server.Sponsor);
        Assert.Empty(result.Server.Location);
    }

    [Theory]
    [MemberData(nameof(ScreeningOverloads))]
    public async Task GetFastestServerByLatencyAsync_EachOverload_WinsTheLowestNumberedCandidateOffered(string overload, Func<ISpeedTestService, IServer[], IProgress<SpeedTestProgress>, Task<LatencyTestResult>> screen)
    {
        // Given
        Assert.NotNull(overload);
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // When
        var result = await screen(stub, [servers[2], servers[1]], new NullProgress<SpeedTestProgress>());

        // Then the winner comes from the candidates offered rather than the stub's own list, and
        // carries the latency that server reports.
        Assert.Equal("http://test2.com", result.Server.Url);
        Assert.Equal(200, result.LatencyMilliseconds);
    }

    [Theory]
    [MemberData(nameof(ScreeningOverloads))]
    public async Task GetFastestServerByLatencyAsync_ASingleCandidate_WinsUnopposed(string overload, Func<ISpeedTestService, IServer[], IProgress<SpeedTestProgress>, Task<LatencyTestResult>> screen)
    {
        // Given a caller that screens one candidate, as a caller naming its own server does.
        Assert.NotNull(overload);
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // When
        var result = await screen(stub, [servers[2]], new NullProgress<SpeedTestProgress>());

        // Then
        Assert.Equal("http://test3.com", result.Server.Url);
        Assert.Equal(300, result.LatencyMilliseconds);
    }

    [Theory]
    [MemberData(nameof(DownloadOverloads))]
    public async Task GetDownloadSpeedAsync_EachOverload_ReportsOneThousandBytesOverOneSecondPerServerNumber(string overload, Func<ISpeedTestService, IServer, IProgress<SpeedTestProgress>, Task<SpeedTestResult>> measure)
    {
        // Given
        Assert.NotNull(overload);
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // When
        var result = await measure(stub, servers[1], new NullProgress<SpeedTestProgress>());

        // Then
        Assert.Equal(1000, result.BytesProcessed);
        Assert.Equal(2000, result.ElapsedMilliseconds);
        Assert.Equal(150, result.RequestsSucceeded);
        Assert.Equal(0, result.RequestsFailed);
    }

    [Theory]
    [MemberData(nameof(UploadOverloads))]
    public async Task GetUploadSpeedAsync_EachOverload_ReportsSevenThousandBytesOverThreeSecondsPerServerNumber(string overload, Func<ISpeedTestService, IServer, IProgress<SpeedTestProgress>, Task<SpeedTestResult>> measure)
    {
        // Given
        Assert.NotNull(overload);
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // When
        var result = await measure(stub, servers[1], new NullProgress<SpeedTestProgress>());

        // Then
        Assert.Equal(7000, result.BytesProcessed);
        Assert.Equal(6000, result.ElapsedMilliseconds);
        Assert.Equal(32, result.RequestsSucceeded);
        Assert.Equal(0, result.RequestsFailed);
    }

    [Theory]
    [MemberData(nameof(DownloadOverloads))]
    public async Task GetDownloadSpeedAsync_AServerTheStubDoesNotHold_ReportsTenSeconds(string overload, Func<ISpeedTestService, IServer, IProgress<SpeedTestProgress>, Task<SpeedTestResult>> measure)
    {
        // Given
        Assert.NotNull(overload);
        var stub = new SpeedTestStub();
        var unknown = new Server { Sponsor = "Someone Else", Url = "http://elsewhere.com" };

        // When
        var result = await measure(stub, unknown, new NullProgress<SpeedTestProgress>());

        // Then
        Assert.Equal(1000, result.BytesProcessed);
        Assert.Equal(10000, result.ElapsedMilliseconds);
    }

    [Theory]
    [MemberData(nameof(UploadOverloads))]
    public async Task GetUploadSpeedAsync_AServerTheStubDoesNotHold_ReportsThirtySeconds(string overload, Func<ISpeedTestService, IServer, IProgress<SpeedTestProgress>, Task<SpeedTestResult>> measure)
    {
        // Given
        Assert.NotNull(overload);
        var stub = new SpeedTestStub();
        var unknown = new Server { Sponsor = "Someone Else", Url = "http://elsewhere.com" };

        // When
        var result = await measure(stub, unknown, new NullProgress<SpeedTestProgress>());

        // Then
        Assert.Equal(7000, result.BytesProcessed);
        Assert.Equal(30000, result.ElapsedMilliseconds);
    }

    [Fact]
    public async Task GetServerLatencyAsync_WithAProgressReceiver_ClimbsToCompletion()
    {
        // Given
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);
        var reported = new List<int>();

        // When
        await stub.GetServerLatencyAsync(servers[0], new SynchronousProgress<LatencyTestProgress>(progress => reported.Add(progress.PercentageComplete)), TestContext.Current.CancellationToken);

        // Then a consumer watching the probe sees it finish.
        Assert.Equal([25, 50, 75, 100], reported);
    }

    [Fact]
    public async Task GetFastestServerByLatencyAsync_WithAProgressReceiver_ClimbsToCompletion()
    {
        // Given
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);
        var reported = new List<int>();

        // When
        await stub.GetFastestServerByLatencyAsync(servers, new SynchronousProgress<SpeedTestProgress>(progress => reported.Add(progress.PercentageComplete)), TestContext.Current.CancellationToken);

        // Then
        Assert.Equal([33, 66, 100], reported);
    }

    [Fact]
    public async Task GetDownloadSpeedAsync_WithAProgressReceiver_ReportsTheSharedClimbTowardsItsResult()
    {
        // Given
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);
        var reported = new List<SpeedTestProgress>();

        // When
        var result = await stub.GetDownloadSpeedAsync(servers[0], new SynchronousProgress<SpeedTestProgress>(reported.Add), TestContext.Current.CancellationToken);

        // Then the reports are the climb every stubbed measurement shares, towards this result.
        Assert.Equal(SpeedTestProgressClimb.Towards(result), reported);
    }

    [Fact]
    public async Task GetUploadSpeedAsync_WithAProgressReceiver_ReportsTheSharedClimbTowardsItsResult()
    {
        // Given
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);
        var reported = new List<SpeedTestProgress>();

        // When
        var result = await stub.GetUploadSpeedAsync(servers[0], new SynchronousProgress<SpeedTestProgress>(reported.Add), TestContext.Current.CancellationToken);

        // Then
        Assert.Equal(SpeedTestProgressClimb.Towards(result), reported);
    }

    [Fact]
    public async Task GetServerLatencyAsync_TheDiagnosticsOverload_ReportsNoRequests()
    {
        // Given the stub fabricates aggregate results rather than issuing requests.
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);
        var diagnostics = new List<RequestDiagnostic>();

        // When
        await stub.GetServerLatencyAsync(servers[0], null, new SynchronousProgress<RequestDiagnostic>(diagnostics.Add), TestContext.Current.CancellationToken);
        await stub.GetServerLatencyAsync("http://test1.com", null, new SynchronousProgress<RequestDiagnostic>(diagnostics.Add), TestContext.Current.CancellationToken);
        await stub.GetFastestServerByLatencyAsync(servers, null, new SynchronousProgress<RequestDiagnostic>(diagnostics.Add), TestContext.Current.CancellationToken);
        await stub.GetDownloadSpeedAsync(servers[0], null, new SynchronousProgress<RequestDiagnostic>(diagnostics.Add), TestContext.Current.CancellationToken);
        await stub.GetUploadSpeedAsync(servers[0], null, new SynchronousProgress<RequestDiagnostic>(diagnostics.Add), TestContext.Current.CancellationToken);

        // Then
        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task GetServerLatencyAsync_TheDiagnosticsOverloadWithoutAProgressReceiver_StillReportsAResult()
    {
        // Given a caller that wants the result and watches neither progress nor requests.
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // When
        var latency = await stub.GetServerLatencyAsync(servers[0], null, null, TestContext.Current.CancellationToken);
        var byUrl = await stub.GetServerLatencyAsync("http://test1.com", null, null, TestContext.Current.CancellationToken);
        var screened = await stub.GetFastestServerByLatencyAsync(servers, null, null, TestContext.Current.CancellationToken);
        var download = await stub.GetDownloadSpeedAsync(servers[0], null, null, TestContext.Current.CancellationToken);
        var upload = await stub.GetUploadSpeedAsync(servers[0], null, null, TestContext.Current.CancellationToken);

        // Then
        Assert.Equal(100, latency.LatencyMilliseconds);
        Assert.Equal(100, byUrl.LatencyMilliseconds);
        Assert.Equal(100, screened.LatencyMilliseconds);
        Assert.Equal(1000, download.BytesProcessed);
        Assert.Equal(7000, upload.BytesProcessed);
    }

    [Fact]
    public async Task GetServerLatencyAsync_AStubBuiltWithADelay_TakesAtLeastThatDelayBeforeEachReport()
    {
        // Given a stub that pauses before each of its four latency reports.
        var stub = new SpeedTestStub(DelayMilliseconds);
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // When
        var stopwatch = Stopwatch.StartNew();
        await stub.GetServerLatencyAsync(servers[0], new NullProgress<LatencyTestProgress>(), TestContext.Current.CancellationToken);
        stopwatch.Stop();

        // Then a consumer can watch a stubbed probe unfold rather than complete instantly.
        const int Reports = 4;
        Assert.True(stopwatch.ElapsedMilliseconds >= Reports * (DelayMilliseconds - TimerSlackMilliseconds), $"expected at least {Reports * (DelayMilliseconds - TimerSlackMilliseconds)}ms across {Reports} reports, took {stopwatch.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task GetDownloadSpeedAsync_AStubBuiltWithADelay_TakesAtLeastThatDelayBeforeEachReport()
    {
        // Given
        var stub = new SpeedTestStub(DelayMilliseconds);
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // When
        var stopwatch = Stopwatch.StartNew();
        await stub.GetDownloadSpeedAsync(servers[0], new NullProgress<SpeedTestProgress>(), TestContext.Current.CancellationToken);
        stopwatch.Stop();

        // Then
        const int Reports = 4;
        Assert.True(stopwatch.ElapsedMilliseconds >= Reports * (DelayMilliseconds - TimerSlackMilliseconds), $"expected at least {Reports * (DelayMilliseconds - TimerSlackMilliseconds)}ms across {Reports} reports, took {stopwatch.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task GetUploadSpeedAsync_AStubBuiltWithADelay_TakesAtLeastThatDelayBeforeEachReport()
    {
        // Given
        var stub = new SpeedTestStub(DelayMilliseconds);
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // When
        var stopwatch = Stopwatch.StartNew();
        await stub.GetUploadSpeedAsync(servers[0], new NullProgress<SpeedTestProgress>(), TestContext.Current.CancellationToken);
        stopwatch.Stop();

        // Then
        const int Reports = 4;
        Assert.True(stopwatch.ElapsedMilliseconds >= Reports * (DelayMilliseconds - TimerSlackMilliseconds), $"expected at least {Reports * (DelayMilliseconds - TimerSlackMilliseconds)}ms across {Reports} reports, took {stopwatch.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task GetFastestServerByLatencyAsync_AStubBuiltWithADelay_TakesAtLeastThatDelayBeforeEachReport()
    {
        // Given
        var stub = new SpeedTestStub(DelayMilliseconds);
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // When
        var stopwatch = Stopwatch.StartNew();
        await stub.GetFastestServerByLatencyAsync(servers, new NullProgress<SpeedTestProgress>(), TestContext.Current.CancellationToken);
        stopwatch.Stop();

        // Then
        const int Reports = 3;
        Assert.True(stopwatch.ElapsedMilliseconds >= Reports * (DelayMilliseconds - TimerSlackMilliseconds), $"expected at least {Reports * (DelayMilliseconds - TimerSlackMilliseconds)}ms across {Reports} reports, took {stopwatch.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task GetServerLatencyAsync_AStubBuiltWithoutADelay_CompletesWithoutPausing()
    {
        // Given the parameterless stub, which a consumer uses when it wants results at once.
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // When
        var stopwatch = Stopwatch.StartNew();
        await stub.GetServerLatencyAsync(servers[0], TestContext.Current.CancellationToken);
        stopwatch.Stop();

        // Then the probe does not pause, so a consumer's suite is not slowed by a stub it asked
        // for no delay from.
        Assert.True(stopwatch.ElapsedMilliseconds < DelayMilliseconds, $"expected no pause, took {stopwatch.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task TheDiagnosticsOverloads_WithAProgressReceiver_StillReportProgressToIt()
    {
        // Given a stub reached through the three-argument overloads, which a consumer uses when it
        // wants diagnostics alongside progress.
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);
        var latencyReports = new List<int>();
        var speedReports = new List<int>();
        var latencyProgress = new SynchronousProgress<LatencyTestProgress>(progress => latencyReports.Add(progress.PercentageComplete));
        var speedProgress = new SynchronousProgress<SpeedTestProgress>(progress => speedReports.Add(progress.PercentageComplete));

        // When
        await stub.GetServerLatencyAsync(servers[0], latencyProgress, null, TestContext.Current.CancellationToken);
        await stub.GetServerLatencyAsync(servers[0].Url, latencyProgress, null, TestContext.Current.CancellationToken);
        await stub.GetFastestServerByLatencyAsync(servers, speedProgress, null, TestContext.Current.CancellationToken);
        await stub.GetDownloadSpeedAsync(servers[0], speedProgress, null, TestContext.Current.CancellationToken);
        await stub.GetUploadSpeedAsync(servers[0], speedProgress, null, TestContext.Current.CancellationToken);

        // Then asking for diagnostics does not cost a consumer the progress it also asked for.
        Assert.Equal([25, 50, 75, 100, 25, 50, 75, 100], latencyReports);
        Assert.Equal([33, 66, 100, 25, 50, 75, 100, 25, 50, 75, 100], speedReports);
    }

    [Fact]
    public async Task TheProgressOverloads_WithANullProgressReceiver_ReportTheirResultsAsTheRealProviderDoes()
    {
        // Given a consumer that passes null where a progress receiver goes, which the real
        // provider treats as no receiver at all.
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // When
        var latency = await stub.GetServerLatencyAsync(servers[0], (IProgress<LatencyTestProgress>?)null, TestContext.Current.CancellationToken);
        var byUrl = await stub.GetServerLatencyAsync("http://test1.com", (IProgress<LatencyTestProgress>?)null, TestContext.Current.CancellationToken);
        var screened = await stub.GetFastestServerByLatencyAsync(servers, (IProgress<SpeedTestProgress>?)null, TestContext.Current.CancellationToken);
        var download = await stub.GetDownloadSpeedAsync(servers[0], (IProgress<SpeedTestProgress>?)null, TestContext.Current.CancellationToken);
        var upload = await stub.GetUploadSpeedAsync(servers[0], (IProgress<SpeedTestProgress>?)null, TestContext.Current.CancellationToken);

        // Then the stub stands in for the provider here too, rather than failing where it would not.
        Assert.Equal(100, latency.LatencyMilliseconds);
        Assert.Equal(100, byUrl.LatencyMilliseconds);
        Assert.Equal(100, screened.LatencyMilliseconds);
        Assert.Equal(1000, download.BytesProcessed);
        Assert.Equal(7000, upload.BytesProcessed);
    }

    [Fact]
    public async Task TheStubsTransfers_ReportTheUnderLoadFigures_ItsDocumentationStates()
    {
        // SCENARIO: Test doubles report under-load figures

        // Given the stub's three servers, whose numbers scale every figure it reports.
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // When a download and an upload run against server 3.
        var download = await stub.GetDownloadSpeedAsync(servers[2], TestContext.Current.CancellationToken);
        var upload = await stub.GetUploadSpeedAsync(servers[2], TestContext.Current.CancellationToken);

        // Then each result carries the under-load figures the stub documents - 150, 120, 200 and
        // 20 ms, times the server number - against the server that was measured.
        foreach (var result in new[] { download, upload })
        {
            Assert.NotNull(result.Latency);
            Assert.Same(servers[2], result.Latency!.Server);
            Assert.Equal(450, result.Latency.LatencyMilliseconds);
            Assert.Equal(360, result.Latency.MinimumLatencyMilliseconds);
            Assert.Equal(600, result.Latency.MaximumLatencyMilliseconds);
            Assert.Equal(60, result.Latency.JitterMilliseconds);
        }
    }

    [Fact]
    public async Task TheStubsIdleLatency_ReportsTheLowestAndHighestFigures_ItsDocumentationStates()
    {
        // Given the stub's first server, whose number is one.
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);

        // When its latency is measured and the same server is screened.
        var measured = await stub.GetServerLatencyAsync(servers[0], TestContext.Current.CancellationToken);
        var screened = await stub.GetFastestServerByLatencyAsync(servers, TestContext.Current.CancellationToken);

        // Then the lowest and highest sit a jitter either side of the average the stub documents.
        Assert.Equal(90, measured.MinimumLatencyMilliseconds);
        Assert.Equal(110, measured.MaximumLatencyMilliseconds);
        Assert.Equal(90, screened.MinimumLatencyMilliseconds);
        Assert.Equal(110, screened.MaximumLatencyMilliseconds);
    }

    [Fact]
    public async Task TheStubsIdleLatency_ReportsRunningFigures_AsItMeasures()
    {
        // SCENARIO: Library progress carries running figures

        // Given the stub's second server, whose latency is 200 ms and jitter 20 ms.
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);
        var reports = new List<LatencyTestProgress>();

        // When its latency is measured, collecting every progress report.
        await stub.GetServerLatencyAsync(servers[1], new SynchronousProgress<LatencyTestProgress>(reports.Add), TestContext.Current.CancellationToken);

        // Then the first report carries the latency and no jitter, unevenness needing a second
        // probe to compare, and every later one carries both.
        Assert.Equal(200, reports[0].LatencyMilliseconds);
        Assert.Null(reports[0].JitterMilliseconds);
        Assert.All(reports[1..], report =>
        {
            Assert.Equal(200, report.LatencyMilliseconds);
            Assert.Equal(20, report.JitterMilliseconds);
        });
    }

    [Fact]
    public async Task TheStubsScreening_ReportsNeitherRunningFigure()
    {
        // Given the stub's three servers.
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);
        var reports = new List<SpeedTestProgress>();

        // When they are screened.
        await stub.GetFastestServerByLatencyAsync(servers, new SynchronousProgress<SpeedTestProgress>(reports.Add), TestContext.Current.CancellationToken);

        // Then no report claims a figure: the two describe the one server under test, and
        // screening is measuring several.
        Assert.NotEmpty(reports);
        Assert.All(reports, report =>
        {
            Assert.Null(report.LatencyMilliseconds);
            Assert.Null(report.JitterMilliseconds);
        });
    }

    [Fact]
    public async Task TheStubsTransfers_ReportRunningFigures_EndingOnTheResults()
    {
        // Given the stub's first server.
        var stub = new SpeedTestStub();
        var servers = await stub.GetServersAsync(TestContext.Current.CancellationToken);
        var reports = new List<SpeedTestProgress>();

        // When a download runs against it.
        var result = await stub.GetDownloadSpeedAsync(servers[0], new SynchronousProgress<SpeedTestProgress>(reports.Add), TestContext.Current.CancellationToken);

        // Then the figures the consumer watched end on the figures the result reports.
        Assert.NotNull(result.Latency);
        Assert.Equal(result.Latency!.LatencyMilliseconds, reports[^1].LatencyMilliseconds);
        Assert.Equal(result.Latency.JitterMilliseconds, reports[^1].JitterMilliseconds);
    }

    [Fact]
    public async Task Dispose_TheStub_KeepsAnswering()
    {
        // Given
        ISpeedTestService tester = new SpeedTestStub();

        // When disposed, twice over
        tester.Dispose();
        tester.Dispose();
        var servers = await tester.GetServersAsync(TestContext.Current.CancellationToken);

        // Then it holds nothing to release, so it answers as before
        Assert.NotEmpty(servers);
    }
}
