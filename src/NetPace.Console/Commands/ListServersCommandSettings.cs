using System.Net;

namespace NetPace.Console.Commands;

/// <summary>
/// Settings for the ListServersCommand.
/// </summary>
public sealed class ListServersCommandSettings
{
    /// <summary>
    /// Include server latency in the results.
    /// </summary>
    public bool ShowLatency { get; set; } = false;

    /// <summary>
    /// Show the fastest server details, selected by lowest latency.
    /// </summary>
    public bool Fastest { get; set; } = false;

    /// <summary>
    /// The address of this machine the listing connects from, or <see langword="null"/> when none
    /// was given.
    /// </summary>
    public IPAddress? LocalIPAddress { get; set; }
}
