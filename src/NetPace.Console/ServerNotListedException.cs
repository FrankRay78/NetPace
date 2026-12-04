namespace NetPace.Console;

/// <summary>
/// The nearby list was fetched and holds no server with the ID <c>--server-id</c> gave.
/// </summary>
/// <remarks>
/// A type of its own because it ends the whole run as an operational fault, where any other
/// failure to choose a server is a network outcome that a repeating run carries on past.
/// </remarks>
public sealed class ServerNotListedException : Exception
{
    private const string Remedy = "Run 'netpace servers' to see the servers you can name by ID.";

    /// <summary>
    /// The message for a missing ID that is not itself known.
    /// </summary>
    public ServerNotListedException()
        : base($"No nearby server has that ID. {Remedy}")
    {
    }

    /// <summary>
    /// Reports the ID that is missing and how to see the ones that are there.
    /// </summary>
    /// <param name="id">The ID the user gave.</param>
    public ServerNotListedException(int id)
        : base($"Server {id} is not among the nearby servers. {Remedy}")
    {
    }

    /// <summary>
    /// Carries a message of the caller's own.
    /// </summary>
    /// <param name="message">What the user is told.</param>
    public ServerNotListedException(string message) : base(message)
    {
    }

    /// <summary>
    /// Carries a message of the caller's own and the failure behind it.
    /// </summary>
    /// <param name="message">What the user is told.</param>
    /// <param name="innerException">The failure this one was raised for.</param>
    public ServerNotListedException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
