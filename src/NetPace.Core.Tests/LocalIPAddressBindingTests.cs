using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using NetPace.Core.Clients.LibreSpeed;
using NetPace.Core.Clients.Ookla;
using NetPace.Core.Settings;
using Shouldly;

namespace NetPace.Core.Tests;

/// <summary>
/// <see cref="SpeedTestSettings.LocalIPAddress"/>: a provider given one sends its traffic from it,
/// and one not on this machine is refused as the provider is built.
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
        var servers = await speedtest.GetServersAsync(TestContext.Current.CancellationToken);
        var fastest = await speedtest.GetFastestServerByLatencyAsync(servers, TestContext.Current.CancellationToken);
        await speedtest.GetServerLatencyAsync(fastest.Server, TestContext.Current.CancellationToken);
        var download = await speedtest.GetDownloadSpeedAsync(fastest.Server, TestContext.Current.CancellationToken);
        var upload = await speedtest.GetUploadSpeedAsync(fastest.Server, TestContext.Current.CancellationToken);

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
        await speedtest.GetFastestServerByLatencyAsync([target], TestContext.Current.CancellationToken);
        await speedtest.GetServerLatencyAsync(target, TestContext.Current.CancellationToken);
        var download = await speedtest.GetDownloadSpeedAsync(target, TestContext.Current.CancellationToken);
        var upload = await speedtest.GetUploadSpeedAsync(target, TestContext.Current.CancellationToken);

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
    public async Task GetServerLatencyAsync_SourceTheHostWouldNotPick_ConnectsFromIt()
    {
        // SCENARIO: Each uplink is tested separately

        // Given a source other than the one the host picks unasked for a loopback server, without
        // which an unbound connection would pass too.
        // This is the one test that reads the host's real interfaces, and it cannot be mocked
        // (CONVENTIONS.md, Testing): LocalIPAddressBinding refuses an address no interface carries,
        // so a substitute address would never reach the connection under test.
        var localAddress = NetworkInterface.GetAllNetworkInterfaces()
            .Where(networkInterface => networkInterface.OperationalStatus == OperationalStatus.Up && networkInterface.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(networkInterface => networkInterface.GetIPProperties().UnicastAddresses)
            .Select(unicast => unicast.Address)
            .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork);
        localAddress.ShouldNotBeNull("This test needs a network interface that is up and carries a non-loopback IPv4 address, and this host has none.");
        using var server = new LoopbackSpeedTestServer(IPAddress.Loopback);
        var speedtest = new OoklaSpeedtest(Ookla(localAddress));

        // When
        var failure = await Record.ExceptionAsync(() => speedtest.GetServerLatencyAsync(server.OoklaUrl, TestContext.Current.CancellationToken));

        // Then nothing arrives from any other address. A host may also refuse to route this source
        // to a loopback server, as Windows is expected to; Linux does not.
        server.Requests.ShouldAllBe(request => request.ClientAddress.Equals(localAddress));
        if (OperatingSystem.IsLinux())
        {
            failure.ShouldBeNull();
            server.Requests.ShouldNotBeEmpty();
        }
        else if (failure is not null)
        {
            failure.ShouldBeOfType<HttpRequestException>();
        }
    }

    // An IPv6 source cannot reach an IPv4 server, so any request that arrives left unbound. Each
    // phase is called on its own, so that one failing does not keep the next from being tried.
    [Fact]
    public async Task OoklaSpeedtest_ServerTheLocalAddressCannotReach_SendsNoPhaseFromAnotherAddress()
    {
        // Given
        using var server = new LoopbackSpeedTestServer(IPAddress.Loopback);
        var speedtest = new OoklaSpeedtest(Ookla(IPAddress.IPv6Loopback) with { ServersUrl = server.ServersUrl });
        var target = new Server { Url = server.OoklaUrl, Sponsor = Server.UnknownSponsor };

        // When
        await Record.ExceptionAsync(() => speedtest.GetServersAsync(TestContext.Current.CancellationToken));
        await Record.ExceptionAsync(() => speedtest.GetFastestServerByLatencyAsync([target], TestContext.Current.CancellationToken));
        await Record.ExceptionAsync(() => speedtest.GetServerLatencyAsync(target, TestContext.Current.CancellationToken));
        await Record.ExceptionAsync(() => speedtest.GetDownloadSpeedAsync(target, TestContext.Current.CancellationToken));
        await Record.ExceptionAsync(() => speedtest.GetUploadSpeedAsync(target, TestContext.Current.CancellationToken));

        // Then
        server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task LibreSpeedtest_ServerTheLocalAddressCannotReach_SendsNoPhaseFromAnotherAddress()
    {
        // Given
        using var server = new LoopbackSpeedTestServer(IPAddress.Loopback);
        var speedtest = new LibreSpeedtest(LibreSpeed(IPAddress.IPv6Loopback));
        var target = new Server { Url = server.Url, Sponsor = Server.UnknownSponsor };

        // When
        await Record.ExceptionAsync(() => speedtest.GetFastestServerByLatencyAsync([target], TestContext.Current.CancellationToken));
        await Record.ExceptionAsync(() => speedtest.GetServerLatencyAsync(target, TestContext.Current.CancellationToken));
        await Record.ExceptionAsync(() => speedtest.GetDownloadSpeedAsync(target, TestContext.Current.CancellationToken));
        await Record.ExceptionAsync(() => speedtest.GetUploadSpeedAsync(target, TestContext.Current.CancellationToken));

        // Then
        server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task ConnectAsync_FirstAddressCannotBeReached_ConnectsToTheNext()
    {
        // Given a name with two addresses, the first being one no TCP connection can be made to.
        using var server = new LoopbackSpeedTestServer(IPAddress.Loopback);
        IPAddress[] resolved = [IPAddress.Broadcast, IPAddress.Loopback];

        // When
        await using var stream = await LocalIPAddressBinding.ConnectAsync(
            IPAddress.Loopback, resolved, new DnsEndPoint("two.invalid", server.Port), CancellationToken.None);

        // Then
        stream.ShouldBeOfType<NetworkStream>().Socket.RemoteEndPoint.ShouldBe(new IPEndPoint(IPAddress.Loopback, server.Port));
    }

    [Fact]
    public async Task GetServerLatencyAsync_ConnectionRefused_FailsWithTheSocketError()
    {
        // Given a port nothing is listening on.
        var server = new LoopbackSpeedTestServer(IPAddress.Loopback);
        server.Dispose();
        var speedtest = new OoklaSpeedtest(Ookla(IPAddress.Loopback));

        // When
        var failure = await Should.ThrowAsync<HttpRequestException>(() => speedtest.GetServerLatencyAsync(server.OoklaUrl));

        // Then
        failure.GetBaseException().ShouldBeOfType<SocketException>();
    }

    [Fact]
    public async Task GetServerLatencyAsync_ServerNamedByHostName_ConnectsFromTheLocalAddress()
    {
        // Given a name rather than an address, which has to be resolved before it can be reached.
        using var server = new LoopbackSpeedTestServer(IPAddress.Loopback);
        var speedtest = new OoklaSpeedtest(Ookla(IPAddress.Loopback));

        // When
        await speedtest.GetServerLatencyAsync($"http://localhost:{server.Port}/speedtest/upload.php", TestContext.Current.CancellationToken);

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
    public void Constructor_LinkLocalAddressWithoutItsZone_SaysAZoneIsNeeded()
    {
        // When / Then
        Should.Throw<ArgumentException>(() => new OoklaSpeedtest(Ookla(IPAddress.Parse("fe80::1")))).Message.ShouldContain("zone");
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
