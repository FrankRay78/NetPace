using System;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml;
using NetPace.Core.Clients.Ookla;
using NetPace.Core.Clients.Testing;
using RichardSzalay.MockHttp;
using Shouldly;

namespace NetPace.Core.Tests;

public sealed partial class OoklaSpeedtestTests
{
    #region --- Helpers shared across the nested test classes ---

    private const string ScreeningResponseBody = "test=test";

    /// <summary>
    /// Bounds a wait that a regression would otherwise leave outstanding forever - a broken
    /// screening ceiling, or a frozen clock suspending one - so that regression fails the test
    /// instead of hanging the run. It is not a timing assertion.
    /// </summary>
    private static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(10);

    /// <summary>
    /// A fixed instant for a controlled clock to start from. Any instant would do - it is named
    /// only so a test reads as a measurement rather than an arbitrary number.
    /// </summary>
    private static readonly DateTimeOffset ClockStart = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Answers every request by cancelling <paramref name="cancellation"/>, so a test can cancel
    /// mid-request without racing a timer against a real delay. The returned backend records
    /// whether each request was itself cancelled as a result.
    /// </summary>
    private static CancellingBackend RespondByCancelling(MockHttpMessageHandler mockHttp, CancellationTokenSource cancellation)
    {
        var backend = new CancellingBackend(cancellation);
        mockHttp.AddBackendDefinition(backend);
        return backend;
    }

    /// <summary>
    /// Cancels the caller's token on every request, then abandons the request if the token it was
    /// sent with is cancelled too. A request whose token is not, because the caller's token never
    /// reached it, is answered 200 and recorded: production code that checks the caller's token
    /// again between requests would otherwise still end in <see cref="OperationCanceledException"/>
    /// and hide the request that ran on regardless.
    /// </summary>
    private sealed class CancellingBackend(CancellationTokenSource cancellation) : IMockedRequest
    {
        private readonly Lock gate = new();
        private volatile bool answeredUncancelledRequest;

        public bool EveryRequestWasCancelled => !answeredUncancelledRequest;

        public bool Matches(HttpRequestMessage message) => true;

        public Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken cancellationToken)
        {
            // Held across Cancel so that a parallel request reads its token only once another
            // request's Cancel has finished reaching every token linked to the caller's.
            lock (gate)
            {
                cancellation.Cancel();
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromCanceled<HttpResponseMessage>(cancellationToken);
            }

            answeredUncancelledRequest = true;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    /// <summary>
    /// Answers the request for <paramref name="url"/> after moving <paramref name="clock"/> on by
    /// <paramref name="duration"/>, so the request takes exactly that much of the supplied clock's
    /// time and none of the wall clock's.
    /// </summary>
    private static void RespondAfterAdvancing(MockHttpMessageHandler mockHttp, string url, ControlledTimeProvider clock, TimeSpan duration) =>
        RespondAfterAdvancing(mockHttp, url, clock, duration, Task.CompletedTask);

    /// <summary>
    /// As <see cref="RespondAfterAdvancing(MockHttpMessageHandler, string, ControlledTimeProvider, TimeSpan)"/>,
    /// but the request is not answered until <paramref name="gate"/> completes.
    /// </summary>
    /// <remarks>
    /// Screening runs every candidate concurrently against one clock, so without an order between
    /// them one candidate's advance can land inside another candidate's measurement and neither
    /// figure is predictable. Gating the later candidate on the earlier one's completion orders the
    /// two without anything waiting on the wall clock.
    /// <para>
    /// A caller opens the gate from a progress report, which is the only seam that fires after a
    /// candidate's elapsed figure has been recorded - signalling from the earlier candidate's own
    /// responder races, because the responder returns before that figure is read. The order
    /// therefore rests on screening reporting progress once per completed candidate and not at
    /// candidate start; an implementation that also reported 0% up front would open the gate early
    /// and put the figures back in doubt. A test using this helper must assert that the gated
    /// candidate was screened at all: a gate that never opens leaves it abandoned at the screening
    /// ceiling, which is shorter than <see cref="HangGuard"/> and would otherwise pass quietly with
    /// only one candidate compared.
    /// </para>
    /// </remarks>
    private static void RespondAfterAdvancing(MockHttpMessageHandler mockHttp, string url, ControlledTimeProvider clock, TimeSpan duration, Task gate)
    {
        mockHttp.When(url)
                .Respond(async _ =>
                {
                    await gate.WaitAsync(HangGuard);
                    clock.Advance(duration);
                    return new HttpResponseMessage { Content = new StringContent(ScreeningResponseBody) };
                });
    }

    /// <summary>
    /// Never answers the screening request for <paramref name="latencyUrl"/>, so the request stays
    /// pending until screening gives up on it at the ceiling. That leaves the ceiling as the only
    /// timer in the test, rather than a second one racing it.
    /// </summary>
    private static void NeverRespond(MockHttpMessageHandler mockHttp, string latencyUrl)
    {
        mockHttp.When(latencyUrl)
                .Respond(_ => new TaskCompletionSource<HttpResponseMessage>().Task);
    }

    /// <summary>
    /// Collects reported diagnostics inline, on the reporting thread, under a lock: the download and
    /// upload paths report from parallel requests, so an unsynchronised list would tear.
    /// </summary>
    private static IProgress<RequestDiagnostic> Collect(List<RequestDiagnostic> sink)
    {
        return new SynchronousProgress<RequestDiagnostic>(diagnostic =>
        {
            lock (sink)
            {
                sink.Add(diagnostic);
            }
        });
    }

    #endregion

    #region --- GetServersAsync ---

    [Fact]
    public async Task GetServersAsync_ShouldReturnSingleServer_WhenResponseHasOneServer()
    {
        // Given
        var fakeXml = """
        <settings>
            <servers>
                <server id="1" url="http://testurl.com" lat="0" lon="0" name="TestLocation" country="TestCountry" sponsor="TestSponsor"/>
            </servers>
        </settings>
        """;

        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*")
                .Respond("application/xml", fakeXml);

        var httpClient = mockHttp.ToHttpClient();
        var speedtest = new OoklaSpeedtest(httpClientOverride: httpClient);

        // When
        var servers = await speedtest.GetServersAsync(TestContext.Current.CancellationToken);

        // Then
        servers.ShouldNotBeNull();
        servers.ShouldHaveSingleItem();
        servers[0].Location.ShouldBe("TestLocation");
        servers[0].Sponsor.ShouldBe("TestSponsor");
        servers[0].Url.ShouldBe("http://testurl.com");
    }

    [Fact]
    public async Task GetServersAsync_ShouldReturnMultipleServers_WhenResponseHasMultipleServers()
    {
        // Given
        var fakeXml = """
        <settings>
            <servers>
                <server id="1" url="http://testurl1.com" lat="0" lon="0" name="Location1" country="Country1" sponsor="Sponsor1"/>
                <server id="2" url="http://testurl2.com" lat="1" lon="1" name="Location2" country="Country2" sponsor="Sponsor2"/>
            </servers>
        </settings>
        """;

        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*")
                .Respond("application/xml", fakeXml);

        var httpClient = mockHttp.ToHttpClient();
        var speedtest = new OoklaSpeedtest(httpClientOverride: httpClient);

        // When
        var servers = await speedtest.GetServersAsync(TestContext.Current.CancellationToken);

        // Then
        servers.ShouldNotBeNull();
        servers.Length.ShouldBe(2);
        servers[0].Location.ShouldBe("Location1");
        servers[0].Sponsor.ShouldBe("Sponsor1");
        servers[0].Url.ShouldBe("http://testurl1.com");
        servers[1].Location.ShouldBe("Location2");
        servers[1].Sponsor.ShouldBe("Sponsor2");
        servers[1].Url.ShouldBe("http://testurl2.com");
    }

    [Fact]
    public async Task GetServersAsync_ShouldReturnEmptyArray_WhenNoServersFound()
    {
        // Given
        var fakeXml = """
        <settings>
            <servers>
            </servers>
        </settings>
        """;

        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*")
                .Respond("application/xml", fakeXml);

        var httpClient = mockHttp.ToHttpClient();
        var speedtest = new OoklaSpeedtest(httpClientOverride: httpClient);

        // When
        var servers = await speedtest.GetServersAsync(TestContext.Current.CancellationToken);

        // Then
        servers.ShouldNotBeNull();
        servers.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetServersAsync_ShouldThrow_WhenResponseIsInvalid()
    {
        // Given
        var invalidXml = "Not XML at all <><>??";

        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*")
                .Respond("application/xml", invalidXml);

        var httpClient = mockHttp.ToHttpClient();
        var speedtest = new OoklaSpeedtest(httpClientOverride: httpClient);

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetServersAsync(TestContext.Current.CancellationToken));

        // Then
        exception.ShouldNotBeNull();
        exception.ShouldBeOfType<XmlException>();
    }

    [Fact]
    public async Task GetServersAsync_ShouldCancel_WhenTokenIsCancelled()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();

        var httpClient = mockHttp.ToHttpClient();
        var speedtest = new OoklaSpeedtest(httpClientOverride: httpClient);

        using var cts = new CancellationTokenSource();
        var backend = RespondByCancelling(mockHttp, cts);

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetServersAsync(cts.Token));

        // Then
        exception.ShouldNotBeNull();
        exception.ShouldBeAssignableTo<OperationCanceledException>();
        backend.EveryRequestWasCancelled.ShouldBeTrue();
    }

    #endregion

    #region --- GetServerLatencyAsync ---

    [Fact]
    public async Task GetServerLatencyAsync_ShouldReturnLatency_WhenResponseIsValid()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("http://testserver.com/latency.txt")
                .Respond("text/plain", "test=test");

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            LatencyTest = new()
            {
                LatencyTestIterations = 1,
                LatencyTestIntervalMilliseconds = 0
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var server = new Server { Url = "http://testserver.com/", Sponsor = "Sponsor", Location = "Location" };

        // When
        var result = await speedtest.GetServerLatencyAsync(server, TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        result.Server.ShouldBe(server);
        result.LatencyMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task GetServerLatencyAsync_AServerNamedByUrl_ReportsThePlaceholderSponsor()
    {
        // SCENARIO: The library reports the new label

        // Given a server named by URL alone, so no sponsor name was ever supplied for it.
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("http://testserver.com/latency.txt")
                .Respond("text/plain", ScreeningResponseBody);

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            LatencyTest = new()
            {
                LatencyTestIterations = 1,
                LatencyTestIntervalMilliseconds = 0
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);

        // When
        var result = await speedtest.GetServerLatencyAsync("http://testserver.com/", TestContext.Current.CancellationToken);

        // Then the sponsor reads as a placeholder rather than an aside, and nothing stands in for
        // a location the caller never supplied.
        result.Server.Sponsor.ShouldBe("[Unknown]");
        result.Server.Location.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetServerLatencyAsync_ProbesTakingAKnownTimeOnTheSuppliedClock_ReportsExactlyThatLatency()
    {
        // SCENARIO: Latency follows the supplied time provider

        // Given ten probes that each take 60 ms of a clock the test moves itself. Nothing waits on
        // the wall clock, so the average is the figure the clock reported rather than a reading of
        // how long a loaded machine happened to take.
        const int probeMilliseconds = 60;
        var clock = new ControlledTimeProvider(ClockStart);

        using var mockHttp = new MockHttpMessageHandler();
        RespondAfterAdvancing(mockHttp, "http://testserver.com/latency.txt", clock, TimeSpan.FromMilliseconds(probeMilliseconds));

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            LatencyTest = new()
            {
                LatencyTestIterations = 10,
                LatencyTestIntervalMilliseconds = 0,
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient, timeProviderOverride: clock);
        var server = new Server { Url = "http://testserver.com/", Sponsor = "Sponsor", Location = "Location" };

        // When
        var result = await speedtest.GetServerLatencyAsync(server, TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        result.Server.ShouldBe(server);
        result.LatencyMilliseconds.ShouldBe(probeMilliseconds);
    }

    [Fact]
    public async Task GetServerLatencyAsync_ShouldThrow_WhenLatencyTestFails()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("http://failserver.com/latency.txt")
                .Throw(new HttpRequestException("Server unreachable"));

        var httpClient = mockHttp.ToHttpClient();
        var speedtest = new OoklaSpeedtest(httpClientOverride: httpClient);
        var server = new Server { Url = "http://failserver.com/", Sponsor = "FailSponsor", Location = "FailLocation" };

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetServerLatencyAsync(server, TestContext.Current.CancellationToken));

        // Then
        exception.ShouldNotBeNull();
        exception.ShouldBeOfType<HttpRequestException>();
        exception.Message.ShouldBe("Server unreachable");
    }

    [Fact]
    public async Task GetServerLatencyAsync_ShouldThrow_WhenResponseIsInvalid()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("http://badserver.com/latency.txt")
                .Respond("text/plain", "garbage");

        var httpClient = mockHttp.ToHttpClient();
        var speedtest = new OoklaSpeedtest(httpClientOverride: httpClient);
        var server = new Server { Url = "http://badserver.com/", Sponsor = "BadSponsor", Location = "BadLocation" };

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetServerLatencyAsync(server, TestContext.Current.CancellationToken));

        // Then
        exception.ShouldNotBeNull();
        exception.ShouldBeOfType<InvalidOperationException>();
    }

    [Fact]
    public async Task GetServerLatencyAsync_ShouldCancel_WhenTokenIsCancelled()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();

        var httpClient = mockHttp.ToHttpClient();
        var speedtest = new OoklaSpeedtest(httpClientOverride: httpClient);
        var server = new Server { Url = "http://testserver.com/", Sponsor = "Sponsor", Location = "Location" };

        using var cts = new CancellationTokenSource();
        var backend = RespondByCancelling(mockHttp, cts);

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetServerLatencyAsync(server, cts.Token));

        // Then
        exception.ShouldNotBeNull();
        exception.ShouldBeAssignableTo<OperationCanceledException>();
        backend.EveryRequestWasCancelled.ShouldBeTrue();
    }

    #endregion

    #region --- GetServerLatencyAsync with Progress ---

    [Theory]
    [InlineData(1, new[] { 100 })]
    [InlineData(2, new[] { 50, 100 })]
    [InlineData(4, new[] { 25, 50, 75, 100 })]
    [InlineData(5, new[] { 20, 40, 60, 80, 100 })]
    [InlineData(10, new[] { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100 })]
    public async Task GetServerLatencyAsync_WithProgress_ShouldReportCorrectPercentages(int iterations, int[] expectedPercentage)
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("http://testserver.com/latency.txt")
                .Respond("text/plain", "test=test");

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            LatencyTest = new()
            {
                LatencyTestIterations = iterations,
                LatencyTestIntervalMilliseconds = 0,
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var server = new Server { Url = "http://testserver.com/", Sponsor = "Sponsor", Location = "Location" };
        var percentageComplete = new List<int>();

        // When
        var result = await speedtest.GetServerLatencyAsync(server, new SynchronousProgress<LatencyTestProgress>(progress => percentageComplete.Add(progress.PercentageComplete)), TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        percentageComplete.ShouldBe(expectedPercentage);
    }

    [Fact]
    public async Task GetServerLatencyAsync_WithProgress_ShouldCancel_WhenTokenIsCancelled()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();

        var httpClient = mockHttp.ToHttpClient();
        var speedtest = new OoklaSpeedtest(httpClientOverride: httpClient);
        var server = new Server { Url = "http://testserver.com/", Sponsor = "Sponsor", Location = "Location" };
        var progressReports = new List<int>();

        using var cts = new CancellationTokenSource();
        var backend = RespondByCancelling(mockHttp, cts);

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetServerLatencyAsync(server, new SynchronousProgress<LatencyTestProgress>(progress => progressReports.Add(progress.PercentageComplete)), cts.Token));

        // Then
        exception.ShouldNotBeNull();
        exception.ShouldBeAssignableTo<OperationCanceledException>();
        backend.EveryRequestWasCancelled.ShouldBeTrue();
        progressReports.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetServerLatencyAsync_WithProgress_ShouldNotPropagateException_WhenProgressCallbackThrows()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("http://testserver.com/latency.txt")
                .Respond("text/plain", "test=test");

        var httpClient = mockHttp.ToHttpClient();
        var speedtest = new OoklaSpeedtest(httpClientOverride: httpClient);
        var server = new Server { Url = "http://testserver.com/", Sponsor = "Sponsor", Location = "Location" };

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetServerLatencyAsync(server, new SynchronousProgress<LatencyTestProgress>(progress =>
        {
            // A throwing progress callback is the consumer's bug; OoklaSpeedtest must isolate it
            // so the measurement still completes. SynchronousProgress runs the throw inline, so
            // this exercises production isolation (not System.Progress<T>'s async swallowing).
            throw new InvalidOperationException();
        }), TestContext.Current.CancellationToken));

        // Then
        exception.ShouldBeNull();
    }

    [Fact]
    public async Task GetServerLatencyAsync_WithInterval_ShouldRequestDelayBetweenIterations()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("http://testserver.com/latency.txt")
                .Respond("text/plain", "test=test");

        var httpClient = mockHttp.ToHttpClient();
        var delayStub = new DelayProviderStub();
        var settings = new OoklaSpeedtestSettings
        {
            LatencyTest = new()
            {
                LatencyTestIterations = 3,
                LatencyTestIntervalMilliseconds = 50 // 50ms between iterations
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient, delayStub);
        var server = new Server { Url = "http://testserver.com/", Sponsor = "Sponsor", Location = "Location" };

        // When
        await speedtest.GetServerLatencyAsync(server, TestContext.Current.CancellationToken);

        // Then
        // With 3 iterations, we expect 2 delays (between iterations, not before first)
        delayStub.DelayCallCount.ShouldBe(2);
        delayStub.RequestedDelays.ShouldAllBe(d => d == 50);
    }

    [Fact]
    public async Task GetServerLatencyAsync_WithZeroInterval_ShouldNotRequestDelay()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("http://testserver.com/latency.txt")
                .Respond("text/plain", "test=test");

        var httpClient = mockHttp.ToHttpClient();
        var delayStub = new DelayProviderStub();
        var settings = new OoklaSpeedtestSettings
        {
            LatencyTest = new()
            {
                LatencyTestIterations = 3,
                LatencyTestIntervalMilliseconds = 0 // No serverDelay
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient, delayStub);
        var server = new Server { Url = "http://testserver.com/", Sponsor = "Sponsor", Location = "Location" };

        // When
        await speedtest.GetServerLatencyAsync(server, TestContext.Current.CancellationToken);

        // Then
        // With 0ms interval, no delays should be requested
        delayStub.DelayCallCount.ShouldBe(0);
    }

    #endregion

    #region --- GetFastestServerByLatencyAsync ---

    [Fact]
    public async Task GetFastestServerByLatencyAsync_CandidatesScreenedOnTheSuppliedClock_ChoosesTheQuickerAndReportsItsExactTime()
    {
        // SCENARIO: Screening follows the supplied time provider

        // Given two reachable candidates screened against a clock the test moves itself: the
        // quicker takes 10 ms of it, the slower 50 ms. The slower candidate is answered only once
        // the quicker has been screened - see RespondAfterAdvancing above for why an order is needed.
        const int quickerMilliseconds = 10;
        var clock = new ControlledTimeProvider(ClockStart);
        var quickerScreened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        using var mockHttp = new MockHttpMessageHandler();
        RespondAfterAdvancing(mockHttp, "http://fastserver.com/latency.txt", clock, TimeSpan.FromMilliseconds(quickerMilliseconds));
        RespondAfterAdvancing(mockHttp, "http://slowserver.com/latency.txt", clock, TimeSpan.FromMilliseconds(50), quickerScreened.Task);

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            ServerScreening = new() { ScreeningRequestCount = 1 }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient, new DelayProviderStub(), clock);
        var fastServer = new Server { Url = "http://fastserver.com/", Sponsor = "FastSponsor", Location = "FastLocation" };
        var slowServer = new Server { Url = "http://slowserver.com/", Sponsor = "SlowSponsor", Location = "SlowLocation" };
        var servers = new[] { slowServer, fastServer };
        var diagnostics = new List<RequestDiagnostic>();

        // When
        var result = await speedtest.GetFastestServerByLatencyAsync(servers, new SynchronousProgress<SpeedTestProgress>(_ => quickerScreened.TrySetResult()), Collect(diagnostics), TestContext.Current.CancellationToken);

        // Then both candidates were actually screened - asserted, because a gate that never opened
        // would leave the slower one abandoned at the ceiling and the comparison below unmade.
        diagnostics.Select(d => d.Url).ShouldBe(
            ["http://fastserver.com/latency.txt", "http://slowserver.com/latency.txt"],
            ignoreOrder: true);

        result.ShouldNotBeNull();
        result.Server.ShouldBe(fastServer);
        result.LatencyMilliseconds.ShouldBe(quickerMilliseconds);
    }

    [Fact]
    public async Task GetFastestServerByLatencyAsync_ShouldThrow_WhenAllServersFail()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();

        mockHttp.When("http://fail1.com/latency.txt")
                .Throw(new HttpRequestException("Unreachable 1"));

        mockHttp.When("http://fail2.com/latency.txt")
                .Throw(new HttpRequestException("Unreachable 2"));

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            LatencyTest = new()
            {
                LatencyTestIterations = 1,
                LatencyTestIntervalMilliseconds = 0
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var servers = new[]
        {
            new Server { Url = "http://fail1.com/", Sponsor = "DeadSponsor1", Location = "DeadLocation1" },
            new Server { Url = "http://fail2.com/", Sponsor = "DeadSponsor2", Location = "DeadLocation2" }
        };

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetFastestServerByLatencyAsync(servers, TestContext.Current.CancellationToken));

        // Then
        exception.ShouldNotBeNull();
        exception.ShouldBeOfType<NoServersAvailableException>();
        exception.Message.ShouldBe("No servers available");
    }

    [Fact]
    public async Task GetFastestServerByLatencyAsync_ShouldCancel_WhenTokenIsCancelled()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();

        var httpClient = mockHttp.ToHttpClient();
        var speedtest = new OoklaSpeedtest(httpClientOverride: httpClient);
        var fastServer = new Server { Url = "http://fastserver.com/", Sponsor = "FastSponsor", Location = "FastLocation" };
        var slowServer = new Server { Url = "http://slowserver.com/", Sponsor = "SlowSponsor", Location = "SlowLocation" };
        var servers = new[] { slowServer, fastServer };

        using var cts = new CancellationTokenSource();
        var backend = RespondByCancelling(mockHttp, cts);

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetFastestServerByLatencyAsync(servers, cts.Token));

        // Then
        exception.ShouldNotBeNull();
        exception.ShouldBeAssignableTo<OperationCanceledException>();
        backend.EveryRequestWasCancelled.ShouldBeTrue();
    }

    #endregion

    #region --- GetFastestServerByLatencyAsync with Progress ---

    [Fact]
    public async Task GetFastestServerByLatencyAsync_WithProgress_ShouldReportProgress_ForThreeServers()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*/latency.txt")
                .Respond("text/plain", "test=test");

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            LatencyTest = new()
            {
                LatencyTestIterations = 1,
                LatencyTestIntervalMilliseconds = 0
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var servers = new[] {
            new Server { Url = "http://server1.com/", Sponsor = "Sponsor1", Location = "Location1" },
            new Server { Url = "http://server2.com/", Sponsor = "Sponsor2", Location = "Location2" },
            new Server { Url = "http://server3.com/", Sponsor = "Sponsor3", Location = "Location3" }
        };
        var progressReports = new List<int>();

        // When
        var result = await speedtest.GetFastestServerByLatencyAsync(servers, new SynchronousProgress<SpeedTestProgress>(progress => progressReports.Add(progress.PercentageComplete)), TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        result.Server.ShouldBeOneOf(servers);
        progressReports.ShouldBe(new[] { 33, 66, 100 });
    }

    [Fact]
    public async Task GetFastestServerByLatencyAsync_WithProgress_ShouldReport100Percent_WithSingleServer()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*/latency.txt")
                .Respond("text/plain", "test=test");

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            LatencyTest = new()
            {
                LatencyTestIterations = 1,
                LatencyTestIntervalMilliseconds = 0
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var server = new Server { Url = "http://server.com/", Sponsor = "Sponsor", Location = "Location" };
        var servers = new[] { server };
        var progressReports = new List<int>();

        // When
        var result = await speedtest.GetFastestServerByLatencyAsync(servers, new SynchronousProgress<SpeedTestProgress>(progress => progressReports.Add(progress.PercentageComplete)), TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        result.Server.ShouldBe(server);
        progressReports.ShouldBe(new[] { 100 });
    }

    [Fact]
    public async Task GetFastestServerByLatencyAsync_WithProgress_ShouldReportProgress_EvenWhenServersFail()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();

        // First two servers fail, third succeeds
        mockHttp.When("http://fail1.com/latency.txt")
                .Throw(new HttpRequestException("Server unreachable"));
        mockHttp.When("http://fail2.com/latency.txt")
                .Throw(new HttpRequestException("Server unreachable"));
        mockHttp.When("http://success.com/latency.txt")
                .Respond("text/plain", "test=test");

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            LatencyTest = new()
            {
                LatencyTestIterations = 1,
                LatencyTestIntervalMilliseconds = 0
            }
        }; ;

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var failServer1 = new Server { Url = "http://fail1.com/", Sponsor = "Fail1", Location = "Location1" };
        var failServer2 = new Server { Url = "http://fail2.com/", Sponsor = "Fail2", Location = "Location2" };
        var successServer = new Server { Url = "http://success.com/", Sponsor = "Success", Location = "Location3" };
        var servers = new[] { failServer1, failServer2, successServer };
        var progressReports = new List<int>();

        // When
        var result = await speedtest.GetFastestServerByLatencyAsync(servers, new SynchronousProgress<SpeedTestProgress>(progress => progressReports.Add(progress.PercentageComplete)), TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        result.Server.ShouldBe(successServer);
        progressReports.ShouldBe(new[] { 33, 66, 100 });
    }

    [Fact]
    public async Task GetFastestServerByLatencyAsync_WithProgress_ShouldNotPropagateException_WhenProgressCallbackThrows()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*/latency.txt")
                .Respond("text/plain", "test=test");

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            LatencyTest = new()
            {
                LatencyTestIterations = 1,
                LatencyTestIntervalMilliseconds = 0
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var server = new Server { Url = "http://server.com/", Sponsor = "Sponsor", Location = "Location" };
        var servers = new[] { server };

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetFastestServerByLatencyAsync(servers, new SynchronousProgress<SpeedTestProgress>(progress =>
        {
            // A throwing progress callback is the consumer's bug; OoklaSpeedtest must isolate it
            // so the measurement still completes. SynchronousProgress runs the throw inline, so
            // this exercises production isolation (not System.Progress<T>'s async swallowing).
            throw new InvalidOperationException();
        }), TestContext.Current.CancellationToken));

        // Then
        exception.ShouldBeNull();
    }

    [Fact]
    public async Task GetFastestServerByLatencyAsync_WithProgress_ShouldCancel_WhenTokenIsCancelled()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();

        var httpClient = mockHttp.ToHttpClient();
        var speedtest = new OoklaSpeedtest(httpClientOverride: httpClient);
        var servers = new[] {
            new Server { Url = "http://server1.com/", Sponsor = "Sponsor1", Location = "Location1" },
            new Server { Url = "http://server2.com/", Sponsor = "Sponsor2", Location = "Location2" },
            new Server { Url = "http://server3.com/", Sponsor = "Sponsor3", Location = "Location3" }
        };
        var progressReports = new List<int>();

        using var cts = new CancellationTokenSource();
        var backend = RespondByCancelling(mockHttp, cts);

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetFastestServerByLatencyAsync(servers, new SynchronousProgress<SpeedTestProgress>(progress => progressReports.Add(progress.PercentageComplete)), cts.Token));

        // Then
        exception.ShouldNotBeNull();
        exception.ShouldBeAssignableTo<OperationCanceledException>();
        backend.EveryRequestWasCancelled.ShouldBeTrue();
        progressReports.ShouldBeEmpty();
    }

    #endregion

    #region --- GetDownloadSpeedAsync ---

    [Fact]
    public async Task GetDownloadSpeedAsync_ShouldReturnSpeedTestResult_WhenSuccessful()
    {
        // Given
        long actualBytes = 0;

        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond(request =>
        {
            // Respond with fixed 1KB payload for simplicity.
            var body = new string('X', 1024);

            Interlocked.Add(ref actualBytes, body.Length);

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body)
            });
        });

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            DownloadTest = new()
            {
                DownloadParallelTasks = 1
            },
            // A probe would add its 1 KB to actualBytes whenever the transfer outlasts the interval.
            LatencyTest = new() { LoadedLatencyEnabled = false }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

        // When
        var result = await speedtest.GetDownloadSpeedAsync(server, TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        result.ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
        result.BytesProcessed.ShouldBe(actualBytes);
    }

    [Theory]
    [InlineData(1)]   // 1MB
    [InlineData(5)]   // 5MB
    [InlineData(10)]  // 10MB
    [InlineData(20)]  // 20MB
    [InlineData(40)]  // 40MB
    [InlineData(100)] // 100MB
    public async Task GetDownloadSpeedAsync_ShouldRespectDownloadSize(int downloadSizeMb)
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond(request =>
        {
            // Extract dimensions from URL like: /random1500x1500.jpg
            var match = Regex.Match(request?.RequestUri?.AbsolutePath ?? "", @"random(\d+)x(\d+)\.jpg");

            if (!match.Success)
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            int width = int.Parse(match.Groups[1].Value);
            int height = int.Parse(match.Groups[2].Value);

            // Simulate byte size: assume 3 bytes per pixel (RGB)
            int byteCount = width * height * 3;
            var content = new ByteArrayContent(new byte[byteCount]);

            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = content
            };

            return response;
        });

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            DownloadSizes = new[] { 100, 200, 500, 1000, 1500, 2000, 3000, 3500, 4000 },
            DownloadTest = new()
            {
                DownloadParallelTasks = 1,
                DownloadSizeMb = downloadSizeMb
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

        // When
        var result = await speedtest.GetDownloadSpeedAsync(server, TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        result.ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(0);

        // HACK: Actual bytes should be very close to the intended download size.
        // Incomplete tasks makes this difficult to test so use the following workaround:
        result.BytesProcessed.ShouldBeLessThanOrEqualTo((long)(2 * downloadSizeMb * 1024 * 1024));
    }

    [Fact]
    public async Task GetDownloadSpeedAsync_ShouldReportProgress_RespectDownloadSize()
    {
        // Given
        const int downloadSizeMb = 2;

        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond(request =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(new byte[512 * 1024])
            };

            return response;
        });

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            DownloadSizes = new[] { 100 },
            DownloadSizeIterations = 10,
            DownloadTest = new()
            {
                DownloadParallelTasks = 1,
                DownloadSizeMb = downloadSizeMb
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient, timeProviderOverride: new ControlledTimeProvider(ClockStart));
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };
        var progressReports = new List<int>();

        // When
        var result = await speedtest.GetDownloadSpeedAsync(server, new SynchronousProgress<SpeedTestProgress>(progress => progressReports.Add(progress.PercentageComplete)), TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        result.ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
        result.BytesProcessed.ShouldBe(4 * 512 * 1024);
        progressReports.ShouldNotBeNull();
        progressReports.ShouldBe(new[] { 25, 50, 75, 100 });
    }

    [Fact]
    public async Task GetDownloadSpeedAsync_ShouldCancel_WhenTokenIsCancelled()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();

        var httpClient = mockHttp.ToHttpClient();
        var speedtest = new OoklaSpeedtest(httpClientOverride: httpClient);
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

        using var cts = new CancellationTokenSource();
        var backend = RespondByCancelling(mockHttp, cts);

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetDownloadSpeedAsync(server, cts.Token));

        // Then
        exception.ShouldNotBeNull();
        exception.ShouldBeAssignableTo<OperationCanceledException>();
        backend.EveryRequestWasCancelled.ShouldBeTrue();
    }

    [Fact]
    public async Task GetDownloadSpeedAsync_ShouldReportProgress_WhileDownloading()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond("text/plain", new string('X', 1024));

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            DownloadSizes = new[] { 100 },
            DownloadSizeIterations = 4,
            DownloadTest = new()
            {
                DownloadParallelTasks = 1
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient, timeProviderOverride: new ControlledTimeProvider(ClockStart));
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };
        var progressReports = new List<int>();

        // When
        await speedtest.GetDownloadSpeedAsync(server, new SynchronousProgress<SpeedTestProgress>(progress =>
        {
            progressReports.Add(progress.PercentageComplete);
        }), TestContext.Current.CancellationToken);

        // Then
        progressReports.ShouldNotBeNull();
        progressReports.ShouldBe(new[] { 25, 50, 75, 100 });
    }

    [Fact]
    public async Task GetDownloadSpeedAsync_ShouldHandlePartialFailures_AndContinue()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();

        // Fail the first download attempt
        mockHttp.When("http://example.com/random100x100.jpg?r=0").Throw(new HttpRequestException("Simulated failure"));
        mockHttp.When("http://example.com/random100x100.jpg?r=1").Respond("text/plain", new string('X', 1024));

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            DownloadSizes = new[] { 100 },
            DownloadSizeIterations = 2,
            DownloadTest = new()
            {
                DownloadParallelTasks = 1
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient, timeProviderOverride: new ControlledTimeProvider(ClockStart));
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };
        var progressReports = new List<int>();

        // When
        var result = await speedtest.GetDownloadSpeedAsync(server, new SynchronousProgress<SpeedTestProgress>(progress => progressReports.Add(progress.PercentageComplete)), TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        result.BytesProcessed.ShouldBe(1024); // One download was successful
        result.ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
        progressReports.ShouldNotBeNull();
        progressReports.ShouldBe(new[] { 50, 100 });
    }

    [Fact]
    public async Task GetDownloadSpeedAsync_ShouldCompleteWithZeroBytes_WhenAllDownloadsFail()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Throw(new HttpRequestException("Network failure"));

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            DownloadSizes = new[] { 100 },
            DownloadSizeIterations = 5,
            DownloadTest = new()
            {
                DownloadParallelTasks = 1
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

        // When
        var result = await speedtest.GetDownloadSpeedAsync(server, TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        result.BytesProcessed.ShouldBe(0); // All downloads failed
        result.ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task GetDownloadSpeedAsync_ShouldTreatErrorResponsesAsFailures(HttpStatusCode errorCode)
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond(errorCode);

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            DownloadSizes = new[] { 100 },
            DownloadSizeIterations = 3,
            DownloadTest = new()
            {
                DownloadParallelTasks = 1
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

        // When
        var result = await speedtest.GetDownloadSpeedAsync(server, TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        result.BytesProcessed.ShouldBe(0); // All downloads returned error status
        result.ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task GetDownloadSpeedAsync_ShouldCompleteSuccessfully_WhenServerReturnsZeroBytes()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond(request =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(Array.Empty<byte>())
            };
            return response;
        });

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            DownloadSizes = new[] { 100 },
            DownloadSizeIterations = 3,
            DownloadTest = new()
            {
                DownloadParallelTasks = 1
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

        // When
        var result = await speedtest.GetDownloadSpeedAsync(server, TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        result.BytesProcessed.ShouldBe(0); // Server returned empty responses
        result.ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task GetDownloadSpeedAsync_WithProgress_ShouldNotPropagateException_WhenProgressCallbackThrows()
    {

        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond("text/plain", new string('X', 1024));

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            DownloadSizes = new[] { 100 },
            DownloadSizeIterations = 4,
            DownloadTest = new()
            {
                DownloadParallelTasks = 1
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetDownloadSpeedAsync(server, new SynchronousProgress<SpeedTestProgress>(progress =>
        {
            // A throwing progress callback is the consumer's bug; OoklaSpeedtest must isolate it
            // so the measurement still completes. SynchronousProgress runs the throw inline, so
            // this exercises production isolation (not System.Progress<T>'s async swallowing).
            throw new InvalidOperationException();
        }), TestContext.Current.CancellationToken));

        // Then
        exception.ShouldBeNull();
    }

    [Fact]
    public async Task GetDownloadSpeedAsync_WithProgress_ShouldReportBytesAndElapsedTime()
    {
        // Given a held clock, so the exact report count below is the four the finishing requests
        // send. The paced mid-request report is timed on this clock, so a transfer measured on the
        // wall clock would gain an extra report whenever a chunk happened to arrive a quarter of a
        // second after the transfer began, and every index here would shift.
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond("text/plain", new string('X', 1024));

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            DownloadSizes = new[] { 100 },
            DownloadSizeIterations = 4,
            DownloadTest = new()
            {
                DownloadParallelTasks = 1
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient, timeProviderOverride: new ControlledTimeProvider(ClockStart));
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };
        var progressReports = new List<SpeedTestProgress>();

        // When
        await speedtest.GetDownloadSpeedAsync(server, new SynchronousProgress<SpeedTestProgress>(progress =>
        {
            progressReports.Add(progress);
        }), TestContext.Current.CancellationToken);

        // Then
        progressReports.ShouldNotBeEmpty();
        progressReports.Count.ShouldBe(4);

        // Validate BytesProcessed grows by 1024 on each progress report
        progressReports[0].BytesProcessed.ShouldBe(1024);
        progressReports[1].BytesProcessed.ShouldBe(2048);
        progressReports[2].BytesProcessed.ShouldBe(3072);
        progressReports[3].BytesProcessed.ShouldBe(4096);

        // Validate ElapsedMilliseconds increases on each progress report
        progressReports[0].ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
        progressReports[1].ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(progressReports[0].ElapsedMilliseconds);
        progressReports[2].ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(progressReports[1].ElapsedMilliseconds);
        progressReports[3].ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(progressReports[2].ElapsedMilliseconds);
    }

    #endregion

    #region --- GetUploadSpeedAsync ---

    [Fact]
    public async Task GetUploadSpeedAsync_ShouldReturnSpeedTestResult_WhenSuccessful()
    {
        // Given
        long actualBytes = 0;

        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond(async request =>
        {
            if (request != null && request.Content != null)
            {
                var body = await request.Content.ReadAsByteArrayAsync();

                Interlocked.Add(ref actualBytes, body.LongLength);
            }
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            UploadTest = new()
            {
                UploadParallelTasks = 1
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

        // When
        var result = await speedtest.GetUploadSpeedAsync(server, TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        result.ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
        result.BytesProcessed.ShouldBe(actualBytes);
    }

    [Theory]
    [InlineData(1)]   // 1MB
    [InlineData(5)]   // 5MB
    [InlineData(10)]  // 10MB
    [InlineData(20)]  // 20MB
    [InlineData(40)]  // 40MB
    [InlineData(100)] // 100MB
    public async Task GetUploadSpeedAsync_ShouldRespectUploadSize(int uploadSizeMb)
    {
        // Given
        long actualBytes = 0;

        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond(async request =>
        {
            if (request?.Content != null)
            {
                var body = await request.Content.ReadAsByteArrayAsync();
                Interlocked.Add(ref actualBytes, body.LongLength);
            }
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            UploadTest = new()
            {
                UploadParallelTasks = 1,
                UploadSizeMb = uploadSizeMb
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

        // When
        var result = await speedtest.GetUploadSpeedAsync(server, TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        result.ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(0);

        // HACK: Actual bytes should be very close to the intended upload size.
        // Incomplete tasks makes this difficult to test so use the following workaround:
        actualBytes.ShouldBeLessThanOrEqualTo((long)(2 * uploadSizeMb * 1024 * 1024));
    }

    [Fact]
    public async Task GetUploadSpeedAsync_ShouldReportProgress_RespectUploadSize()
    {
        // Given
        const int uploadSizeMb = 2;

        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond(_ => new HttpResponseMessage(HttpStatusCode.OK));

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            UploadTest = new()
            {
                UploadIncrements = 1,
                UploadSizeIncrementKb = 512,
                UploadSizeIterations = 10,
                UploadParallelTasks = 1,
                UploadSizeMb = uploadSizeMb
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient, timeProviderOverride: new ControlledTimeProvider(ClockStart));
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };
        var progressReports = new List<int>();

        // When
        var result = await speedtest.GetUploadSpeedAsync(server, new SynchronousProgress<SpeedTestProgress>(progress => progressReports.Add(progress.PercentageComplete)), TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        result.ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
        result.BytesProcessed.ShouldBe(4 * 512 * 1024);
        progressReports.ShouldNotBeNull();
        progressReports.ShouldBe(new[] { 25, 50, 75, 100 });
    }

    [Fact]
    public async Task GetUploadSpeedAsync_ShouldCancel_WhenTokenIsCancelled()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();

        var httpClient = mockHttp.ToHttpClient();
        var speedtest = new OoklaSpeedtest(httpClientOverride: httpClient);
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

        using var cts = new CancellationTokenSource();
        var backend = RespondByCancelling(mockHttp, cts);

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetUploadSpeedAsync(server, cts.Token));

        // Then
        exception.ShouldNotBeNull();
        exception.ShouldBeAssignableTo<OperationCanceledException>();
        backend.EveryRequestWasCancelled.ShouldBeTrue();
    }

    [Fact]
    public async Task GetUploadSpeedAsync_ShouldReportProgress_WhileUploading()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond(HttpStatusCode.OK);

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            UploadTest = new()
            {
                UploadIncrements = 1,
                UploadSizeIterations = 10,
                UploadParallelTasks = 1
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient, timeProviderOverride: new ControlledTimeProvider(ClockStart));
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };
        var progressReports = new List<int>();

        // When
        await speedtest.GetUploadSpeedAsync(server, new SynchronousProgress<SpeedTestProgress>(progress =>
        {
            progressReports.Add(progress.PercentageComplete);
        }), TestContext.Current.CancellationToken);

        // Then
        progressReports.ShouldNotBeNull();
        progressReports.ShouldBe(new[] { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100 });
    }

    [Fact]
    public async Task GetUploadSpeedAsync_ShouldHandlePartialFailures_AndContinue()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();

        // Fail the first upload attempt
        var failureTriggered = false;
        mockHttp.When("*").Respond(request =>
        {
            if (!failureTriggered)
            {
                failureTriggered = true;
                throw new HttpRequestException("Simulated failure");
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            UploadTest = new()
            {
                UploadIncrements = 1,
                UploadSizeIterations = 10,
                UploadParallelTasks = 1
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient, timeProviderOverride: new ControlledTimeProvider(ClockStart));
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };
        var progressReports = new List<int>();

        // When
        var result = await speedtest.GetUploadSpeedAsync(server, new SynchronousProgress<SpeedTestProgress>(progress => progressReports.Add(progress.PercentageComplete)), TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        result.BytesProcessed.ShouldBeGreaterThan(0); // 9 of 10 uploads succeeded
        result.ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
        progressReports.ShouldNotBeNull();
        progressReports.ShouldBe(new[] { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100 });
    }

    [Fact]
    public async Task GetUploadSpeedAsync_ShouldCompleteWithZeroBytes_WhenAllUploadsFail()
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Throw(new HttpRequestException("Network failure"));

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            UploadTest = new()
            {
                UploadIncrements = 1,
                UploadSizeIterations = 5,
                UploadParallelTasks = 1
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

        // When
        var result = await speedtest.GetUploadSpeedAsync(server, TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        result.BytesProcessed.ShouldBe(0); // All uploads failed
        result.ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task GetUploadSpeedAsync_ShouldTreatErrorResponsesAsFailures(HttpStatusCode errorCode)
    {
        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond(errorCode);

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            UploadTest = new()
            {
                UploadIncrements = 1,
                UploadSizeIterations = 3,
                UploadParallelTasks = 1
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

        // When
        var result = await speedtest.GetUploadSpeedAsync(server, TestContext.Current.CancellationToken);

        // Then
        result.ShouldNotBeNull();
        // A non-success status is a failed request. The mock rejects without reading the body, so
        // nothing was sent and the figure is zero.
        result.BytesProcessed.ShouldBe(0);
        result.RequestsSucceeded.ShouldBe(0);
        result.RequestsFailed.ShouldBeGreaterThan(0);
        result.ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task GetUploadSpeedAsync_WithProgress_ShouldNotPropagateException_WhenProgressCallbackThrows()
    {

        // Given
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond(HttpStatusCode.OK);

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            UploadTest = new()
            {
                UploadIncrements = 1,
                UploadSizeIterations = 4,
                UploadParallelTasks = 1
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient);
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetUploadSpeedAsync(server, new SynchronousProgress<SpeedTestProgress>(progress =>
        {
            // A throwing progress callback is the consumer's bug; OoklaSpeedtest must isolate it
            // so the measurement still completes. SynchronousProgress runs the throw inline, so
            // this exercises production isolation (not System.Progress<T>'s async swallowing).
            throw new InvalidOperationException();
        }), TestContext.Current.CancellationToken));

        // Then
        exception.ShouldBeNull();
    }

    [Fact]
    public async Task GetUploadSpeedAsync_WithProgress_ShouldReportBytesAndElapsedTime()
    {
        // Given a held clock, for the same reason as the download twin above: the paced
        // mid-request report is timed on it, and on the wall clock this exact count would gain an
        // extra report whenever a chunk landed a quarter of a second into the transfer.
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond(HttpStatusCode.OK);

        var httpClient = mockHttp.ToHttpClient();
        var settings = new OoklaSpeedtestSettings
        {
            UploadTest = new()
            {
                UploadIncrements = 1,
                UploadSizeIncrementKb = 1,
                UploadSizeIterations = 4,
                UploadParallelTasks = 1
            }
        };

        var speedtest = new OoklaSpeedtest(settings, httpClient, timeProviderOverride: new ControlledTimeProvider(ClockStart));
        var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };
        var progressReports = new List<SpeedTestProgress>();

        // When
        await speedtest.GetUploadSpeedAsync(server, new SynchronousProgress<SpeedTestProgress>(progress =>
        {
            progressReports.Add(progress);
        }), TestContext.Current.CancellationToken);

        // Then
        progressReports.ShouldNotBeEmpty();
        progressReports.Count.ShouldBe(4);

        // Validate BytesProcessed grows by 1024 on each progress report
        progressReports[0].BytesProcessed.ShouldBe(1024);
        progressReports[1].BytesProcessed.ShouldBe(2048);
        progressReports[2].BytesProcessed.ShouldBe(3072);
        progressReports[3].BytesProcessed.ShouldBe(4096);

        // Validate ElapsedMilliseconds increases on each progress report
        progressReports[0].ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
        progressReports[1].ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(progressReports[0].ElapsedMilliseconds);
        progressReports[2].ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(progressReports[1].ElapsedMilliseconds);
        progressReports[3].ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(progressReports[2].ElapsedMilliseconds);
    }

    #endregion
}
