namespace NetPace.Console;

/// <summary>
/// The list <c>--server-id</c> was looked for in, the nearby list or a server file, holds no server
/// with that ID.
/// </summary>
/// <remarks>
/// A type of its own because it ends the whole run as an operational fault, where any other
/// failure to choose a server is a network outcome that a repeating run carries on past.
/// </remarks>
/// <param name="id">The ID the user gave.</param>
/// <param name="serverFile">The server file looked in, or <see langword="null"/> for the nearby list.</param>
internal sealed class ServerNotListedException(int id, string? serverFile = null)
    : Exception(serverFile is null
        ? $"Server {id} is not among the nearby servers. Run 'netpace servers' to see the servers you can name by ID."
        : $"Server {id} is not in the server file {serverFile}. Give --server-id an \"id\" that one of its entries carries, or add one to the entry you want.");
