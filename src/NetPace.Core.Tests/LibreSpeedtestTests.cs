using System.Net;
using NetPace.Core.Clients.LibreSpeed;
using NetPace.Core.Clients.Ookla;
using NetPace.Core.Settings;
using RichardSzalay.MockHttp;
using Shouldly;

namespace NetPace.Core.Tests;

/// <summary>
/// The LibreSpeed provider: which endpoints it speaks to inside a LibreSpeed install, what it
/// accepts as an answer from them, and what it reports.
/// </summary>
public sealed class LibreSpeedtestTests
{
    private const string InstallUrl = "http://pi.local:8080/";
    private const string PathInstallUrl = "http://nas.local/speedtest/";

    /// <summary>
    /// Settings that keep a test's traffic to a handful of requests and never wait between them.
    /// </summary>
    private static LibreSpeedtestSettings Quick() =>
        new LibreSpeedtestSettings(Profile.Tiny) with
        {
            LatencyTest = new()
            {
                LatencyTestIterations = 3,
                LatencyTestIntervalMilliseconds = 0,
                LoadedLatencyEnabled = false,
            },
        };

    /// <summary>
    /// What a LibreSpeed install answers its ping and upload endpoint with: a success status and no
    /// body at all, which is what the provider reads to tell a LibreSpeed server from a web server.
    /// A fresh response per request, because each is read and disposed by the one that asked.
    /// </summary>
    private static HttpResponseMessage EmptyAnswer() =>
        new(HttpStatusCode.OK) { Content = new StringContent(string.Empty) };

    /// <summary>
    /// Answers every LibreSpeed endpoint as the official image does: an empty body for the ping
    /// and upload endpoint, and a body for garbage. The size of that body is the measurement's
    /// business, not the endpoint's, so it stays small here.
    /// </summary>
    private static MockHttpMessageHandler LibreSpeedServer(string install)
    {
        var mockHttp = new MockHttpMessageHandler();

        mockHttp.When($"{install}backend/empty.php")
                .Respond(_ => EmptyAnswer());

        mockHttp.When($"{install}backend/garbage.php")
                .Respond(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[1024]) });

        return mockHttp;
    }

    private static Server ServerAt(string url) => new() { Url = url, Sponsor = Server.UnknownSponsor };

    [Fact]
    public async Task GetServerLatencyAsync_AgainstALibreSpeedServer_ReportsLatencyAndJitter()
    {
        // SCENARIO: LibreSpeed run reports every measurement

        // Given a reachable LibreSpeed server.
        using var mockHttp = LibreSpeedServer(InstallUrl);
        var speedtest = new LibreSpeedtest(Quick(), mockHttp.ToHttpClient(), new DelayProviderStub());

        // When its latency is measured.
        var result = await speedtest.GetServerLatencyAsync(ServerAt(InstallUrl), TestContext.Current.CancellationToken);

        // Then a figure and its unevenness are reported for that server.
        result.Server.Url.ShouldBe(InstallUrl);
        result.LatencyMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
        result.JitterMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
        result.MinimumLatencyMilliseconds.ShouldNotBeNull();
        result.MaximumLatencyMilliseconds.ShouldNotBeNull();
    }

    [Fact]
    public async Task GetServerLatencyAsync_ProbesThePingEndpointInsideTheInstall()
    {
        // Given a LibreSpeed server, with only its ping endpoint answering.
        using var mockHttp = new MockHttpMessageHandler();
        var probe = mockHttp.Expect($"{InstallUrl}backend/empty.php").Respond(_ => EmptyAnswer());
        var speedtest = new LibreSpeedtest(Quick() with { LatencyTest = new() { LatencyTestIterations = 1, LatencyTestIntervalMilliseconds = 0, LoadedLatencyEnabled = false } }, mockHttp.ToHttpClient(), new DelayProviderStub());

        // When
        await speedtest.GetServerLatencyAsync(ServerAt(InstallUrl), TestContext.Current.CancellationToken);

        // Then that is the endpoint that was asked.
        mockHttp.GetMatchCount(probe).ShouldBe(1);
    }

    /// <summary>
    /// The ways a user names one LibreSpeed install under a path: with and without its trailing
    /// slash, with a query or fragment copied from the browser, and as the page the browser shows.
    /// </summary>
    public static TheoryData<string> FormsOfThePathInstall() => new(
        "http://nas.local/speedtest/",
        "http://nas.local/speedtest",
        "http://nas.local/speedtest/?lang=en#start",
        "http://nas.local/speedtest/index.html",
        "http://nas.local/speedtest/index.htm",
        "http://nas.local/speedtest/index.php",
        "http://nas.local/speedtest/INDEX.HTML");

    [Theory]
    [MemberData(nameof(FormsOfThePathInstall))]
    public async Task GetServerLatencyAsync_ForAnInstallUnderAPath_ProbesInsideThatPath(string given)
    {
        // Given a LibreSpeed install under a path, named in each form a user might give it.
        using var mockHttp = LibreSpeedServer(PathInstallUrl);
        var speedtest = new LibreSpeedtest(Quick(), mockHttp.ToHttpClient(), new DelayProviderStub());

        // When
        var result = await speedtest.GetServerLatencyAsync(ServerAt(given), TestContext.Current.CancellationToken);

        // Then every form tests the same server: the probe lands inside the install path, so the
        // measurement completes rather than failing against the web root.
        result.LatencyMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task GetServerLatencyAsync_WhenThePingEndpointIsNotThere_FailsNamingTheUrl()
    {
        // SCENARIO: Unreachable LibreSpeed server is reported
        //
        // Naming the web root when the install sits under a path is the likeliest way to get this
        // wrong, and the ping endpoint is then not found. That is as much a server that is not
        // LibreSpeed as one answering with a page, so it is reported the same way.

        // Given an address where the ping endpoint is not served.
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond(HttpStatusCode.NotFound);
        var speedtest = new LibreSpeedtest(Quick(), mockHttp.ToHttpClient(), new DelayProviderStub());

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetServerLatencyAsync(ServerAt(InstallUrl), TestContext.Current.CancellationToken));

        // Then the run fails, naming the server that answered wrongly, and reports no measurement.
        exception.ShouldBeOfType<InvalidOperationException>();
        exception.Message.ShouldContain(InstallUrl);
    }

    [Fact]
    public async Task GetServerLatencyAsync_WhenTheServerAnswersWithAnError_FailsNamingTheUrlAndStatusNotAsTheWrongServer()
    {
        // A correct install behind a proxy whose backend is down answers with a server error. The
        // address is right, so the user is told what the server said rather than to recheck it.

        // Given what the run says when the address is wrong.
        using var wrongAddress = new MockHttpMessageHandler();
        wrongAddress.When("*").Respond(HttpStatusCode.NotFound);
        var wrongServer = await Record.ExceptionAsync(() =>
            new LibreSpeedtest(Quick(), wrongAddress.ToHttpClient(), new DelayProviderStub()).GetServerLatencyAsync(ServerAt(InstallUrl), TestContext.Current.CancellationToken));

        // And a server at the right address that fails.
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond(HttpStatusCode.ServiceUnavailable);
        var speedtest = new LibreSpeedtest(Quick(), mockHttp.ToHttpClient(), new DelayProviderStub());

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetServerLatencyAsync(ServerAt(InstallUrl), TestContext.Current.CancellationToken));

        // Then the run fails naming the URL and the status the server gave, and does not tell the
        // user their address is wrong.
        exception.ShouldNotBeNull();
        exception.Message.ShouldContain(InstallUrl);
        exception.Message.ShouldContain("503");
        exception.Message.ShouldNotBe(wrongServer!.Message);
    }

    [Fact]
    public async Task GetServerLatencyAsync_WhenTheServerCannotBeReached_ReportsItAsAnOoklaRunDoes()
    {
        // SCENARIO: Unreachable LibreSpeed server is reported
        //
        // A refused connection or a failed name lookup carries no HTTP status: nothing answered,
        // so it is not a wrong server, and is reported exactly as an Ookla run reports it.

        // Given nothing answering at the address, for either provider.
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Throw(new HttpRequestException("Connection refused"));
        var libreSpeed = new LibreSpeedtest(Quick(), mockHttp.ToHttpClient(), new DelayProviderStub());
        var ookla = new OoklaSpeedtest(httpClientOverride: mockHttp.ToHttpClient(), delayProviderOverride: new DelayProviderStub());

        // When each probes it.
        var libreSpeedFailure = await Record.ExceptionAsync(() => libreSpeed.GetServerLatencyAsync(ServerAt(InstallUrl), TestContext.Current.CancellationToken));
        var ooklaFailure = await Record.ExceptionAsync(() => ookla.GetServerLatencyAsync(ServerAt(InstallUrl), TestContext.Current.CancellationToken));

        // Then the LibreSpeed run fails the way the Ookla run does.
        libreSpeedFailure.ShouldNotBeNull();
        ooklaFailure.ShouldNotBeNull();
        libreSpeedFailure.GetType().ShouldBe(ooklaFailure.GetType());
        libreSpeedFailure.Message.ShouldBe(ooklaFailure.Message);
    }

    [Fact]
    public async Task GetServerLatencyAsync_WhenTheServerAnswersWithAPage_FailsNamingTheUrl()
    {
        // SCENARIO: Unreachable LibreSpeed server is reported
        //
        // The ping endpoint sends no body, so a body is the evidence that whatever answered is not
        // a LibreSpeed server. A plain web server is the case that matters: it answers 200 with a
        // page, which no status check would catch.

        // Given something at the address answers, but with a page.
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("*").Respond("text/html", "<html>It works!</html>");
        var speedtest = new LibreSpeedtest(Quick(), mockHttp.ToHttpClient(), new DelayProviderStub());

        // When
        var exception = await Record.ExceptionAsync(() => speedtest.GetServerLatencyAsync(ServerAt(InstallUrl), TestContext.Current.CancellationToken));

        // Then the run fails, naming the URL that answered wrongly, and reports no measurement.
        exception.ShouldBeOfType<InvalidOperationException>();
        exception.Message.ShouldContain(InstallUrl);
    }

    [Fact]
    public async Task GetDownloadSpeedAsync_AgainstALibreSpeedServer_ReportsBytesAndLatencyUnderLoad()
    {
        // SCENARIO: LibreSpeed run reports every measurement

        // Given a reachable LibreSpeed server, and a download held open until the first under-load
        // probe has been taken, so the figure is reported rather than raced for.
        using var probing = new HeldTransfer();
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When($"{InstallUrl}backend/empty.php")
                .Respond(_ => EmptyAnswer());
        mockHttp.When($"{InstallUrl}backend/garbage.php")
                .Respond(async _ =>
                {
                    await probing.UntilFirstProbeTaken();
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[1024]) };
                });
        var settings = new LibreSpeedtestSettings(Profile.Tiny) with
        {
            LatencyTest = new() { LoadedLatencyIntervalMilliseconds = 1 },
            DownloadRequestCount = 1,
        };
        var speedtest = new LibreSpeedtest(settings, mockHttp.ToHttpClient(), new DelayProviderStub());

        // When
        var result = await speedtest.GetDownloadSpeedAsync(ServerAt(InstallUrl), null, probing.Reporter, TestContext.Current.CancellationToken);

        // Then bytes and a duration are reported, with the latency measured while they moved, from
        // probes sent to the install's own ping endpoint.
        result.BytesProcessed.ShouldBe(1024);
        result.RequestsSucceeded.ShouldBe(1);
        result.ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(0);
        result.Latency.ShouldNotBeNull();
        probing.ProbedUrls.ShouldNotBeEmpty();
        probing.ProbedUrls.ShouldAllBe(url => url == $"{InstallUrl}backend/empty.php");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(1024)]
    public async Task GetDownloadSpeedAsync_AsksGarbageForTheConfiguredMibPerRequest(int requestSizeMib)
    {
        // Given a LibreSpeed server and a two-request download of that many MiB each, from the
        // smallest size garbage.php honours to the largest.
        using var mockHttp = new MockHttpMessageHandler();
        var garbage = mockHttp.When($"{PathInstallUrl}backend/garbage.php")
                              .WithQueryString("ckSize", requestSizeMib.ToString(System.Globalization.CultureInfo.InvariantCulture))
                              .Respond(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[1024]) });
        var settings = new LibreSpeedtestSettings(Profile.Tiny) with
        {
            LatencyTest = new() { LoadedLatencyEnabled = false },
            DownloadRequestSizeMib = requestSizeMib,
            DownloadRequestCount = 2,
        };
        var speedtest = new LibreSpeedtest(settings, mockHttp.ToHttpClient(), new DelayProviderStub());

        // When
        var result = await speedtest.GetDownloadSpeedAsync(ServerAt(PathInstallUrl), TestContext.Current.CancellationToken);

        // Then every request asked garbage.php inside the install for that many MiB.
        mockHttp.GetMatchCount(garbage).ShouldBe(2);
        result.RequestsSucceeded.ShouldBe(2);
    }

    [Fact]
    public async Task GetDownloadSpeedAsync_WhenTheServerClosesTheResponsePartway_CountsWhatArrived()
    {
        // Given a LibreSpeed server that hands over 4 KiB of a download and then closes the
        // connection, which is a server's doing and so reaches every provider alike.
        const int bytesBeforeCutOff = 4096;

        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When($"{InstallUrl}backend/empty.php")
                .Respond(_ => EmptyAnswer());
        mockHttp.When($"{InstallUrl}backend/garbage.php")
                .Respond(_ => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(new CutOffResponseStream(bytesBeforeCutOff))
                });

        var settings = new LibreSpeedtestSettings(Profile.Tiny) with
        {
            LatencyTest = new() { LoadedLatencyEnabled = false },
            DownloadRequestCount = 1,
        };
        var speedtest = new LibreSpeedtest(settings, mockHttp.ToHttpClient(), new DelayProviderStub());

        // When
        var result = await speedtest.GetDownloadSpeedAsync(ServerAt(InstallUrl), TestContext.Current.CancellationToken);

        // Then a LibreSpeed run reports what arrived, as an Ookla run does.
        result.BytesProcessed.ShouldBe(bytesBeforeCutOff);
        result.RequestsSucceeded.ShouldBe(0);
        result.RequestsFailed.ShouldBe(1);
    }

    [Fact]
    public async Task GetUploadSpeedAsync_AgainstALibreSpeedServer_PostsToThePingEndpointAndReportsBytes()
    {
        // SCENARIO: LibreSpeed run reports every measurement

        // Given a reachable LibreSpeed server, and the upload held open until the first under-load
        // probe has been taken, so the figure is reported rather than raced for.
        using var probing = new HeldTransfer();
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, $"{InstallUrl}backend/empty.php")
                .Respond(async request =>
                {
                    // The empty POST that resolves the upload address is answered
                    // at once; only a measured upload, which carries a body, waits.
                    if (request.Content?.Headers.ContentLength > 0)
                    {
                        await probing.UntilFirstProbeTaken();
                    }

                    return EmptyAnswer();
                });
        mockHttp.When(HttpMethod.Get, $"{InstallUrl}backend/empty.php")
                .Respond(_ => EmptyAnswer());
        var settings = new LibreSpeedtestSettings(Profile.Tiny) with
        {
            LatencyTest = new() { LoadedLatencyIntervalMilliseconds = 1 },
        };
        var speedtest = new LibreSpeedtest(settings, mockHttp.ToHttpClient(), new DelayProviderStub());

        // When
        var result = await speedtest.GetUploadSpeedAsync(ServerAt(InstallUrl), null, probing.Reporter, TestContext.Current.CancellationToken);

        // Then the bytes went to the install's upload endpoint, the only address that accepts them,
        // with the under-load figure beside them.
        result.BytesProcessed.ShouldBe(50 * 1024);
        result.RequestsSucceeded.ShouldBe(1);
        result.Latency.ShouldNotBeNull();
    }

    [Fact]
    public async Task GetUploadSpeedAsync_WhenTheInstallRedirectsToHttps_ProbesLatencyWhereTheUploadsLand()
    {
        // The under-load probes time the line the upload is using. Probing the plain-HTTP address
        // instead would time an extra round trip to the redirecting front end on every probe.

        const string redirectedInstall = "https://pi.local/";

        // Given an install whose plain-HTTP address redirects every request to HTTPS, an HTTPS
        // address that answers as LibreSpeed, and the upload held open until the first under-load
        // probe has been taken.
        using var probing = new HeldTransfer();
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When($"{InstallUrl}backend/empty.php")
                .Respond(_ => new HttpResponseMessage(HttpStatusCode.PermanentRedirect)
                {
                    Headers = { Location = new Uri($"{redirectedInstall}backend/empty.php") }
                });
        mockHttp.When(HttpMethod.Post, $"{redirectedInstall}backend/empty.php")
                .Respond(async request =>
                {
                    if (request.Content?.Headers.ContentLength > 0)
                    {
                        await probing.UntilFirstProbeTaken();
                    }

                    return EmptyAnswer();
                });
        mockHttp.When(HttpMethod.Get, $"{redirectedInstall}backend/empty.php")
                .Respond(_ => EmptyAnswer());
        var settings = new LibreSpeedtestSettings(Profile.Tiny) with
        {
            LatencyTest = new() { LoadedLatencyIntervalMilliseconds = 1 },
        };
        var speedtest = new LibreSpeedtest(settings, mockHttp.ToHttpClient(), new DelayProviderStub());

        // When the upload test runs against the address the user named.
        var result = await speedtest.GetUploadSpeedAsync(ServerAt(InstallUrl), null, probing.Reporter, TestContext.Current.CancellationToken);

        // Then the upload is measured, and every under-load probe went to where it landed.
        result.RequestsSucceeded.ShouldBe(1);
        result.Latency.ShouldNotBeNull();
        probing.ProbedUrls.ShouldNotBeEmpty();
        probing.ProbedUrls.ShouldAllBe(url => url == $"{redirectedInstall}backend/empty.php");
    }

    [Fact]
    public async Task GetUploadSpeedAsync_WhenTheInstallRedirectsToHttps_MeasuresTheUploadsWhereTheyLand()
    {
        // A self-hosted install behind a reverse proxy that redirects plain HTTP to HTTPS: the
        // ping and the downloads follow the redirect unnoticed, but a streamed upload body cannot
        // survive it, so the uploads must go straight to where the install really is.

        const string redirectedInstall = "https://pi.local/";

        // Given an install whose plain-HTTP address redirects every request to HTTPS, and an
        // HTTPS address that accepts the uploads.
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, $"{InstallUrl}backend/empty.php")
                .Respond(_ => new HttpResponseMessage(HttpStatusCode.PermanentRedirect)
                {
                    Headers = { Location = new Uri($"{redirectedInstall}backend/empty.php") }
                });
        mockHttp.When(HttpMethod.Post, $"{redirectedInstall}backend/empty.php")
                .Respond(_ => EmptyAnswer());
        var settings = new LibreSpeedtestSettings(Profile.Tiny) with
        {
            LatencyTest = new() { LoadedLatencyEnabled = false },
        };
        var speedtest = new LibreSpeedtest(settings, mockHttp.ToHttpClient(), new DelayProviderStub());

        // When the upload test runs against the address the user named.
        var result = await speedtest.GetUploadSpeedAsync(ServerAt(InstallUrl), TestContext.Current.CancellationToken);

        // Then the uploads are measured rather than failed.
        result.RequestsFailed.ShouldBe(0);
        result.RequestsSucceeded.ShouldBe(1);
        result.BytesProcessed.ShouldBe(50 * 1024);
    }

    [Theory]
    [MemberData(nameof(FormsOfThePathInstall))]
    public async Task GetDownloadSpeedAsync_ForAnInstallUnderAPath_ProbesLatencyInsideThatPath(string given)
    {
        // Given a LibreSpeed install under a path, named in each form a user might give it, and a
        // download held open until the first under-load probe has been taken.
        using var probing = new HeldTransfer();
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When($"{PathInstallUrl}backend/empty.php")
                .Respond(_ => EmptyAnswer());
        mockHttp.When($"{PathInstallUrl}backend/garbage.php")
                .Respond(async _ =>
                {
                    await probing.UntilFirstProbeTaken();
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[1024]) };
                });
        var settings = new LibreSpeedtestSettings(Profile.Tiny) with
        {
            LatencyTest = new() { LoadedLatencyIntervalMilliseconds = 1 },
            DownloadRequestCount = 1,
        };
        var speedtest = new LibreSpeedtest(settings, mockHttp.ToHttpClient(), new DelayProviderStub());

        // When
        var result = await speedtest.GetDownloadSpeedAsync(ServerAt(given), null, probing.Reporter, TestContext.Current.CancellationToken);

        // Then the download and its under-load probes all land inside the install.
        result.RequestsSucceeded.ShouldBe(1);
        probing.ProbedUrls.ShouldNotBeEmpty();
        probing.ProbedUrls.ShouldAllBe(url => url == $"{PathInstallUrl}backend/empty.php");
    }

    [Theory]
    [MemberData(nameof(FormsOfThePathInstall))]
    public async Task GetUploadSpeedAsync_ForAnInstallUnderAPath_UploadsAndProbesInsideThatPath(string given)
    {
        // Given a LibreSpeed install under a path, named in each form a user might give it, and an
        // upload held open until the first under-load probe has been taken.
        using var probing = new HeldTransfer();
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, $"{PathInstallUrl}backend/empty.php")
                .Respond(async request =>
                {
                    if (request.Content?.Headers.ContentLength > 0)
                    {
                        await probing.UntilFirstProbeTaken();
                    }

                    return EmptyAnswer();
                });
        mockHttp.When(HttpMethod.Get, $"{PathInstallUrl}backend/empty.php")
                .Respond(_ => EmptyAnswer());
        var settings = new LibreSpeedtestSettings(Profile.Tiny) with
        {
            LatencyTest = new() { LoadedLatencyIntervalMilliseconds = 1 },
        };
        var speedtest = new LibreSpeedtest(settings, mockHttp.ToHttpClient(), new DelayProviderStub());

        // When
        var result = await speedtest.GetUploadSpeedAsync(ServerAt(given), null, probing.Reporter, TestContext.Current.CancellationToken);

        // Then the upload and its under-load probes all land inside the install.
        result.RequestsFailed.ShouldBe(0);
        result.RequestsSucceeded.ShouldBe(1);
        probing.ProbedUrls.ShouldNotBeEmpty();
        probing.ProbedUrls.ShouldAllBe(url => url == $"{PathInstallUrl}backend/empty.php");
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    [InlineData(1025, 1)]
    [InlineData(1, 0)]
    [InlineData(1, -1)]
    public async Task GetDownloadSpeedAsync_WithARequestShapeGarbageWouldNotHonour_IsRejected(int requestSizeMib, int requestCount)
    {
        // garbage.php answers a ckSize of zero or less with its own default and caps one above
        // 1024, so either would be measured as a size nobody asked for; and no requests at all
        // would report a download that never ran.

        // Given
        using var mockHttp = LibreSpeedServer(InstallUrl);
        var settings = Quick() with { DownloadRequestSizeMib = requestSizeMib, DownloadRequestCount = requestCount };
        var speedtest = new LibreSpeedtest(settings, mockHttp.ToHttpClient(), new DelayProviderStub());

        // When / Then
        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => speedtest.GetDownloadSpeedAsync(ServerAt(InstallUrl)));
    }

    [Fact]
    public async Task GetServersAsync_IsNotSupported()
    {
        // Given a LibreSpeed provider; LibreSpeed publishes no server feed NetPace reads.
        using var mockHttp = LibreSpeedServer(InstallUrl);
        var speedtest = new LibreSpeedtest(Quick(), mockHttp.ToHttpClient(), new DelayProviderStub());

        // When / Then discovery says so rather than returning an empty list.
        await Should.ThrowAsync<NotSupportedException>(() => speedtest.GetServersAsync());
    }

    [Fact]
    public async Task GetFastestServerByLatencyAsync_ScreensACallerSuppliedList()
    {
        // Given two LibreSpeed installs, only one of which answers as LibreSpeed.
        using var mockHttp = new MockHttpMessageHandler();
        mockHttp.When($"{InstallUrl}backend/empty.php")
                .Respond(_ => EmptyAnswer());
        mockHttp.When("*").Respond("text/html", "<html>not librespeed</html>");
        var speedtest = new LibreSpeedtest(Quick(), mockHttp.ToHttpClient(), new DelayProviderStub());

        // When
        var fastest = await speedtest.GetFastestServerByLatencyAsync([ServerAt("http://elsewhere.local/"), ServerAt(InstallUrl)], TestContext.Current.CancellationToken);

        // Then the one that answered as LibreSpeed is chosen, as screening a list does for Ookla.
        fastest.Server.Url.ShouldBe(InstallUrl);
    }

    // SCENARIO: Zero parallel tasks is refused
    [Theory]
    [InlineData(true, 0)]
    [InlineData(true, -1)]
    [InlineData(false, 0)]
    [InlineData(false, -1)]
    public async Task Transfer_ParallelTasksZeroOrNegative_ThrowsArgumentOutOfRangeException(bool download, int parallelTasks)
    {
        // Given a LibreSpeed provider whose count of parallel tasks for the direction cannot run anything
        using var mockHttp = new MockHttpMessageHandler();
        using var httpClient = new HttpClient(mockHttp, disposeHandler: false);
        var settings = download
            ? Quick() with { DownloadTest = new() { DownloadParallelTasks = parallelTasks } }
            : Quick() with { UploadTest = new() { UploadParallelTasks = parallelTasks } };
        var speedtest = new LibreSpeedtest(settings, httpClient);
        var server = new Server { Url = InstallUrl, Sponsor = "Test", Location = "Test" };

        // When the test is run, then it fails at once rather than hanging
        var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => (download ? speedtest.GetDownloadSpeedAsync(server, TestContext.Current.CancellationToken) : speedtest.GetUploadSpeedAsync(server, TestContext.Current.CancellationToken)).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));

        // Then it is rejected by name
        Assert.Equal(download ? nameof(DownloadTestSettings.DownloadParallelTasks) : nameof(UploadTestSettings.UploadParallelTasks), exception.ParamName);
    }

    /// <summary>
    /// Holds a transfer's response until the first under-load probe has been taken, so a test can
    /// assert the figure those probes produce without racing a transfer that would otherwise finish
    /// first and report nothing measured.
    /// </summary>
    /// <remarks>
    /// The probe is observed through the diagnostics channel rather than from the responder that
    /// answered it: the responder returns before the probe's sample has been recorded, so releasing
    /// the transfer there would still race. Every wait carries a hang guard, so a regression that
    /// stops probing fails the test rather than hanging the run.
    /// </remarks>
    private sealed class HeldTransfer : IDisposable
    {
        private static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(10);

        private readonly TaskCompletionSource firstProbeTaken = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<RequestDiagnostic> records = [];

        public IProgress<RequestDiagnostic> Reporter { get; }

        public HeldTransfer()
        {
            Reporter = new SynchronousProgress<RequestDiagnostic>(record =>
            {
                lock (records)
                {
                    records.Add(record);
                }

                if (record is { Kind: RequestKind.LatencyProbe, Outcome: RequestOutcome.Succeeded })
                {
                    firstProbeTaken.TrySetResult();
                }
            });
        }

        /// <summary>The addresses the under-load probes were sent to.</summary>
        public IReadOnlyList<string> ProbedUrls => Snapshot(RequestKind.LatencyProbe).Select(record => record.Url).ToArray();

        public Task UntilFirstProbeTaken() => firstProbeTaken.Task.WaitAsync(HangGuard);

        public void Dispose() => firstProbeTaken.TrySetCanceled();

        private RequestDiagnostic[] Snapshot(RequestKind kind)
        {
            lock (records)
            {
                return records.Where(record => record.Kind == kind).ToArray();
            }
        }
    }
}
