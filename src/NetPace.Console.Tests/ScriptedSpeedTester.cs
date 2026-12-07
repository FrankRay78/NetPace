using NetPace.Core;
using NetPace.Core.Clients.Ookla;
using NetPace.Core.Clients.Testing;

namespace NetPace.Console.Tests;

/// <summary>
/// A configurable <see cref="ISpeedTestService"/> for CLI failure scenarios: it always finds a
/// server (Deutsche Telekom-style URL), and returns download/upload
/// results supplied per call index so a test can script clean, partial, and all-failed iterations.
/// </summary>
public sealed class ScriptedSpeedTester : ISpeedTestService
{
    public const string Url = "http://ffm.wsqm.telekom-dienste.de:8080/speedtest/upload.php";

    private int downloadCall;
    private int uploadCall;

    /// <summary>
    /// The server <see cref="GetServersAsync"/> returns. The by-URL latency overloads build their
    /// own server from the URL they are given and do not read this. Settable so a test can supply a
    /// sponsor, location or URL long enough to cross a narrow destination's width.
    /// </summary>
    public IServer Server { get; set; } = new Server { Location = "Frankfurt", Sponsor = "Deutsche Telekom", Url = Url };

    /// <summary>
    /// Whether a measurement reports progress on its way to the result. Off by default: the
    /// failure scenarios this tester was written for care only about the result, and a measurement
    /// that reports nothing is the quietest stand-in for one. A test that watches the live display
    /// turns it on.
    /// </summary>
    public bool ReportsProgress { get; set; }

    /// <summary>
    /// How long <see cref="GetServersAsync"/> takes to return, so a test can hold the live display
    /// that wraps server selection open past its redraw interval. Instant by default.
    /// </summary>
    public TimeSpan ServerSelectionPause { get; set; }

    /// <summary>Supplies the download result for a given zero-based call index.</summary>
    public Func<int, SpeedTestResult> DownloadFactory { get; set; } = _ => Clean(150);

    /// <summary>Supplies the upload result for a given zero-based call index.</summary>
    public Func<int, SpeedTestResult> UploadFactory { get; set; } = _ => Clean(32);

    /// <summary>A clean result: every request succeeded.</summary>
    public static SpeedTestResult Clean(int attempts) =>
        new() { BytesProcessed = 1000, ElapsedMilliseconds = 1000, RequestsSucceeded = attempts, RequestsFailed = 0, Latency = null };

    /// <summary>An all-failed result where nothing arrived: zero bytes, every request failed.</summary>
    public static SpeedTestResult AllFailed(int attempts) =>
        new() { BytesProcessed = 0, ElapsedMilliseconds = 1000, RequestsSucceeded = 0, RequestsFailed = attempts, Latency = null };

    /// <summary>
    /// An all-failed result that still moved data: every request failed, but each delivered
    /// something before it did, so the figure beside the counts is a real speed.
    /// </summary>
    /// <remarks>
    /// The shape a link produces when a server keeps cutting its transfers off, which is what
    /// <see cref="SpeedTestResult.BytesProcessed"/> counting delivered bytes makes possible. Kept
    /// apart from <see cref="AllFailed"/> because the two render differently and both need pinning.
    /// </remarks>
    public static SpeedTestResult AllFailedWithBytes(int attempts) =>
        new() { BytesProcessed = 1000, ElapsedMilliseconds = 1000, RequestsSucceeded = 0, RequestsFailed = attempts, Latency = null };

    /// <summary>A partial result: some requests failed, the rest contributed bytes.</summary>
    public static SpeedTestResult Partial(int attempts, int failed) =>
        new() { BytesProcessed = 1000, ElapsedMilliseconds = 1000, RequestsSucceeded = attempts - failed, RequestsFailed = failed, Latency = null };

    /// <summary>
    /// The one latency result every overload here reports, against whichever server it was asked
    /// about: a fixed figure, with no run of probe times behind it.
    /// </summary>
    private static LatencyTestResult LatencyFor(IServer server) =>
        new() { Server = server, LatencyMilliseconds = 24, MinimumLatencyMilliseconds = null, MaximumLatencyMilliseconds = null, JitterMilliseconds = 3 };

    public void Dispose()
    {
    }

    public Task<IServer[]> GetServersAsync(CancellationToken cancellationToken = default)
    {
        Thread.Sleep(ServerSelectionPause);

        return Task.FromResult(new[] { Server });
    }

    public Task<LatencyTestResult> GetServerLatencyAsync(IServer server, CancellationToken cancellationToken = default) =>
        Task.FromResult(LatencyFor(server));

    public Task<LatencyTestResult> GetServerLatencyAsync(IServer server, IProgress<LatencyTestProgress> progress, CancellationToken cancellationToken = default) =>
        GetServerLatencyAsync(server, cancellationToken);

    public Task<LatencyTestResult> GetServerLatencyAsync(string serverUrl, CancellationToken cancellationToken = default) =>
        Task.FromResult(LatencyFor(new Server { Location = "Frankfurt", Sponsor = "Deutsche Telekom", Url = serverUrl }));

    public Task<LatencyTestResult> GetServerLatencyAsync(string serverUrl, IProgress<LatencyTestProgress> progress, CancellationToken cancellationToken = default) =>
        GetServerLatencyAsync(serverUrl, cancellationToken);

    public Task<LatencyTestResult> GetFastestServerByLatencyAsync(IServer[] servers, CancellationToken cancellationToken = default) =>
        Task.FromResult(LatencyFor(servers[0]));

    public Task<LatencyTestResult> GetFastestServerByLatencyAsync(IServer[] servers, IProgress<SpeedTestProgress> progress, CancellationToken cancellationToken = default) =>
        GetFastestServerByLatencyAsync(servers, cancellationToken);

    public Task<SpeedTestResult> GetDownloadSpeedAsync(IServer server, CancellationToken cancellationToken = default) =>
        GetDownloadSpeedAsync(server, new NullProgress<SpeedTestProgress>(), cancellationToken);

    public Task<SpeedTestResult> GetDownloadSpeedAsync(IServer server, IProgress<SpeedTestProgress> progress, CancellationToken cancellationToken = default) =>
        Task.FromResult(ReportClimbTo(DownloadFactory(downloadCall++), progress));

    public Task<SpeedTestResult> GetUploadSpeedAsync(IServer server, CancellationToken cancellationToken = default) =>
        GetUploadSpeedAsync(server, new NullProgress<SpeedTestProgress>(), cancellationToken);

    public Task<SpeedTestResult> GetUploadSpeedAsync(IServer server, IProgress<SpeedTestProgress> progress, CancellationToken cancellationToken = default) =>
        Task.FromResult(ReportClimbTo(UploadFactory(uploadCall++), progress));

    public Task<LatencyTestResult> GetServerLatencyAsync(IServer server, IProgress<LatencyTestProgress>? progress, IProgress<RequestDiagnostic>? diagnostics, CancellationToken cancellationToken = default, CancellationToken stopAndReportToken = default) =>
        GetServerLatencyAsync(server, cancellationToken);

    public Task<LatencyTestResult> GetServerLatencyAsync(string serverUrl, IProgress<LatencyTestProgress>? progress, IProgress<RequestDiagnostic>? diagnostics, CancellationToken cancellationToken = default, CancellationToken stopAndReportToken = default) =>
        GetServerLatencyAsync(serverUrl, cancellationToken);

    public Task<LatencyTestResult> GetFastestServerByLatencyAsync(IServer[] servers, IProgress<SpeedTestProgress>? progress, IProgress<RequestDiagnostic>? diagnostics, CancellationToken cancellationToken = default) =>
        GetFastestServerByLatencyAsync(servers, cancellationToken);

    public Task<SpeedTestResult> GetDownloadSpeedAsync(IServer server, IProgress<SpeedTestProgress>? progress, IProgress<RequestDiagnostic>? diagnostics, CancellationToken cancellationToken = default, CancellationToken stopAndReportToken = default) =>
        Task.FromResult(ReportClimbTo(DownloadFactory(downloadCall++), progress));

    public Task<SpeedTestResult> GetUploadSpeedAsync(IServer server, IProgress<SpeedTestProgress>? progress, IProgress<RequestDiagnostic>? diagnostics, CancellationToken cancellationToken = default, CancellationToken stopAndReportToken = default) =>
        Task.FromResult(ReportClimbTo(UploadFactory(uploadCall++), progress));

    /// <summary>
    /// Reports progress towards <paramref name="result"/> and returns it, when
    /// <see cref="ReportsProgress"/> is set. Reports nothing otherwise.
    /// </summary>
    private SpeedTestResult ReportClimbTo(SpeedTestResult result, IProgress<SpeedTestProgress>? progress)
    {
        if (progress is null || !ReportsProgress)
        {
            return result;
        }

        foreach (var report in SpeedTestProgressClimb.Towards(result))
        {
            progress.Report(report);
        }

        return result;
    }
}
