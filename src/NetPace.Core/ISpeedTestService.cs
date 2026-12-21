namespace NetPace.Core;

/// <summary>
/// Interface for performing internet speed tests.
/// </summary>
/// <remarks>
/// Implementations of this interface should favor allowing network-related exceptions (e.g., timeouts, connection failures)
/// to propagate to the caller rather than catching and suppressing them. This approach enables consumers of the library
/// to implement their own error handling strategies that align with their application's needs. The exception is the
/// per-request outcomes of a download or upload test, which are aggregated into the returned result's counts.
/// <para>
/// A request abandoned at a timeout and a caller that asked to stop both arrive as an
/// <see cref="OperationCanceledException"/>, so wherever a timeout surfaces as an exception, implementations raise it
/// in the shape .NET's own HTTP client uses for <see cref="System.Net.Http.HttpClient.Timeout"/>: a cancellation carrying a
/// <see cref="TimeoutException"/> as its <see cref="Exception.InnerException"/>. A caller can therefore tell a
/// timeout from its own cancellation without knowing which timeout applied, and a caller that does not inspect the
/// exception is no worse off than before.
/// </para>
/// <para>
/// The latency, download and upload measurements take a second token alongside that one: a
/// <c>stopAndReportToken</c> that asks for the measurement taken so far rather than abandoning it.
/// Two tokens because the two answers differ - a cancellation gives the caller nothing, while a
/// stop gives it a figure measured over the time the test was allowed. A caller that wants only
/// the first passes nothing for the second, and nothing changes for it.
/// </para>
/// <para>
/// Dispose of a provider once you have finished with it, so that what it opened for itself is released. An
/// <see cref="System.Net.Http.HttpClient"/> you supplied to a provider is left to you: the provider never disposes it.
/// NetPace's providers throw <see cref="ObjectDisposedException"/> from every method but <c>Dispose</c> once disposed, whereas its test
/// doubles hold nothing and keep answering. Disposing a provider while one of its calls is still running is not
/// supported. An implementation with nothing to release implements <see cref="IDisposable.Dispose"/> as doing nothing.
/// </para>
/// </remarks>
public interface ISpeedTestService : IDisposable
{
    /// <summary>
    /// Retrieves a list of available test servers.
    /// </summary>
    /// <param name="cancellationToken">The token to allow the operation to be cancelled.</param>
    /// <returns>An array of available servers that can be used for speed testing.</returns>
    /// <exception cref="NotSupportedException">
    /// Thrown by a provider that publishes no server list to read, and whose server must
    /// therefore be named by its URL. Screening a list supplied by the caller still works.
    /// </exception>
    public Task<IServer[]> GetServersAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Measures the network latency (ping) to the specified server.
    /// </summary>
    /// <param name="server">The server to measure latency against.</param>
    /// <param name="cancellationToken">The token to allow the operation to be cancelled.</param>
    /// <returns>The server, and its latency and jitter in milliseconds.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the provider is configured with a non-positive latency probe timeout or latency iteration count.</exception>
    public Task<LatencyTestResult> GetServerLatencyAsync(IServer server, CancellationToken cancellationToken = default);

    /// <summary>
    /// Measures the network latency (ping) to the specified server.
    /// </summary>
    /// <param name="server">The server to measure latency against.</param>
    /// <param name="progress">A progress reporter that receives latency test progress updates.</param>
    /// <param name="cancellationToken">The token to allow the operation to be cancelled.</param>
    /// <returns>The server, and its latency and jitter in milliseconds.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the provider is configured with a non-positive latency probe timeout or latency iteration count.</exception>
    public Task<LatencyTestResult> GetServerLatencyAsync(IServer server, IProgress<LatencyTestProgress> progress, CancellationToken cancellationToken = default);

    /// <summary>
    /// Measures the network latency (ping) to the specified server, reporting per-request detail.
    /// </summary>
    /// <param name="server">The server to measure latency against.</param>
    /// <param name="progress">A progress reporter that receives latency test progress updates, or <see langword="null"/> for none.</param>
    /// <param name="diagnostics">A reporter that receives one <see cref="RequestDiagnostic"/> per request, or <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">The token to allow the operation to be cancelled.</param>
    /// <param name="stopAndReportToken">
    /// A token that asks the measurement to stop and report the probes that have already answered,
    /// rather than to abandon it. With no probe answered there is no figure to report, so the stop
    /// surfaces as an <see cref="OperationCanceledException"/>. Distinct from
    /// <paramref name="cancellationToken"/>, which abandons the measurement whatever it has.
    /// </param>
    /// <returns>The server, and its latency and jitter in milliseconds.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the provider is configured with a non-positive latency probe timeout or latency iteration count.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="stopAndReportToken"/> fires before any probe has answered.</exception>
    public Task<LatencyTestResult> GetServerLatencyAsync(IServer server, IProgress<LatencyTestProgress>? progress, IProgress<RequestDiagnostic>? diagnostics, CancellationToken cancellationToken = default, CancellationToken stopAndReportToken = default);

    /// <summary>
    /// Measures the network latency (ping) to the specified server.
    /// </summary>
    /// <remarks>
    /// No sponsor name is known for a server named by URL alone, so the returned server carries
    /// the given URL, no location, and the placeholder sponsor <see cref="Server.UnknownSponsor"/>.
    /// </remarks>
    /// <param name="serverUrl">The server to measure latency against.</param>
    /// <param name="cancellationToken">The token to allow the operation to be cancelled.</param>
    /// <returns>The server, and its latency and jitter in milliseconds.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the provider is configured with a non-positive latency probe timeout or latency iteration count.</exception>
    public Task<LatencyTestResult> GetServerLatencyAsync(string serverUrl, CancellationToken cancellationToken = default);

    /// <summary>
    /// Measures the network latency (ping) to the specified server.
    /// </summary>
    /// <remarks>
    /// The returned server carries the placeholder sponsor <see cref="Server.UnknownSponsor"/> - see
    /// <see cref="GetServerLatencyAsync(string, CancellationToken)"/>.
    /// </remarks>
    /// <param name="serverUrl">The server URL to measure latency against.</param>
    /// <param name="progress">A progress reporter that receives latency test progress updates.</param>
    /// <param name="cancellationToken">The token to allow the operation to be cancelled.</param>
    /// <returns>The server, and its latency and jitter in milliseconds.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the provider is configured with a non-positive latency probe timeout or latency iteration count.</exception>
    public Task<LatencyTestResult> GetServerLatencyAsync(string serverUrl, IProgress<LatencyTestProgress> progress, CancellationToken cancellationToken = default);

    /// <summary>
    /// Measures the network latency (ping) to the specified server, reporting per-request detail.
    /// </summary>
    /// <remarks>
    /// The returned server carries the placeholder sponsor <see cref="Server.UnknownSponsor"/> - see
    /// <see cref="GetServerLatencyAsync(string, CancellationToken)"/>.
    /// </remarks>
    /// <param name="serverUrl">The server URL to measure latency against.</param>
    /// <param name="progress">A progress reporter that receives latency test progress updates, or <see langword="null"/> for none.</param>
    /// <param name="diagnostics">A reporter that receives one <see cref="RequestDiagnostic"/> per request, or <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">The token to allow the operation to be cancelled.</param>
    /// <param name="stopAndReportToken">
    /// A token that asks the measurement to stop and report the probes that have already answered,
    /// rather than to abandon it. With no probe answered there is no figure to report, so the stop
    /// surfaces as an <see cref="OperationCanceledException"/>. Distinct from
    /// <paramref name="cancellationToken"/>, which abandons the measurement whatever it has.
    /// </param>
    /// <returns>The server, and its latency and jitter in milliseconds.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the provider is configured with a non-positive latency probe timeout or latency iteration count.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="stopAndReportToken"/> fires before any probe has answered.</exception>
    public Task<LatencyTestResult> GetServerLatencyAsync(string serverUrl, IProgress<LatencyTestProgress>? progress, IProgress<RequestDiagnostic>? diagnostics, CancellationToken cancellationToken = default, CancellationToken stopAndReportToken = default);

    /// <summary>
    /// Screens every given server and returns the fastest one that could be reached.
    /// </summary>
    /// <remarks>
    /// Screening is a cheap ranking pass, not a measurement: every server is screened under one
    /// overall ceiling, and a server that is reachable but slow ranks lower rather than dropping
    /// out. A server is reachable when at least one of its screening requests completes before the
    /// pass ends - at the ceiling at the latest, and possibly sooner once another server has been
    /// ranked; only a server with no completed request drops out. The latency returned is
    /// therefore a screening figure, and any jitter alongside it is not a measurement - call
    /// <see cref="GetServerLatencyAsync(IServer, CancellationToken)"/> on the winner for figures
    /// to report.
    /// </remarks>
    /// <param name="servers">An array of servers to screen.</param>
    /// <param name="cancellationToken">The token to allow the operation to be cancelled.</param>
    /// <returns>The reachable server with the lowest screening latency, and that latency in milliseconds.</returns>
    /// <exception cref="NoServersAvailableException">Thrown when no given server could be reached.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the provider is configured with a non-positive screening request count or screening ceiling.</exception>
    public Task<LatencyTestResult> GetFastestServerByLatencyAsync(IServer[] servers, CancellationToken cancellationToken = default);

    /// <summary>
    /// Screens every given server and returns the fastest one that could be reached.
    /// </summary>
    /// <remarks>
    /// Screening is a cheap ranking pass, not a measurement: every server is screened under one
    /// overall ceiling, and a server that is reachable but slow ranks lower rather than dropping
    /// out. A server is reachable when at least one of its screening requests completes before the
    /// pass ends - at the ceiling at the latest, and possibly sooner once another server has been
    /// ranked; only a server with no completed request drops out. The latency returned is
    /// therefore a screening figure, and any jitter alongside it is not a measurement - call
    /// <see cref="GetServerLatencyAsync(IServer, CancellationToken)"/> on the winner for figures
    /// to report.
    /// </remarks>
    /// <param name="servers">An array of servers to screen.</param>
    /// <param name="progress">A progress reporter that receives server selection progress updates.</param>
    /// <param name="cancellationToken">The token to allow the operation to be cancelled.</param>
    /// <returns>The reachable server with the lowest screening latency, and that latency in milliseconds.</returns>
    /// <exception cref="NoServersAvailableException">Thrown when no given server could be reached.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the provider is configured with a non-positive screening request count or screening ceiling.</exception>
    public Task<LatencyTestResult> GetFastestServerByLatencyAsync(IServer[] servers, IProgress<SpeedTestProgress> progress, CancellationToken cancellationToken = default);

    /// <summary>
    /// Screens every given server and returns the fastest one that could be reached, reporting
    /// per-request detail for every screening request.
    /// </summary>
    /// <remarks>
    /// Screening is a cheap ranking pass rather than a measurement - see
    /// <see cref="GetFastestServerByLatencyAsync(IServer[], CancellationToken)"/>.
    /// </remarks>
    /// <param name="servers">An array of servers to screen.</param>
    /// <param name="progress">A progress reporter that receives server selection progress updates, or <see langword="null"/> for none.</param>
    /// <param name="diagnostics">A reporter that receives one <see cref="RequestDiagnostic"/> per screening request, or <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">The token to allow the operation to be cancelled.</param>
    /// <returns>The reachable server with the lowest screening latency, and that latency in milliseconds.</returns>
    /// <exception cref="NoServersAvailableException">Thrown when no given server could be reached.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the provider is configured with a non-positive screening request count or screening ceiling.</exception>
    public Task<LatencyTestResult> GetFastestServerByLatencyAsync(IServer[] servers, IProgress<SpeedTestProgress>? progress, IProgress<RequestDiagnostic>? diagnostics, CancellationToken cancellationToken = default);

    /// <summary>
    /// Measures the download speed of the specified server.
    /// </summary>
    /// <param name="server">The server to measure download speed from.</param>
    /// <param name="cancellationToken">The token to allow the operation to be cancelled.</param>
    /// <returns>The result including bytes processed and elapsed time in milliseconds.</returns>
    public Task<SpeedTestResult> GetDownloadSpeedAsync(IServer server, CancellationToken cancellationToken = default);

    /// <summary>
    /// Measures the download speed of the specified server.
    /// </summary>
    /// <param name="server">The server to measure download speed from.</param>
    /// <param name="progress">A progress reporter that receives download progress updates.</param>
    /// <param name="cancellationToken">The token to allow the operation to be cancelled.</param>
    /// <returns>The result including bytes processed and elapsed time in milliseconds.</returns>
    public Task<SpeedTestResult> GetDownloadSpeedAsync(IServer server, IProgress<SpeedTestProgress> progress, CancellationToken cancellationToken = default);

    /// <summary>
    /// Measures the download speed of the specified server, reporting per-request detail.
    /// </summary>
    /// <param name="server">The server to measure download speed from.</param>
    /// <param name="progress">A progress reporter that receives download progress updates, or <see langword="null"/> for none.</param>
    /// <param name="diagnostics">A reporter that receives one <see cref="RequestDiagnostic"/> per request, or <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">The token to allow the operation to be cancelled.</param>
    /// <param name="stopAndReportToken">
    /// A token that asks the measurement to stop and hand back what it has measured so far, rather
    /// than to abandon it. A request still in flight when it fires counts as neither succeeded nor
    /// failed and is recorded with the reason
    /// <see cref="RequestDiagnostic.StoppedByCaller"/>, as is an under-load latency probe still
    /// waiting when it fires, though a probe is not one of the transfer's requests; requests not
    /// yet sent are not sent. The
    /// call returns a result rather than throwing, even where nothing was measured. Distinct from
    /// <paramref name="cancellationToken"/>, which abandons the measurement and produces no result.
    /// </param>
    /// <returns>The result including bytes processed and elapsed time in milliseconds.</returns>
    public Task<SpeedTestResult> GetDownloadSpeedAsync(IServer server, IProgress<SpeedTestProgress>? progress, IProgress<RequestDiagnostic>? diagnostics, CancellationToken cancellationToken = default, CancellationToken stopAndReportToken = default);

    /// <summary>
    /// Measures the upload speed of the specified server.
    /// </summary>
    /// <param name="server">The server to measure upload speed from.</param>
    /// <param name="cancellationToken">The token to allow the operation to be cancelled.</param>
    /// <returns>The result including bytes processed and elapsed time in milliseconds.</returns>
    public Task<SpeedTestResult> GetUploadSpeedAsync(IServer server, CancellationToken cancellationToken = default);

    /// <summary>
    /// Measures the upload speed of the specified server.
    /// </summary>
    /// <param name="server">The server to measure upload speed from.</param>
    /// <param name="progress">A progress reporter that receives upload progress updates.</param>
    /// <param name="cancellationToken">The token to allow the operation to be cancelled.</param>
    /// <returns>The result including bytes processed and elapsed time in milliseconds.</returns>
    public Task<SpeedTestResult> GetUploadSpeedAsync(IServer server, IProgress<SpeedTestProgress> progress, CancellationToken cancellationToken = default);

    /// <summary>
    /// Measures the upload speed of the specified server, reporting per-request detail.
    /// </summary>
    /// <param name="server">The server to measure upload speed from.</param>
    /// <param name="progress">A progress reporter that receives upload progress updates, or <see langword="null"/> for none.</param>
    /// <param name="diagnostics">A reporter that receives one <see cref="RequestDiagnostic"/> per request, or <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">The token to allow the operation to be cancelled.</param>
    /// <param name="stopAndReportToken">
    /// A token that asks the measurement to stop and hand back what it has measured so far, rather
    /// than to abandon it. A request still in flight when it fires counts as neither succeeded nor
    /// failed and is recorded with the reason
    /// <see cref="RequestDiagnostic.StoppedByCaller"/>, as is an under-load latency probe still
    /// waiting when it fires, though a probe is not one of the transfer's requests; requests not
    /// yet sent are not sent. The
    /// call returns a result rather than throwing, even where nothing was measured. Distinct from
    /// <paramref name="cancellationToken"/>, which abandons the measurement and produces no result.
    /// </param>
    /// <returns>The result including bytes processed and elapsed time in milliseconds.</returns>
    public Task<SpeedTestResult> GetUploadSpeedAsync(IServer server, IProgress<SpeedTestProgress>? progress, IProgress<RequestDiagnostic>? diagnostics, CancellationToken cancellationToken = default, CancellationToken stopAndReportToken = default);
}
