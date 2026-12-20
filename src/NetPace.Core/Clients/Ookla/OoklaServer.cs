namespace NetPace.Core.Clients.Ookla;

/// <summary>
/// Represents an Ookla Speedtest server with geographical and network information.
/// </summary>
internal sealed class OoklaServer : IServer
{
    /// <summary>
    /// Gets or sets Ookla's unique identifier for this server. Every server read from Ookla's list
    /// has one; it is <see langword="null"/> only on an instance constructed without it.
    /// </summary>
    public int? Id { get; set; }

    /// <inheritdoc/>
    public string Location { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the country where the server is located.
    /// </summary>
    public string? Country { get; set; }

    /// <inheritdoc/>
    public string Sponsor { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the hostname of the server.
    /// </summary>
    public string? Host { get; set; }

    /// <inheritdoc/>
    public string Url { get; set; } = string.Empty;
}
