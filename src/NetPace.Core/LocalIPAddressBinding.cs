using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace NetPace.Core;

/// <summary>
/// Making a provider's connections from one chosen address of this machine.
/// </summary>
/// <remarks>
/// <c>docs/change-intent-records/2026-12-05-a-run-connects-from-a-chosen-local-address.md</c>
/// </remarks>
internal static class LocalIPAddressBinding
{
    /// <summary>
    /// Refuses an address no network interface of this machine carries.
    /// </summary>
    /// <remarks>
    /// Asks the interfaces rather than trying to bind: some hosts let a socket bind to an address
    /// they do not carry, such as all of <c>127.0.0.0/8</c> or any address under Linux's
    /// <c>ip_nonlocal_bind</c>.
    /// </remarks>
    /// <exception cref="ArgumentException">No interface carries <paramref name="address"/>.</exception>
    public static void ThrowIfNotOnThisMachine(IPAddress address)
    {
        var carried = NetworkInterface.GetAllNetworkInterfaces()
            .SelectMany(networkInterface => networkInterface.GetIPProperties().UnicastAddresses)
            .Any(unicast => unicast.Address.Equals(address));

        if (!carried)
        {
            var remedy = address.IsIPv6LinkLocal && address.ScopeId == 0
                ? "A link-local address needs its zone, such as fe80::1%2."
                : "Give an address assigned to one of its network interfaces.";
            throw new ArgumentException($"{address} is not one of this machine's IP addresses. {remedy}");
        }
    }

    /// <summary>
    /// Opens a connection to <paramref name="destination"/> from <paramref name="localAddress"/>,
    /// trying each of the destination's addresses of that family in turn.
    /// </summary>
    public static async ValueTask<Stream> ConnectAsync(IPAddress localAddress, DnsEndPoint destination, CancellationToken cancellationToken)
    {
        var resolved = await Dns.GetHostAddressesAsync(destination.Host, cancellationToken).ConfigureAwait(false);
        return await ConnectAsync(localAddress, resolved, destination, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The same, with the destination's addresses already looked up, which lets a test supply them.
    /// </summary>
    internal static async ValueTask<Stream> ConnectAsync(IPAddress localAddress, IPAddress[] resolved, DnsEndPoint destination, CancellationToken cancellationToken)
    {
        // A socket bound to one family cannot connect to the other. Filtered after the lookup, which,
        // asked for one family, reports a name that only has the other as not found.
        var remoteAddresses = resolved.Where(address => address.AddressFamily == localAddress.AddressFamily);

        Exception failure = new HttpRequestException(
            $"{destination.Host} has no address that can be reached from {localAddress}, which is of the other IP version.");

        // A new socket for each attempt: outside Windows, one that failed to connect cannot be reused.
        foreach (var remoteAddress in remoteAddresses)
        {
            var socket = new Socket(localAddress.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                socket.Bind(new IPEndPoint(localAddress, 0));
                await socket.ConnectAsync(new IPEndPoint(remoteAddress, destination.Port), cancellationToken).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException e)
            {
                socket.Dispose();
                failure = e;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        throw failure;
    }
}
