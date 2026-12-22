using NetPace.Core.Clients.Testing;

namespace NetPace.Core.Tests;

// SCENARIO: The variable tester follows its documented sequence
public sealed class VariableSpeedTesterTests
{
    private const string NamedUrl = "http://named.com";

    [Fact]
    public async Task GetServersAsync_TheVariableTester_ReturnsItsOneDocumentedServer()
    {
        // Given
        var tester = new VariableSpeedTester();

        // When
        var servers = await tester.GetServersAsync(TestContext.Current.CancellationToken);

        // Then a consumer always measures the same server, so only the figures vary.
        var server = Assert.Single(servers);
        Assert.Equal("Test Location", server.Location);
        Assert.Equal("Test Sponsor", server.Sponsor);
        Assert.Equal("http://test.com", server.Url);
    }

    [Fact]
    public async Task ASequenceOfTests_EachRun_ReportsTheDocumentedFiguresForThatRun()
    {
        // SCENARIO: Test doubles report jitter

        // Given a consumer running four successive speed tests, each screening a server and then
        // measuring latency, download and upload against it — the shape a repeated run takes.
        var tester = new VariableSpeedTester();

        // When
        var runs = new List<(long Latency, long Jitter, long DownloadBytes, long UploadBytes)>();
        for (int run = 0; run < 4; run++)
        {
            runs.Add(await RunOneTest(tester));
        }

        // Then the figures follow the sequence the tester documents: a slow run, a middling one, a
        // fast one, and the middling one thereafter. The unevenness varies run to run alongside the
        // latency, so a consumer can test a display or a threshold against a changing figure.
        Assert.Equal([75, 100, 150, 100], runs.Select(result => result.Latency));
        Assert.Equal([5, 10, 20, 10], runs.Select(result => result.Jitter));
        Assert.Equal([31250, 125000, 343750, 125000], runs.Select(result => result.DownloadBytes));
        Assert.Equal([62500, 375000, 166250, 375000], runs.Select(result => result.UploadBytes));
    }

    [Fact]
    public async Task ASequenceOfTests_EachRun_MeasuresOverOneSecond()
    {
        // Given
        var tester = new VariableSpeedTester();

        // When
        var elapsed = new List<long>();
        for (int run = 0; run < 4; run++)
        {
            var screened = await tester.GetFastestServerByLatencyAsync(await tester.GetServersAsync(TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
            elapsed.Add((await tester.GetDownloadSpeedAsync(screened.Server, TestContext.Current.CancellationToken)).ElapsedMilliseconds);
            elapsed.Add((await tester.GetUploadSpeedAsync(screened.Server, TestContext.Current.CancellationToken)).ElapsedMilliseconds);
        }

        // Then every figure is bytes over the same one second, so a consumer comparing two runs is
        // comparing speeds rather than durations.
        Assert.All(elapsed, milliseconds => Assert.Equal(1000, milliseconds));
    }

    [Fact]
    public async Task ASequenceOfTests_EachRun_ReportsRequestCountsThatRiseWithTheSpeed()
    {
        // Given
        var tester = new VariableSpeedTester();

        // When
        var downloads = new List<int>();
        var uploads = new List<int>();
        for (int run = 0; run < 4; run++)
        {
            var screened = await tester.GetFastestServerByLatencyAsync(await tester.GetServersAsync(TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
            downloads.Add((await tester.GetDownloadSpeedAsync(screened.Server, TestContext.Current.CancellationToken)).RequestsSucceeded);
            uploads.Add((await tester.GetUploadSpeedAsync(screened.Server, TestContext.Current.CancellationToken)).RequestsSucceeded);
        }

        // Then
        Assert.Equal([40, 150, 400, 150], downloads);
        Assert.Equal([12, 64, 30, 64], uploads);
    }

    [Fact]
    public async Task ASequenceOfTests_EveryRun_SucceedsWithNoFailedRequests()
    {
        // Given
        var tester = new VariableSpeedTester();

        // When
        var failures = new List<int>();
        for (int run = 0; run < 4; run++)
        {
            var screened = await tester.GetFastestServerByLatencyAsync(await tester.GetServersAsync(TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
            failures.Add((await tester.GetDownloadSpeedAsync(screened.Server, TestContext.Current.CancellationToken)).RequestsFailed);
            failures.Add((await tester.GetUploadSpeedAsync(screened.Server, TestContext.Current.CancellationToken)).RequestsFailed);
        }

        // Then the tester varies the speed, never the success of the run.
        Assert.All(failures, failed => Assert.Equal(0, failed));
    }

    [Fact]
    public async Task GetServerLatencyAsync_WithinOneTest_AgreesWithTheScreeningFigure()
    {
        // Given a caller that screens the servers and then measures the winner, so both calls land
        // within one test.
        var tester = new VariableSpeedTester();
        var servers = await tester.GetServersAsync(TestContext.Current.CancellationToken);

        // When
        var screened = await tester.GetFastestServerByLatencyAsync(servers, TestContext.Current.CancellationToken);
        var measured = await tester.GetServerLatencyAsync(screened.Server, TestContext.Current.CancellationToken);

        // Then both report the figure that test stands for, so a consumer is not shown two
        // different latencies for one run.
        Assert.Equal(screened.LatencyMilliseconds, measured.LatencyMilliseconds);
        Assert.Equal(75, measured.LatencyMilliseconds);
    }

    [Fact]
    public async Task GetFastestServerByLatencyAsync_TheVariableTester_WinsTheFirstCandidateOffered()
    {
        // Given
        var tester = new VariableSpeedTester();
        var candidates = new IServer[]
        {
            new Server { Location = "First", Sponsor = "First Sponsor", Url = "http://first.com" },
            new Server { Location = "Second", Sponsor = "Second Sponsor", Url = "http://second.com" },
        };

        // When
        var result = await tester.GetFastestServerByLatencyAsync(candidates, TestContext.Current.CancellationToken);

        // Then the winner is fixed, so the figures are the only thing that varies.
        Assert.Same(candidates[0], result.Server);
    }

    [Fact]
    public async Task GetServerLatencyAsync_AServerNamedByUrl_ReportsTheFigureForThatTest()
    {
        // Given a consumer that names its own server rather than letting the tester choose.
        var tester = new VariableSpeedTester();

        // When
        var result = await tester.GetServerLatencyAsync(NamedUrl, TestContext.Current.CancellationToken);

        // Then the named server is measured like any other, at the figure the current test stands
        // for, rather than refusing a route the real provider supports.
        Assert.Equal(NamedUrl, result.Server.Url);
        Assert.Equal(100, result.LatencyMilliseconds);
    }

    [Fact]
    public async Task GetServerLatencyAsync_AServerNamedByUrl_ReportsNoLocation()
    {
        // Given
        var tester = new VariableSpeedTester();

        // When
        var result = await tester.GetServerLatencyAsync(NamedUrl, TestContext.Current.CancellationToken);

        // Then the server carries the URL and the sponsor placeholder, and nothing stands in for a
        // location the caller never supplied — the shape the real provider builds.
        Assert.Equal("[Unknown]", result.Server.Sponsor);
        Assert.Empty(result.Server.Location);
    }

    [Fact]
    public async Task GetServerLatencyAsync_AServerNamedByUrlWithinOneTest_AgreesWithTheScreeningFigure()
    {
        // Given
        var tester = new VariableSpeedTester();

        // When
        var screened = await tester.GetFastestServerByLatencyAsync(await tester.GetServersAsync(TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        var measured = await tester.GetServerLatencyAsync(NamedUrl, TestContext.Current.CancellationToken);

        // Then naming the server by URL reports the same figure as naming it directly.
        Assert.Equal(screened.LatencyMilliseconds, measured.LatencyMilliseconds);
    }

    [Fact]
    public async Task EveryOverload_OfEveryOperation_ReportsTheFigureForTheSameTest()
    {
        // Given a tester held at its first test, so every overload should report that test's
        // figures whichever way a consumer reaches it.
        var tester = new VariableSpeedTester();
        var servers = await tester.GetServersAsync(TestContext.Current.CancellationToken);
        await tester.GetFastestServerByLatencyAsync(servers, TestContext.Current.CancellationToken);
        var server = servers.Single();
        var latencyProgress = new NullProgress<LatencyTestProgress>();
        var speedProgress = new NullProgress<SpeedTestProgress>();

        // When
        var latencies = new List<long>
        {
            (await tester.GetServerLatencyAsync(server, TestContext.Current.CancellationToken)).LatencyMilliseconds,
            (await tester.GetServerLatencyAsync(server, latencyProgress, TestContext.Current.CancellationToken)).LatencyMilliseconds,
            (await tester.GetServerLatencyAsync(server, latencyProgress, null, TestContext.Current.CancellationToken)).LatencyMilliseconds,
            (await tester.GetServerLatencyAsync(NamedUrl, TestContext.Current.CancellationToken)).LatencyMilliseconds,
            (await tester.GetServerLatencyAsync(NamedUrl, latencyProgress, TestContext.Current.CancellationToken)).LatencyMilliseconds,
            (await tester.GetServerLatencyAsync(NamedUrl, latencyProgress, null, TestContext.Current.CancellationToken)).LatencyMilliseconds,
            (await tester.GetFastestServerByLatencyAsync(servers, speedProgress, TestContext.Current.CancellationToken)).LatencyMilliseconds,
            (await tester.GetFastestServerByLatencyAsync(servers, speedProgress, null, TestContext.Current.CancellationToken)).LatencyMilliseconds,
        };
        var downloads = new List<long>
        {
            (await tester.GetDownloadSpeedAsync(server, TestContext.Current.CancellationToken)).BytesProcessed,
            (await tester.GetDownloadSpeedAsync(server, speedProgress, TestContext.Current.CancellationToken)).BytesProcessed,
            (await tester.GetDownloadSpeedAsync(server, speedProgress, null, TestContext.Current.CancellationToken)).BytesProcessed,
        };
        var uploads = new List<long>
        {
            (await tester.GetUploadSpeedAsync(server, TestContext.Current.CancellationToken)).BytesProcessed,
            (await tester.GetUploadSpeedAsync(server, speedProgress, TestContext.Current.CancellationToken)).BytesProcessed,
            (await tester.GetUploadSpeedAsync(server, speedProgress, null, TestContext.Current.CancellationToken)).BytesProcessed,
        };

        // Then only screening advances the sequence, and the two screening calls above advance it
        // to the third test; every other overload reports the test it was called within.
        Assert.Equal([75, 75, 75, 75, 75, 75, 100, 150], latencies);
        Assert.Equal([343750, 343750, 343750], downloads);
        Assert.Equal([166250, 166250, 166250], uploads);
    }

    [Fact]
    public async Task TheVariableTestersTransfers_ReportNoUnderLoadLatency()
    {
        // Given the variable tester, whose figures vary by test rather than describing a line.
        var tester = new VariableSpeedTester();
        var servers = await tester.GetServersAsync(TestContext.Current.CancellationToken);

        // When a download and an upload run against its server.
        var download = await tester.GetDownloadSpeedAsync(servers[0], TestContext.Current.CancellationToken);
        var upload = await tester.GetUploadSpeedAsync(servers[0], TestContext.Current.CancellationToken);

        // Then neither result claims an under-load latency, as its documentation states.
        Assert.Null(download.Latency);
        Assert.Null(upload.Latency);
    }

    [Fact]
    public async Task TheVariableTestersIdleLatency_ReportsALowestAndHighestAroundItsAverage()
    {
        // Given the variable tester on its first test - 75 ms latency, 5 ms jitter.
        var tester = new VariableSpeedTester();
        var servers = await tester.GetServersAsync(TestContext.Current.CancellationToken);

        // When the servers are screened and the winner measured.
        var screened = await tester.GetFastestServerByLatencyAsync(servers, TestContext.Current.CancellationToken);
        var measured = await tester.GetServerLatencyAsync(screened.Server, TestContext.Current.CancellationToken);

        // Then the lowest and highest sit a jitter either side of that latency.
        Assert.Equal(70, measured.MinimumLatencyMilliseconds);
        Assert.Equal(80, measured.MaximumLatencyMilliseconds);
    }

    /// <summary>
    /// One speed test as a consumer runs it: screen the servers, then measure latency, download and
    /// upload against the winner.
    /// </summary>
    private static async Task<(long Latency, long Jitter, long DownloadBytes, long UploadBytes)> RunOneTest(ISpeedTestService tester)
    {
        var servers = await tester.GetServersAsync();
        var screened = await tester.GetFastestServerByLatencyAsync(servers);
        var latency = await tester.GetServerLatencyAsync(screened.Server);
        var download = await tester.GetDownloadSpeedAsync(screened.Server);
        var upload = await tester.GetUploadSpeedAsync(screened.Server);

        return (latency.LatencyMilliseconds, latency.JitterMilliseconds, download.BytesProcessed, upload.BytesProcessed);
    }

    [Fact]
    public async Task Dispose_TheVariableTester_KeepsAnswering()
    {
        // Given
        ISpeedTestService tester = new VariableSpeedTester();

        // When disposed, twice over
        tester.Dispose();
        tester.Dispose();
        var servers = await tester.GetServersAsync(TestContext.Current.CancellationToken);

        // Then it holds nothing to release, so it answers as before
        Assert.NotEmpty(servers);
    }
}
