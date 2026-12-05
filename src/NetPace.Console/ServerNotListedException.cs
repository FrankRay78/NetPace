namespace NetPace.Console;

/// <summary>
/// The nearby list was fetched and holds no server with the ID <c>--server-id</c> gave.
/// </summary>
/// <remarks>
/// A type of its own because it ends the whole run as an operational fault, where any other
/// failure to choose a server is a network outcome that a repeating run carries on past.
/// </remarks>
/// <param name="id">The ID the user gave.</param>
internal sealed class ServerNotListedException(int id)
    : Exception($"Server {id} is not among the nearby servers. Run 'netpace servers' to see the servers you can name by ID.");
