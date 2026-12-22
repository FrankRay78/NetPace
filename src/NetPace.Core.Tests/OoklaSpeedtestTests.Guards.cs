using NetPace.Core.Clients.Ookla;
using NetPace.Core.Settings;

namespace NetPace.Core.Tests;

/// <summary>
/// Guard clause tests for <see cref="OoklaSpeedtest"/>.
/// </summary>
public sealed partial class OoklaSpeedtestTests
{
    public sealed class Guards
    {
        [Fact]
        public async Task GetServerLatencyAsync_Server_Null_ThrowsArgumentNullException()
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            IServer? server = null;

            // When
            var exception = await Assert.ThrowsAsync<ArgumentNullException>(
                () => speedtest.GetServerLatencyAsync(server!, TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("server", exception.ParamName);
        }

        [Fact]
        public async Task GetServerLatencyAsync_IServer_UrlNull_ThrowsArgumentNullException()
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            var server = new Server { Url = null!, Sponsor = "Test", Location = "Test" };

            // When
            var exception = await Assert.ThrowsAsync<ArgumentNullException>(
                () => speedtest.GetServerLatencyAsync(server, TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("server.Url", exception.ParamName);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("\t")]
        public async Task GetServerLatencyAsync_IServer_UrlEmptyOrWhitespace_ThrowsArgumentException(string url)
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            var server = new Server { Url = url, Sponsor = "Test", Location = "Test" };

            // When
            var exception = await Assert.ThrowsAsync<ArgumentException>(
                () => speedtest.GetServerLatencyAsync(server, TestContext.Current.CancellationToken));

            // Then
            Assert.Contains("server.Url", exception.Message);
        }

        [Fact]
        public async Task GetServerLatencyAsync_ServerUrl_Null_ThrowsArgumentNullException()
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            string? serverUrl = null;

            // When
            var exception = await Assert.ThrowsAsync<ArgumentNullException>(
                () => speedtest.GetServerLatencyAsync(serverUrl!, TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("serverUrl", exception.ParamName);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("\t")]
        public async Task GetServerLatencyAsync_ServerUrl_EmptyOrWhitespace_ThrowsArgumentException(string serverUrl)
        {
            // Given
            var speedtest = new OoklaSpeedtest();

            // When
            var exception = await Assert.ThrowsAsync<ArgumentException>(
                () => speedtest.GetServerLatencyAsync(serverUrl, TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("serverUrl", exception.ParamName);
        }

        [Fact]
        public async Task GetServerLatencyAsync_WithProgress_Server_Null_ThrowsArgumentNullException()
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            IServer? server = null;

            // When
            var exception = await Assert.ThrowsAsync<ArgumentNullException>(
                () => speedtest.GetServerLatencyAsync(server!, new NullProgress<LatencyTestProgress>(), TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("server", exception.ParamName);
        }

        [Fact]
        public async Task GetServerLatencyAsync_WithProgress_IServer_UrlNull_ThrowsArgumentNullException()
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            var server = new Server { Url = null!, Sponsor = "Test", Location = "Test" };

            // When
            var exception = await Assert.ThrowsAsync<ArgumentNullException>(
                () => speedtest.GetServerLatencyAsync(server, new NullProgress<LatencyTestProgress>(), TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("server.Url", exception.ParamName);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("\t")]
        public async Task GetServerLatencyAsync_WithProgress_IServer_UrlEmptyOrWhitespace_ThrowsArgumentException(string url)
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            var server = new Server { Url = url, Sponsor = "Test", Location = "Test" };

            // When
            var exception = await Assert.ThrowsAsync<ArgumentException>(
                () => speedtest.GetServerLatencyAsync(server, new NullProgress<LatencyTestProgress>(), TestContext.Current.CancellationToken));

            // Then
            Assert.Contains("server.Url", exception.Message);
        }

        [Fact]
        public async Task GetServerLatencyAsync_ByUrl_WithProgress_ServerUrl_Null_ThrowsArgumentNullException()
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            string? serverUrl = null;

            // When
            var exception = await Assert.ThrowsAsync<ArgumentNullException>(
                () => speedtest.GetServerLatencyAsync(serverUrl!, new NullProgress<LatencyTestProgress>(), TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("serverUrl", exception.ParamName);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("\t")]
        public async Task GetServerLatencyAsync_ByUrl_WithProgress_ServerUrl_EmptyOrWhitespace_ThrowsArgumentException(string serverUrl)
        {
            // Given
            var speedtest = new OoklaSpeedtest();

            // When
            var exception = await Assert.ThrowsAsync<ArgumentException>(
                () => speedtest.GetServerLatencyAsync(serverUrl, new NullProgress<LatencyTestProgress>(), TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("serverUrl", exception.ParamName);
        }

        [Fact]
        public async Task GetFastestServerByLatencyAsync_Servers_Null_ThrowsArgumentNullException()
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            IServer[]? servers = null;

            // When
            var exception = await Assert.ThrowsAsync<ArgumentNullException>(
                () => speedtest.GetFastestServerByLatencyAsync(servers!, TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("servers", exception.ParamName);
        }

        [Fact]
        public async Task GetFastestServerByLatencyAsync_Servers_Empty_ThrowsArgumentException()
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            IServer[] servers = Array.Empty<IServer>();

            // When
            var exception = await Assert.ThrowsAsync<ArgumentException>(
                () => speedtest.GetFastestServerByLatencyAsync(servers, TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("servers", exception.ParamName);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(-100)]
        public async Task GetFastestServerByLatencyAsync_ScreeningRequestCount_NotPositive_ThrowsArgumentOutOfRangeException(int screeningRequestCount)
        {
            // Given a screening count that would send no requests, so every candidate would look
            // unreachable and the run would report that no servers were found.
            var settings = new OoklaSpeedtestSettings
            {
                ServerScreening = new() { ScreeningRequestCount = screeningRequestCount }
            };
            var speedtest = new OoklaSpeedtest(settings);
            IServer[] servers = [new Server { Url = "http://example.com/", Sponsor = "Sponsor", Location = "Location" }];

            // When
            var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => speedtest.GetFastestServerByLatencyAsync(servers, TestContext.Current.CancellationToken));

            // Then
            Assert.Equal(nameof(ServerScreeningSettings.ScreeningRequestCount), exception.ParamName);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(-100)]
        public async Task GetFastestServerByLatencyAsync_ServerTimeoutMilliseconds_NotPositive_ThrowsArgumentOutOfRangeException(int serverTimeoutMilliseconds)
        {
            // Given a screening ceiling that is not a positive span of time. Zero would abandon
            // every candidate before it could answer and report that no servers were found, and a
            // negative value would remove the bound on choosing a server altogether - so the
            // ceiling is rejected up front rather than silently defeating itself.
            var settings = new OoklaSpeedtestSettings
            {
                ServerScreening = new() { ServerTimeoutMilliseconds = serverTimeoutMilliseconds }
            };
            var speedtest = new OoklaSpeedtest(settings);
            IServer[] servers = [new Server { Url = "http://example.com/", Sponsor = "Sponsor", Location = "Location" }];

            // When
            var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => speedtest.GetFastestServerByLatencyAsync(servers, TestContext.Current.CancellationToken));

            // Then
            Assert.Equal(nameof(ServerScreeningSettings.ServerTimeoutMilliseconds), exception.ParamName);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(-100)]
        public async Task GetFastestServerByLatencyAsync_FirstScreeningStageMilliseconds_NotPositive_ThrowsArgumentOutOfRangeException(int firstScreeningStageMilliseconds)
        {
            // Given a first screening stage that is not a positive span of time. Zero would end the
            // first stage before any candidate could be ranked, -1 (Timeout.Infinite) would make the
            // first stage endless and so remove the bound on choosing a server, and any other
            // negative value would throw from inside the pass - so it is rejected up front, as the
            // ceiling it divides is.
            var settings = new OoklaSpeedtestSettings
            {
                ServerScreening = new() { FirstScreeningStageMilliseconds = firstScreeningStageMilliseconds }
            };
            var speedtest = new OoklaSpeedtest(settings);
            IServer[] servers = [new Server { Url = "http://example.com/", Sponsor = "Sponsor", Location = "Location" }];

            // When
            var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => speedtest.GetFastestServerByLatencyAsync(servers, TestContext.Current.CancellationToken));

            // Then
            Assert.Equal(nameof(ServerScreeningSettings.FirstScreeningStageMilliseconds), exception.ParamName);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(-100)]
        public async Task GetServerLatencyAsync_HttpTimeoutMilliseconds_NotPositive_ThrowsArgumentOutOfRangeException(int httpTimeoutMilliseconds)
        {
            // Given a probe timeout that is not a positive span of time. Zero would abandon every
            // probe before it could answer and report a configuration error as a server that never
            // answered, and -1 (Timeout.Infinite) would remove the bound on a probe altogether - so
            // the timeout is rejected up front, as the screening ceiling is.
            using var handler = new CountingHandler();
            using var httpClient = new HttpClient(handler, disposeHandler: false);
            var settings = new OoklaSpeedtestSettings
            {
                LatencyTest = new() { HttpTimeoutMilliseconds = httpTimeoutMilliseconds }
            };
            var speedtest = new OoklaSpeedtest(settings, httpClient);
            var server = new Server { Url = "http://example.com/", Sponsor = "Sponsor", Location = "Location" };

            // When
            var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => speedtest.GetServerLatencyAsync(server, TestContext.Current.CancellationToken));

            // Then it is rejected by name, and no request is sent.
            Assert.Equal(nameof(LatencyTestSettings.HttpTimeoutMilliseconds), exception.ParamName);
            Assert.Equal(0, handler.Requests);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(-100)]
        public async Task GetServerLatencyAsync_LatencyTestIterations_NotPositive_ThrowsArgumentOutOfRangeException(int latencyTestIterations)
        {
            // SCENARIO: A latency iteration count below one is rejected
            // Given a latency iteration count that would send no probes, so the run would end in
            // "Sequence contains no elements" rather than saying which setting was wrong.
            using var handler = new CountingHandler();
            using var httpClient = new HttpClient(handler, disposeHandler: false);
            var settings = new OoklaSpeedtestSettings
            {
                LatencyTest = new() { LatencyTestIterations = latencyTestIterations }
            };
            var speedtest = new OoklaSpeedtest(settings, httpClient);
            var server = new Server { Url = "http://example.com/", Sponsor = "Sponsor", Location = "Location" };

            // When
            var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => speedtest.GetServerLatencyAsync(server, TestContext.Current.CancellationToken));

            // Then it is rejected by name, and no request is sent.
            Assert.Equal(nameof(LatencyTestSettings.LatencyTestIterations), exception.ParamName);
            Assert.Equal(0, handler.Requests);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public async Task GetDownloadSpeedAsync_DownloadSizeIterations_NotPositive_ThrowsArgumentOutOfRangeException(int downloadSizeIterations)
        {
            // SCENARIO: Ookla download settings that request nothing are rejected
            // Given download settings that would request nothing, so the measurement would be of
            // zero bytes rather than a rejected configuration.
            using var handler = new CountingHandler();
            using var httpClient = new HttpClient(handler, disposeHandler: false);
            var settings = new OoklaSpeedtestSettings { DownloadSizeIterations = downloadSizeIterations };
            var speedtest = new OoklaSpeedtest(settings, httpClient);
            var server = new Server { Url = "http://example.com/", Sponsor = "Sponsor", Location = "Location" };

            // When
            var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => speedtest.GetDownloadSpeedAsync(server, TestContext.Current.CancellationToken));

            // Then it is rejected by name, and no request is sent.
            Assert.Equal(nameof(OoklaSpeedtestSettings.DownloadSizeIterations), exception.ParamName);
            Assert.Equal(0, handler.Requests);
        }

        [Fact]
        public async Task GetDownloadSpeedAsync_DownloadSizes_Empty_ThrowsArgumentException()
        {
            // SCENARIO: Ookla download settings that request nothing are rejected
            using var handler = new CountingHandler();
            using var httpClient = new HttpClient(handler, disposeHandler: false);
            var settings = new OoklaSpeedtestSettings { DownloadSizes = [] };
            var speedtest = new OoklaSpeedtest(settings, httpClient);
            var server = new Server { Url = "http://example.com/", Sponsor = "Sponsor", Location = "Location" };

            // When
            var exception = await Assert.ThrowsAsync<ArgumentException>(
                () => speedtest.GetDownloadSpeedAsync(server, TestContext.Current.CancellationToken));

            // Then
            Assert.Equal(nameof(OoklaSpeedtestSettings.DownloadSizes), exception.ParamName);
            Assert.Equal(0, handler.Requests);
        }

        [Fact]
        public async Task GetDownloadSpeedAsync_DownloadSizes_Null_ThrowsArgumentException()
        {
            // SCENARIO: Ookla download settings that request nothing are rejected
            using var handler = new CountingHandler();
            using var httpClient = new HttpClient(handler, disposeHandler: false);
            var settings = new OoklaSpeedtestSettings { DownloadSizes = null! };
            var speedtest = new OoklaSpeedtest(settings, httpClient);
            var server = new Server { Url = "http://example.com/", Sponsor = "Sponsor", Location = "Location" };

            // When
            var exception = await Assert.ThrowsAnyAsync<ArgumentException>(
                () => speedtest.GetDownloadSpeedAsync(server, TestContext.Current.CancellationToken));

            // Then
            Assert.Equal(nameof(OoklaSpeedtestSettings.DownloadSizes), exception.ParamName);
            Assert.Equal(0, handler.Requests);
        }

        [Fact]
        public async Task GetDownloadSpeedAsync_Server_Null_ThrowsArgumentNullException()
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            IServer? server = null;

            // When
            var exception = await Assert.ThrowsAsync<ArgumentNullException>(
                () => speedtest.GetDownloadSpeedAsync(server!, TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("server", exception.ParamName);
        }

        [Fact]
        public async Task GetDownloadSpeedAsync_WithProgress_Server_Null_ThrowsArgumentNullException()
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            IServer? server = null;

            // When
            var exception = await Assert.ThrowsAsync<ArgumentNullException>(
                () => speedtest.GetDownloadSpeedAsync(server!, new NullProgress<SpeedTestProgress>(), TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("server", exception.ParamName);
        }

        [Fact]
        public async Task GetDownloadSpeedAsync_ServerUrl_Null_ThrowsArgumentNullException()
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            var server = new Server { Url = null!, Sponsor = "Test", Location = "Test" };

            // When
            var exception = await Assert.ThrowsAsync<ArgumentNullException>(
                () => speedtest.GetDownloadSpeedAsync(server, new NullProgress<SpeedTestProgress>(), TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("server.Url", exception.ParamName);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("\t")]
        public async Task GetDownloadSpeedAsync_ServerUrl_EmptyOrWhitespace_ThrowsArgumentException(string url)
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            var server = new Server { Url = url, Sponsor = "Test", Location = "Test" };

            // When
            var exception = await Assert.ThrowsAsync<ArgumentException>(
                () => speedtest.GetDownloadSpeedAsync(server, new NullProgress<SpeedTestProgress>(), TestContext.Current.CancellationToken));

            // Then
            Assert.Contains("server.Url", exception.Message);
        }

        [Fact]
        public async Task GetUploadSpeedAsync_Server_Null_ThrowsArgumentNullException()
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            IServer? server = null;

            // When
            var exception = await Assert.ThrowsAsync<ArgumentNullException>(
                () => speedtest.GetUploadSpeedAsync(server!, TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("server", exception.ParamName);
        }

        [Fact]
        public async Task GetUploadSpeedAsync_WithProgress_Server_Null_ThrowsArgumentNullException()
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            IServer? server = null;

            // When
            var exception = await Assert.ThrowsAsync<ArgumentNullException>(
                () => speedtest.GetUploadSpeedAsync(server!, new NullProgress<SpeedTestProgress>(), TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("server", exception.ParamName);
        }

        [Fact]
        public async Task GetUploadSpeedAsync_ServerUrl_Null_ThrowsArgumentNullException()
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            var server = new Server { Url = null!, Sponsor = "Test", Location = "Test" };

            // When
            var exception = await Assert.ThrowsAsync<ArgumentNullException>(
                () => speedtest.GetUploadSpeedAsync(server, new NullProgress<SpeedTestProgress>(), TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("server.Url", exception.ParamName);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("\t")]
        public async Task GetUploadSpeedAsync_ServerUrl_EmptyOrWhitespace_ThrowsArgumentException(string url)
        {
            // Given
            var speedtest = new OoklaSpeedtest();
            var server = new Server { Url = url, Sponsor = "Test", Location = "Test" };

            // When
            var exception = await Assert.ThrowsAsync<ArgumentException>(
                () => speedtest.GetUploadSpeedAsync(server, new NullProgress<SpeedTestProgress>(), TestContext.Current.CancellationToken));

            // Then
            Assert.Contains("server.Url", exception.Message);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(-100)]
        public async Task GetDownloadSpeedAsync_DownloadSizeMb_ZeroOrNegative_ThrowsArgumentOutOfRangeException(int downloadSizeMb)
        {
            // Given
            var settings = new OoklaSpeedtestSettings { DownloadTest = new() { DownloadSizeMb = downloadSizeMb } };
            var speedtest = new OoklaSpeedtest(settings);
            var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

            // When
            var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => speedtest.GetDownloadSpeedAsync(server, TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("DownloadSizeMb", exception.ParamName);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(-100)]
        public async Task GetDownloadSpeedAsync_WithProgress_DownloadSizeMb_ZeroOrNegative_ThrowsArgumentOutOfRangeException(int downloadSizeMb)
        {
            // Given
            var settings = new OoklaSpeedtestSettings { DownloadTest = new() { DownloadSizeMb = downloadSizeMb } };
            var speedtest = new OoklaSpeedtest(settings);
            var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

            // When
            var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => speedtest.GetDownloadSpeedAsync(server, new NullProgress<SpeedTestProgress>(), TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("DownloadSizeMb", exception.ParamName);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(-100)]
        public async Task GetUploadSpeedAsync_UploadSizeMb_ZeroOrNegative_ThrowsArgumentOutOfRangeException(int uploadSizeMb)
        {
            // Given
            var settings = new OoklaSpeedtestSettings { UploadTest = new() { UploadSizeMb = uploadSizeMb } };
            var speedtest = new OoklaSpeedtest(settings);
            var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

            // When
            var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => speedtest.GetUploadSpeedAsync(server, TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("UploadSizeMb", exception.ParamName);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(-100)]
        public async Task GetUploadSpeedAsync_WithProgress_UploadSizeMb_ZeroOrNegative_ThrowsArgumentOutOfRangeException(int uploadSizeMb)
        {
            // Given
            var settings = new OoklaSpeedtestSettings { UploadTest = new() { UploadSizeMb = uploadSizeMb } };
            var speedtest = new OoklaSpeedtest(settings);
            var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

            // When
            var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => speedtest.GetUploadSpeedAsync(server, new NullProgress<SpeedTestProgress>(), TestContext.Current.CancellationToken));

            // Then
            Assert.Equal("UploadSizeMb", exception.ParamName);
        }

        // SCENARIO: Zero parallel tasks is refused
        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(-100)]
        public async Task GetDownloadSpeedAsync_DownloadParallelTasks_ZeroOrNegative_ThrowsArgumentOutOfRangeException(int parallelTasks)
        {
            // Given a provider configured with a download parallel task count that cannot run anything
            using var handler = new CountingHandler();
            using var httpClient = new HttpClient(handler, disposeHandler: false);
            var settings = new OoklaSpeedtestSettings { DownloadTest = new() { DownloadParallelTasks = parallelTasks } };
            var speedtest = new OoklaSpeedtest(settings, httpClient);
            var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

            // When a download is run, then it fails at once rather than hanging
            var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => speedtest.GetDownloadSpeedAsync(server, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));

            // Then it is rejected by name, and no request is sent.
            Assert.Equal(nameof(DownloadTestSettings.DownloadParallelTasks), exception.ParamName);
            Assert.Equal(0, handler.Requests);
        }

        // SCENARIO: Zero parallel tasks is refused
        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(-100)]
        public async Task GetUploadSpeedAsync_UploadParallelTasks_ZeroOrNegative_ThrowsArgumentOutOfRangeException(int parallelTasks)
        {
            // Given a provider configured with an upload parallel task count that cannot run anything
            using var handler = new CountingHandler();
            using var httpClient = new HttpClient(handler, disposeHandler: false);
            var settings = new OoklaSpeedtestSettings { UploadTest = new() { UploadParallelTasks = parallelTasks } };
            var speedtest = new OoklaSpeedtest(settings, httpClient);
            var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

            // When an upload is run, then it fails at once rather than hanging
            var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => speedtest.GetUploadSpeedAsync(server, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));

            // Then it is rejected by name, and no request is sent.
            Assert.Equal(nameof(UploadTestSettings.UploadParallelTasks), exception.ParamName);
            Assert.Equal(0, handler.Requests);
        }

        // SCENARIO: Zero parallel tasks is refused
        [Fact]
        public async Task GetDownloadSpeedAsync_UploadParallelTasksZero_StillRunsTheDownload()
        {
            // Given only the upload count is bad, so a bad upload count stops only uploads
            using var handler = new CountingHandler();
            using var httpClient = new HttpClient(handler, disposeHandler: false);
            var settings = new OoklaSpeedtestSettings
            {
                DownloadTest = new() { DownloadParallelTasks = 1, DownloadSizeMb = 1 },
                UploadTest = new() { UploadParallelTasks = 0 },
            };
            var speedtest = new OoklaSpeedtest(settings, httpClient);
            var server = new Server { Url = "http://example.com/", Sponsor = "Test", Location = "Test" };

            // When a download is run
            var result = await speedtest.GetDownloadSpeedAsync(server, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

            // Then it is not refused
            Assert.NotNull(result);
            Assert.True(handler.Requests > 0);
        }

        /// <summary>
        /// Counts the requests that reach it, so a guard can be shown to reject before any is sent.
        /// </summary>
        private sealed class CountingHandler : HttpMessageHandler
        {
            private int requests;

            public int Requests => Volatile.Read(ref requests);

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref requests);
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("test=test") });
            }
        }
    }
}
