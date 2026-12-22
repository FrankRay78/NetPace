using NetPace.Core.Clients.LibreSpeed;
using NetPace.Core.Clients.Ookla;

namespace NetPace.Core.Tests;

/// <summary>
/// Disposing a provider: what it releases, what it leaves to its owner, and what a disposed provider
/// refuses.
/// </summary>
public sealed class SpeedTestProviderBaseTests
{
    private const string ServerUrl = "http://server.example/upload.php";

    private static readonly Server TestServer = new() { Sponsor = "Test", Url = ServerUrl };

    public static TheoryData<Type> Providers => new() { typeof(OoklaSpeedtest), typeof(LibreSpeedtest) };

    public static TheoryData<string, Func<ISpeedTestService, Task>> Operations => new()
    {
        { "servers", provider => provider.GetServersAsync() },
        { "latency", provider => provider.GetServerLatencyAsync(TestServer) },
        { "latency with progress", provider => provider.GetServerLatencyAsync(TestServer, new NullProgress<LatencyTestProgress>()) },
        { "latency with diagnostics", provider => provider.GetServerLatencyAsync(TestServer, null, null) },
        { "latency by URL", provider => provider.GetServerLatencyAsync(ServerUrl) },
        { "latency by URL with progress", provider => provider.GetServerLatencyAsync(ServerUrl, new NullProgress<LatencyTestProgress>()) },
        { "latency by URL with diagnostics", provider => provider.GetServerLatencyAsync(ServerUrl, null, null) },
        // The only row that fails if the by-URL overload loses its own disposed check.
        { "latency by blank URL", provider => provider.GetServerLatencyAsync(string.Empty) },
        { "screening", provider => provider.GetFastestServerByLatencyAsync([TestServer]) },
        { "screening with progress", provider => provider.GetFastestServerByLatencyAsync([TestServer], new NullProgress<SpeedTestProgress>()) },
        { "screening with diagnostics", provider => provider.GetFastestServerByLatencyAsync([TestServer], null, null) },
        { "screening nothing", provider => provider.GetFastestServerByLatencyAsync([]) },
        { "download", provider => provider.GetDownloadSpeedAsync(TestServer) },
        { "download with progress", provider => provider.GetDownloadSpeedAsync(TestServer, new NullProgress<SpeedTestProgress>()) },
        { "download with diagnostics", provider => provider.GetDownloadSpeedAsync(TestServer, null, null) },
        { "upload", provider => provider.GetUploadSpeedAsync(TestServer) },
        { "upload with progress", provider => provider.GetUploadSpeedAsync(TestServer, new NullProgress<SpeedTestProgress>()) },
        { "upload with diagnostics", provider => provider.GetUploadSpeedAsync(TestServer, null, null) },
    };

    /// <summary>
    /// A provider of the given kind, on either a client the caller supplies or one it builds, and so
    /// owns, around <paramref name="ownedHandler"/>.
    /// </summary>
    private static SpeedTestProviderBase Create(Type provider, HttpClient? suppliedClient = null, HttpMessageHandler? ownedHandler = null)
    {
        var latency = new Settings.LatencyTestSettings { LatencyTestIterations = 1, LatencyTestIntervalMilliseconds = 0 };

        return provider == typeof(OoklaSpeedtest)
            ? new OoklaSpeedtest(new OoklaSpeedtestSettings { LatencyTest = latency }, suppliedClient, null, null, ownedHandler)
            : new LibreSpeedtest(new LibreSpeedtestSettings { LatencyTest = latency }, suppliedClient, null, null, ownedHandler);
    }

    /// <summary>A handler answering the latency probe as a server of the provider's kind does.</summary>
    private static DisposalTrackingHandler HandlerFor(Type provider) =>
        provider == typeof(OoklaSpeedtest) ? new DisposalTrackingHandler() : new DisposalTrackingHandler(string.Empty);

    // SCENARIO: Disposing a provider releases the client it created
    [Theory]
    [MemberData(nameof(Providers))]
    public async Task Dispose_AProviderThatCreatedItsClient_ReleasesWhatItOpened(Type provider)
    {
        // Given a provider constructed without an HTTP client, that has run a test
        var handler = HandlerFor(provider);
        ISpeedTestService speedTester = Create(provider, ownedHandler: handler);
        await speedTester.GetServerLatencyAsync(TestServer, TestContext.Current.CancellationToken);

        // When
        speedTester.Dispose();

        // Then
        Assert.True(handler.IsDisposed);
    }

    // SCENARIO: Disposing a provider releases the client it created
    [Theory]
    [MemberData(nameof(Providers))]
    public async Task Dispose_AProviderOnItsDefaultClient_DisposesThatClient(Type provider)
    {
        // Given the client a provider builds when neither a client nor a handler is handed to it
        var speedTester = Create(provider);
        var client = speedTester.Client;

        // When
        speedTester.Dispose();

        // Then the client refuses the request before anything is sent
        await Assert.ThrowsAsync<ObjectDisposedException>(() => client.GetAsync(ServerUrl, TestContext.Current.CancellationToken));
    }

    // SCENARIO: Disposing a provider leaves a supplied client usable
    [Theory]
    [MemberData(nameof(Providers))]
    public async Task Dispose_AProviderOnASuppliedClient_LeavesTheClientUsable(Type provider)
    {
        // Given
        var handler = HandlerFor(provider);
        using var client = new HttpClient(handler);
        ISpeedTestService speedTester = Create(provider, suppliedClient: client);
        await speedTester.GetServerLatencyAsync(TestServer, TestContext.Current.CancellationToken);
        var requestsBeforeDisposal = handler.RequestCount;

        // When
        speedTester.Dispose();
        using var response = await client.GetAsync(ServerUrl, TestContext.Current.CancellationToken);

        // Then
        Assert.False(handler.IsDisposed);
        Assert.True(response.IsSuccessStatusCode);
        Assert.Equal(requestsBeforeDisposal + 1, handler.RequestCount);
    }

    // SCENARIO: A disposed provider refuses further use
    [Theory]
    [MemberData(nameof(Operations))]
    public async Task AnyOperation_OnADisposedProvider_ThrowsObjectDisposedException(string operation, Func<ISpeedTestService, Task> invoke)
    {
        _ = operation;

        foreach (var provider in new[] { typeof(OoklaSpeedtest), typeof(LibreSpeedtest) })
        {
            // Given
            var handler = HandlerFor(provider);
            using var client = new HttpClient(handler);
            ISpeedTestService speedTester = Create(provider, suppliedClient: client);
            speedTester.Dispose();

            // When / Then
            await Assert.ThrowsAsync<ObjectDisposedException>(() => invoke(speedTester));
            Assert.Equal(0, handler.RequestCount);
        }
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public void Dispose_ASecondTime_DoesNotThrow(Type provider)
    {
        // Given
        var speedTester = Create(provider);
        speedTester.Dispose();

        // When
        var exception = Record.Exception(speedTester.Dispose);

        // Then
        Assert.Null(exception);
    }
}
