using System.Net;

namespace NetPace.Console.Tests;

public sealed class ClientInfoProviderTests
{
    [Fact]
    public void GetLocalIPAddress_ReturnsNonNullNonErrorString()
    {
        // SCENARIO: First non-loopback IPv4 address is returned when device has IPv4 interfaces

        // Given
        var provider = new ClientInfoProvider();

        // When
        var result = provider.GetLocalIPAddress();

        // Then
        Assert.NotNull(result);
        Assert.NotEqual("ERROR", result);
    }

    [Theory]
    [InlineData("192.168.1.20", "127.0.0.1", "192.168.1.20")]
    [InlineData("192.168.1.20", "127.0.1.1", "::1", "192.168.1.20")]
    [InlineData("192.168.1.20", "2001:db8::1", "192.168.1.20")]
    [InlineData("192.168.1.20", "192.168.1.20", "10.0.0.5")]
    [InlineData("2001:db8::1", "127.0.0.1", "::1", "2001:db8::1")]
    [InlineData("2001:db8::1", "::1", "2001:db8::1", "fe80::1")]
    [InlineData("", "127.0.0.1", "::1")]
    [InlineData("", "::ffff:127.0.0.1")]
    [InlineData("")]
    public void GetLocalIPAddress_PrefersIPv4AndNeverReturnsLoopback(string expected, params string[] addresses)
    {
        // Given
        var provider = new ClientInfoProvider(() => addresses.Select(IPAddress.Parse));

        // When
        var result = provider.GetLocalIPAddress();

        // Then
        Assert.Equal(expected, result);
    }

    [Fact]
    public void GetLocalIPAddress_ReturnsError_WhenAddressesCannotBeRead()
    {
        // Given an enumeration that fails part way, as reading an interface's properties can.
        static IEnumerable<IPAddress> FailingAddresses()
        {
            yield return IPAddress.Loopback;
            throw new InvalidOperationException("No interfaces");
        }

        var provider = new ClientInfoProvider(FailingAddresses);

        // When
        var result = provider.GetLocalIPAddress();

        // Then
        Assert.Equal("ERROR", result);
    }

    [Fact]
    public void GetHostname_ReturnsNonNullNonErrorString()
    {
        // SCENARIO: Device hostname is returned when the OS provides one

        // Given
        var provider = new ClientInfoProvider();

        // When
        var result = provider.GetHostname();

        // Then
        Assert.NotNull(result);
        Assert.NotEqual("ERROR", result);
    }
}
