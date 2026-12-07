using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace NetPace.Console;

/// <summary>
/// Interface for retrieving local device identity information.
/// </summary>
public interface IClientInfoProvider
{
    /// <summary>
    /// Returns the device's local address. No public address is looked up.
    /// </summary>
    string GetLocalIPAddress();

    /// <summary>
    /// Returns the device hostname.
    /// </summary>
    string GetHostname();
}

/// <summary>
/// Production implementation of <see cref="IClientInfoProvider"/> using BCL networking APIs.
/// </summary>
/// <remarks>
/// Neither method ever throws — all exceptions are caught internally and a safe string value is returned.
/// </remarks>
public sealed class ClientInfoProvider : IClientInfoProvider
{
    private readonly Func<IEnumerable<IPAddress>> readAddresses;

    /// <summary>Creates a provider that reads this machine's network interfaces.</summary>
    public ClientInfoProvider()
        : this(ReadInterfaceAddresses)
    {
    }

    internal ClientInfoProvider(Func<IEnumerable<IPAddress>> readAddresses)
    {
        this.readAddresses = readAddresses;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Returns the first IPv4 address that is not loopback; falls back to the first such IPv6
    /// address; returns an empty string if there is neither; returns <c>"ERROR"</c>
    /// if an exception occurs during retrieval.
    /// </remarks>
    public string GetLocalIPAddress()
    {
        try
        {
            string? ipv6Address = null;

            foreach (var address in readAddresses())
            {
                if (IPAddress.IsLoopback(address))
                    continue;

                if (address.AddressFamily == AddressFamily.InterNetwork)
                    return address.ToString();

                if (ipv6Address is null && address.AddressFamily == AddressFamily.InterNetworkV6)
                    ipv6Address = address.ToString();
            }

            return ipv6Address ?? string.Empty;
        }
        catch (Exception)
        {
            return "ERROR";
        }
    }

    private static IEnumerable<IPAddress> ReadInterfaceAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .SelectMany(iface => iface.GetIPProperties().UnicastAddresses)
            .Select(unicast => unicast.Address);

    /// <inheritdoc />
    /// <remarks>
    /// Returns the hostname as reported by the OS; returns an empty string if the hostname
    /// resolves to empty; returns <c>"ERROR"</c> if an exception occurs during retrieval.
    /// </remarks>
    public string GetHostname()
    {
        try
        {
            var hostname = Dns.GetHostName();
            return string.IsNullOrEmpty(hostname) ? string.Empty : hostname;
        }
        catch (Exception)
        {
            return "ERROR";
        }
    }
}

/// <summary>
/// Test stub implementation of <see cref="IClientInfoProvider"/> that returns deterministic values.
/// </summary>
/// <remarks>
/// Configure <see cref="LocalIPAddress"/> and <see cref="Hostname"/> via <c>init</c> setters to simulate
/// different device identity scenarios in unit tests.
/// </remarks>
public sealed class ClientInfoProviderStub : IClientInfoProvider
{
    /// <summary>Gets or initialises the local address returned by <see cref="GetLocalIPAddress"/>.</summary>
    public string LocalIPAddress { get; init; } = "192.168.1.1";

    /// <summary>Gets or initialises the hostname returned by <see cref="GetHostname"/>.</summary>
    public string Hostname { get; init; } = "test-host";

    /// <inheritdoc />
    public string GetLocalIPAddress() => LocalIPAddress;

    /// <inheritdoc />
    public string GetHostname() => Hostname;
}

/// <summary>
/// Test stub that returns <c>"ERROR"</c> for both methods, simulating what
/// <see cref="ClientInfoProvider"/> returns when its internal exception handling fires.
/// </summary>
public sealed class ClientInfoProviderErrorStub : IClientInfoProvider
{
    /// <inheritdoc />
    public string GetLocalIPAddress() => "ERROR";

    /// <inheritdoc />
    public string GetHostname() => "ERROR";
}
