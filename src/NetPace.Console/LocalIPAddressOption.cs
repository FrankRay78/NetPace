using System.CommandLine.Parsing;
using System.Net;
using System.Net.Sockets;

namespace NetPace.Console;

/// <summary>
/// The <c>--local-ipaddress</c> option, shared by the speed test and <c>netpace servers</c>.
/// </summary>
internal static class LocalIPAddressOption
{
    /// <summary>The option's name.</summary>
    public const string Name = "--local-ipaddress";

    /// <summary>
    /// Reads the option's value, reporting one that is not an IP address. Whether this machine
    /// carries the address is the provider's check, made as it is built.
    /// </summary>
    public static IPAddress? Parse(ArgumentResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        string value = result.Tokens.Count > 0 ? result.Tokens[0].Value : string.Empty;

        if (IPAddress.TryParse(value, out var address) && IsAddressAsTyped(address, value))
        {
            return address;
        }

        result.AddError($"{Name} must be an IP address, such as 192.168.1.20, but was '{value}'.");
        return null;
    }

    // TryParse alone also reads "5" or "192.168.1" as an IPv4 address nobody typed, drops the
    // port from "[::1]:80", and drops a zone that names no interface.
    private static bool IsAddressAsTyped(IPAddress address, string value)
    {
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return address.ToString() == value;
        }

        return !value.StartsWith('[') && (address.ScopeId != 0 || !value.Contains('%'));
    }

    /// <summary>
    /// An error line that names the address the run was connecting from, where one was given.
    /// </summary>
    public static string NameOnError(string message, IPAddress? localAddress) =>
        localAddress is null ? message : $"{message} (local address {localAddress})";
}
