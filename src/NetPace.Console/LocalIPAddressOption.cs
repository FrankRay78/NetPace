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
    /// <param name="result">The argument result the parser is handed, holding the token typed.</param>
    /// <returns>The address given, or <see langword="null"/> where the value was refused.</returns>
    public static IPAddress? Parse(ArgumentResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        string value = result.Tokens.Count > 0 ? result.Tokens[0].Value : string.Empty;

        // TryParse alone also reads "5" or "192.168.1" as an IPv4 address nobody typed, and drops
        // the port from "[::1]:80".
        if (IPAddress.TryParse(value, out var address) &&
            (address.AddressFamily == AddressFamily.InterNetwork ? address.ToString() == value : !value.StartsWith('[')))
        {
            return address;
        }

        result.AddError($"{Name} must be an IP address, such as 192.168.1.20, but was '{value}'.");
        return null;
    }

    /// <summary>
    /// An error line that names the address the run was connecting from, so a failure caused by
    /// the choice of address can be told from one that is not.
    /// </summary>
    /// <param name="message">The error line the run would write.</param>
    /// <param name="localAddress">The address the run was given, if any.</param>
    public static string NameOnError(string message, IPAddress? localAddress) =>
        localAddress is null ? message : $"{message} (local address {localAddress})";
}
