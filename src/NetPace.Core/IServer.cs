namespace NetPace.Core;

/// <summary>
/// A server used for network speed testing.
/// </summary>
public interface IServer
{
    /// <summary>
    /// Gets or sets the number identifying the server, or <see langword="null"/> where it has none.
    /// A server discovered from Ookla's nearby list carries Ookla's ID for it, while a server named
    /// by URL has none. On a server you construct, the number is whatever you choose: it labels the
    /// server and is never used to reach it.
    /// </summary>
    int? Id { get; set; }

    /// <summary>
    /// Gets or sets the general location of the server, such as a city or region name.
    /// Useful for selecting a geographically relevant test server.
    /// </summary>
    string Location { get; set; }

    /// <summary>
    /// Gets or sets the name of the organization or entity sponsoring the server.
    /// This is often displayed to credit the infrastructure provider.
    /// </summary>
    string Sponsor { get; set; }

    /// <summary>
    /// Gets or sets the full URL of the server performing speed tests.
    /// This is typically an HTTP or HTTPS endpoint.
    /// </summary>
    string Url { get; set; }
}
