using NetPace.Core;

namespace NetPace.Console;

/// <summary>
/// The server <c>--server-id</c> names, found in the nearby list the first time it is asked for.
/// </summary>
/// <remarks>
/// One instance serves a whole invocation, so every later test of <c>--count</c> or <c>--loop</c>
/// reuses the server found. A failed fetch or an empty list is not remembered, so the next test tries again.
/// </remarks>
/// <param name="id">The ID the user gave.</param>
public sealed class ServerById(int id)
{
    private IServer? found;

    /// <summary>
    /// Returns the server with the ID given, asking for the nearby list only until it is found.
    /// </summary>
    /// <exception cref="NoServersAvailableException">The nearby list holds no servers at all.</exception>
    /// <exception cref="ServerNotListedException">The nearby list holds no server with that ID.</exception>
    public async Task<IServer> FindAsync(ISpeedTestService speedTestClient, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(speedTestClient);

        if (found is not null)
        {
            return found;
        }

        var servers = await speedTestClient.GetServersAsync(cancellationToken);

        // An empty list says nothing about the ID, so it is not reported as a missing one.
        if (servers.Length == 0)
        {
            throw new NoServersAvailableException();
        }

        found = servers.FirstOrDefault(server => server.Id == id) ?? throw new ServerNotListedException(id);

        return found;
    }
}
