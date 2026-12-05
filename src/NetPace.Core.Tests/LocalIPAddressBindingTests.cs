using System.Net;
using NetPace.Core.Clients.LibreSpeed;
using NetPace.Core.Clients.Ookla;
using NetPace.Core.Settings;
using Shouldly;

namespace NetPace.Core.Tests;

/// <summary>
/// <see cref="SpeedTestSettings.LocalIPAddress"/>: a provider given one sends its traffic from it,
/// and one it cannot send from is refused as the provider is built.
/// </summary>
public sealed class LocalIPAddressBindingTests
{
    private static OoklaSpeedtestSettings Ookla(IPAddress? localAddress) =>
        new OoklaSpeedtestSettings(Profile.Tiny)
        {
            LocalIPAddress = localAddress,
            LatencyTest = new() { LatencyTestIterations = 2, LatencyTestIntervalMilliseconds = 0 },
        };

    private static LibreSpeedtestSettings LibreSpeed(IPAddress? localAddress) =>
        new LibreSpeedtestSettings(Profile.Tiny)
        {
            LocalIPAddress = localAddress,
            LatencyTest = new() { LatencyTestIterations = 2, LatencyTestIntervalMilliseconds = 0 },
        };

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public async Task OoklaSpeedtest_WithALocalAddress_SendsEveryPhaseFromIt(string address)
    {
        // Given
        var localAddress = IPAddress.Parse(address);
        using var server = new LoopbackSpeedTestServer(localAddress);
        var speedtest = new OoklaSpeedtest(Ookla(localAddress) with { ServersUrl = server.ServersUrl });

        // When
        var servers = await speedtest.GetServersAsync();
        var fastest = await speedtest.GetFastestServerByLatencyAsync(servers);
        await speedtest.GetServerLatencyAsync(fastest.Server);
        var download = await speedtest.GetDownloadSpeedAsync(fastest.Server);
        var upload = await speedtest.GetUploadSpeedAsync(fastest.Server);

        // Then
        download.RequestsFailed.ShouldBe(0);
        upload.RequestsFailed.ShouldBe(0);
        var requests = server.Requests;
        requests.ShouldContain(request => request.Target.Contains("servers.xml"));
        requests.ShouldContain(request => request.Target.Contains("latency.txt"));
        requests.ShouldContain(request => request.Target.Contains("random"));
        requests.ShouldContain(request => request.Method == "POST");
        requests.ShouldAllBe(request => request.ClientAddress.Equals(localAddress));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public async Task LibreSpeedtest_WithALocalAddress_SendsEveryPhaseFromIt(string address)
    {
        // Given
        var localAddress = IPAddress.Parse(address);
        using var server = new LoopbackSpeedTestServer(localAddress);
        var speedtest = new LibreSpeedtest(LibreSpeed(localAddress));
        var target = new Server { Url = server.Url, Sponsor = Server.UnknownSponsor };

        // When
        await speedtest.GetFastestServerByLatencyAsync([target]);
        await speedtest.GetServerLatencyAsync(target);
        var download = await speedtest.GetDownloadSpeedAsync(target);
        var upload = await speedtest.GetUploadSpeedAsync(target);

        // Then
        download.RequestsFailed.ShouldBe(0);
        upload.RequestsFailed.ShouldBe(0);
        var requests = server.Requests;
        requests.ShouldContain(request => request.Target.Contains("empty.php"));
        requests.ShouldContain(request => request.Target.Contains("garbage.php"));
        requests.ShouldContain(request => request.Method == "POST");
        requests.ShouldAllBe(request => request.ClientAddress.Equals(localAddress));
    }

    [Fact]
    public async Task GetServerLatencyAsync_ServerNamedByHostName_ConnectsFromTheLocalAddress()
    {
        // Given a name rather than an address, which has to be resolved before it can be reached.
        using var server = new LoopbackSpeedTestServer(IPAddress.Loopback);
        var speedtest = new OoklaSpeedtest(Ookla(IPAddress.Loopback));

        // When
        await speedtest.GetServerLatencyAsync($"http://localhost:{server.Port}/speedtest/upload.php");

        // Then
        server.Requests.ShouldNotBeEmpty();
        server.Requests.ShouldAllBe(request => request.ClientAddress.Equals(IPAddress.Loopback));
    }

    [Fact]
    public async Task GetServerLatencyAsync_ServerTheLocalAddressCannotReach_FailsWithoutAnotherAddressBeingUsed()
    {
        // Given an IPv6 source and a server that only has an IPv4 address.
        using var server = new LoopbackSpeedTestServer(IPAddress.Loopback);
        var speedtest = new OoklaSpeedtest(Ookla(IPAddress.IPv6Loopback));

        // When / Then
        await Should.ThrowAsync<HttpRequestException>(() => speedtest.GetServerLatencyAsync(server.OoklaUrl));
        server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetServerLatencyAsync_ThroughAProxy_ConnectsToTheProxyFromTheLocalAddress()
    {
        // Given the loopback server standing in for a proxy in front of a host that does not exist.
        using var proxy = new LoopbackSpeedTestServer(IPAddress.Loopback);
        var speedtest = new OoklaSpeedtest(Ookla(IPAddress.Loopback) with { UseProxy = true, ProxyAddress = new Uri(proxy.Url) });

        // When
        await speedtest.GetServerLatencyAsync("http://speedtest.invalid/speedtest/upload.php");

        // Then
        proxy.Requests.ShouldNotBeEmpty();
        proxy.Requests.ShouldAllBe(request => request.ClientAddress.Equals(IPAddress.Loopback));
    }

    // Documentation-only and unspecified addresses, which no interface carries.
    [Theory]
    [InlineData("192.0.2.1")]
    [InlineData("2001:db8::1")]
    [InlineData("0.0.0.0")]
    public void Constructor_LocalAddressNotOnThisMachine_ThrowsArgumentExceptionNamingIt(string address)
    {
        // Given
        var localAddress = IPAddress.Parse(address);

        // When / Then
        Should.Throw<ArgumentException>(() => new OoklaSpeedtest(Ookla(localAddress))).Message.ShouldContain(address);
        Should.Throw<ArgumentException>(() => new LibreSpeedtest(LibreSpeed(localAddress))).Message.ShouldContain(address);
    }

    [Fact]
    public void Constructor_LocalAddressAlongsideASuppliedClient_ThrowsArgumentException()
    {
        // Given
        using var client = new HttpClient();

        // When / Then
        Should.Throw<ArgumentException>(() => new OoklaSpeedtest(Ookla(IPAddress.Loopback), client));
        Should.Throw<ArgumentException>(() => new LibreSpeedtest(LibreSpeed(IPAddress.Loopback), client));
    }
}
