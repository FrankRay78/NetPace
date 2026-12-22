using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using NetPace.Core.Tests;

namespace NetPace.Console.Tests;

/// <summary>
/// <c>--local-ipaddress</c>: which of this machine's addresses a run's traffic leaves from, what is
/// refused before any test, and where the address is reported.
/// </summary>
public sealed partial class NetPaceConsoleTests
{
    public sealed class LocalIPAddress
    {
        /// <summary>An address reserved for documentation, which no interface carries.</summary>
        private const string NotOnThisMachine = "192.0.2.1";

        /// <summary>
        /// A host that builds the provider the shipped CLI would build, so the run goes over real
        /// sockets to whatever server the command line names.
        /// </summary>
        private static CommandLineTestHost RealProviderHost()
        {
            var services = new ServiceCollection();
            services.AddSingleton<ISpeedTestService>(provider =>
                Program.CreateSpeedTestService(provider.GetRequiredService<SpeedTestSettingsAccessor>().Settings));
            services.AddSingleton<IClock, ClockStub>();
            services.AddSingleton<IWaiter, NoDelayStub>();
            return new CommandLineTestHost(services);
        }

        private static CommandLineTestHost HostWith(ISpeedTestService speedTestService)
        {
            var services = StubServices();
            services.AddSingleton(speedTestService);
            return GetCommandLineTestHost(services);
        }

        [Theory]
        [InlineData("ookla")]
        [InlineData("librespeed")]
        public async Task EachLocalAddress_RunOnceEach_ConnectsFromThatAddressAndReportsIt(string provider)
        {
            // SCENARIO: Each uplink is tested separately

            // Given the two loopback addresses, standing for two uplinks.
            foreach (var address in new[] { IPAddress.Loopback, IPAddress.IPv6Loopback })
            {
                using var server = new LoopbackSpeedTestServer(address);
                var url = provider == "ookla" ? server.OoklaUrl : server.Url;

                // When
                var result = await RealProviderHost().RunAsync(["--provider", provider, "--server-url", url, "--profile", "tiny", "--json", "--local-ipaddress", address.ToString()], TestContext.Current.CancellationToken);

                // Then
                Assert.Equal(0, result.ExitCode);
                Assert.Empty(result.ErrorOutput);
                Assert.Contains(server.Requests, request => request.Method == "POST");
                Assert.All(server.Requests, request => Assert.Equal(address, request.ClientAddress));

                using var json = JsonDocument.Parse(result.Output);
                Assert.Equal(address.ToString(), json.RootElement.GetProperty("LocalIPAddress").GetString());
                Assert.Equal(0, json.RootElement.GetProperty("DownloadFailureCount").GetInt32());
                Assert.Equal(0, json.RootElement.GetProperty("UploadFailureCount").GetInt32());
            }
        }

        [Theory]
        [InlineData(NotOnThisMachine)]
        [InlineData("::1%nosuchinterface")]
        public async Task AnAddressNotOnThisMachine_IsRefusedBeforeAnyTestRuns(string value)
        {
            // SCENARIO: An address that is not on this machine is refused

            // Given
            using var server = new LoopbackSpeedTestServer(IPAddress.Loopback);

            // When
            var result = await RealProviderHost().RunAsync(["--server-url", server.OoklaUrl, "--local-ipaddress", value], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(1, result.ExitCode);
            Assert.Empty(result.Output);
            Assert.Empty(server.Requests);
            Assert.Contains(value, result.ErrorOutput);
        }

        [Theory]
        [InlineData("eth0")]
        [InlineData("")]
        [InlineData("192.168.1")]
        [InlineData("5")]
        [InlineData("[::1]:80")]
        public async Task AValueThatIsNotAnIPAddress_IsAUsageError(string value)
        {
            // Given
            using var server = new LoopbackSpeedTestServer(IPAddress.Loopback);

            // When
            var result = await RealProviderHost().RunAsync(["--server-url", server.OoklaUrl, "--local-ipaddress", value], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(2, result.ExitCode);
            Assert.Empty(result.Output);
            Assert.Empty(server.Requests);
            Assert.Contains("--local-ipaddress", result.ErrorOutput);
        }

        [Fact]
        public async Task AServerTheLocalAddressCannotReach_FailsWithAnErrorNamingTheAddress()
        {
            // Given an IPv6 source and a server that only has an IPv4 address.
            using var server = new LoopbackSpeedTestServer(IPAddress.Loopback);

            // When
            var result = await RealProviderHost().RunAsync(["--server-url", server.OoklaUrl, "--local-ipaddress", "::1"], TestContext.Current.CancellationToken);

            // Then the run fails as any unreachable server does: reported, and exit 0.
            Assert.Equal(0, result.ExitCode);
            Assert.Empty(server.Requests);
            Assert.Contains("::1", result.ErrorOutput);
        }

        [Fact]
        public async Task AProbeTimingOut_NamesTheLocalAddress()
        {
            // Given a server that never answers, as one behind the wrong uplink would not.
            var host = HostWith(new SpeedTestMock
            {
                GetServerLatencyByServerUrlAsyncFunc = (_, _, _) => throw new TaskCanceledException("timed out", new TimeoutException()),
            });

            // When
            var result = await host.RunAsync(["--server-url", "http://speedtest.example/", "--local-ipaddress", "10.9.8.7"], TestContext.Current.CancellationToken);

            // Then
            Assert.Contains("10.9.8.7", result.ErrorOutput);
        }

        [Theory]
        [InlineData("--csv")]
        [InlineData("--json")]
        public async Task MachineReadableOutput_ReportsTheGivenAddressAsTheLocalAddress(string format)
        {
            // Given a machine whose own first address is another one.
            var host = StubHost();

            // When
            var result = await host.RunAsync([format, "--local-ipaddress", "10.9.8.7"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("10.9.8.7", result.Output);
            Assert.DoesNotContain(new ClientInfoProviderStub().LocalIPAddress, result.Output);
        }

        [Fact]
        public async Task WithoutTheOption_NoLocalAddressIsSet()
        {
            // Given
            var (services, accessor) = BuildServicesWithSettingsAccessor();

            // When
            var result = await GetCommandLineTestHost(services).RunAsync([], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(0, result.ExitCode);
            Assert.Null(accessor.Settings.LocalIPAddress);
        }

        [Theory]
        [InlineData("servers", "--local-ipaddress", "10.9.8.7")]
        [InlineData("--local-ipaddress", "10.9.8.7", "servers")]
        public async Task Servers_TakesTheOptionOnEitherSideOfTheCommandName(string first, string second, string third)
        {
            // Given
            var (services, accessor) = BuildServicesWithSettingsAccessor();

            // When
            var result = await GetCommandLineTestHost(services).RunAsync([first, second, third], TestContext.Current.CancellationToken);

            // Then the provider's settings carry the address.
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(IPAddress.Parse("10.9.8.7"), accessor.Settings.LocalIPAddress);
        }

        [Theory]
        [InlineData(NotOnThisMachine, 1)]
        [InlineData("::1%nosuchinterface", 1)]
        [InlineData("eth0", 2)]
        public async Task Servers_RefusesAnUnusableAddressAsASpeedTestDoes(string value, int exitCode)
        {
            // When
            var result = await RealProviderHost().RunAsync(["servers", "--local-ipaddress", value], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(exitCode, result.ExitCode);
            Assert.Empty(result.Output);
            Assert.Contains(value, result.ErrorOutput);
        }

        [Fact]
        public async Task Servers_AFailedDiscovery_NamesTheLocalAddress()
        {
            // Given
            var host = HostWith(new SpeedTestMock
            {
                GetServersAsyncFunc = _ => throw new HttpRequestException("Network is unreachable"),
            });

            // When
            var result = await host.RunAsync(["servers", "--local-ipaddress", "10.9.8.7"], TestContext.Current.CancellationToken);

            // Then
            Assert.Contains("Network is unreachable", result.ErrorOutput);
            Assert.Contains("10.9.8.7", result.ErrorOutput);
        }
    }
}
