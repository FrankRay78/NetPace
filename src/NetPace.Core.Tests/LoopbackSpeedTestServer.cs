using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace NetPace.Core.Tests;

/// <summary>
/// One request the loopback server received, and the address its connection arrived from.
/// </summary>
public sealed record ReceivedRequest(string Method, string Target, IPAddress ClientAddress);

/// <summary>
/// An in-process speed test server on a loopback address, answering both the Ookla and the
/// LibreSpeed endpoints and recording where each completed request came from. Real sockets, because
/// the address a connection leaves from is not something a mocked HTTP handler can see.
/// </summary>
/// <remarks>
/// Also linked into <c>NetPace.Console.Tests</c>. Each connection carries one request.
/// </remarks>
public sealed class LoopbackSpeedTestServer : IDisposable
{
    private readonly TcpListener listener;
    private readonly ConcurrentQueue<ReceivedRequest> requests = new();

    public LoopbackSpeedTestServer(IPAddress listenOn)
    {
        listener = new TcpListener(listenOn, 0);
        listener.Start();

        var endpoint = (IPEndPoint)listener.LocalEndpoint;
        var host = listenOn.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{listenOn}]" : listenOn.ToString();
        Port = endpoint.Port;
        Url = $"http://{host}:{Port.ToString(CultureInfo.InvariantCulture)}/";

        _ = AcceptAsync();
    }

    public int Port { get; }

    /// <summary>The root of the server, which is also its LibreSpeed install address.</summary>
    public string Url { get; }

    /// <summary>The address an Ookla run names the server by.</summary>
    public string OoklaUrl => Url + "speedtest/upload.php";

    /// <summary>Where the Ookla server list is served, naming this server alone.</summary>
    public string ServersUrl => Url + "servers.xml";

    public IReadOnlyList<ReceivedRequest> Requests => [.. requests];

    public void Dispose() => listener.Stop();

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                var client = await listener.AcceptTcpClientAsync();
                _ = ServeAsync(client);
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException)
        {
            // The listener was stopped: the test that owns it has finished.
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var clientAddress = ((IPEndPoint)client.Client.RemoteEndPoint!).Address;
                var stream = client.GetStream();

                var head = new StringBuilder();
                var single = new byte[1];
                while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
                {
                    if (await stream.ReadAsync(single) == 0)
                    {
                        return;
                    }

                    head.Append((char)single[0]);
                }

                var lines = head.ToString().Split("\r\n");
                var requestLine = lines[0].Split(' ');
                var contentLength = lines
                    .Where(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                    .Select(line => long.Parse(line["Content-Length:".Length..], CultureInfo.InvariantCulture))
                    .FirstOrDefault();

                var buffer = new byte[8192];
                while (contentLength > 0)
                {
                    var read = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, contentLength)));
                    if (read == 0)
                    {
                        return;
                    }

                    contentLength -= read;
                }

                requests.Enqueue(new ReceivedRequest(requestLine[0], requestLine[1], clientAddress));

                var body = Encoding.ASCII.GetBytes(BodyFor(requestLine[0], requestLine[1]));
                var responseHead = Encoding.ASCII.GetBytes(
                    $"HTTP/1.1 200 OK\r\nContent-Length: {body.Length.ToString(CultureInfo.InvariantCulture)}\r\nConnection: close\r\n\r\n");

                await stream.WriteAsync(responseHead);
                await stream.WriteAsync(body);
            }
            catch (Exception e) when (e is IOException or SocketException)
            {
                // The client abandons requests it no longer needs, such as those past the byte
                // budget, so a connection dropped part-way is an ordinary end to one.
            }
        }
    }

    private string BodyFor(string method, string target)
    {
        if (method == "POST")
        {
            return string.Empty;
        }

        if (target.Contains("latency.txt", StringComparison.Ordinal))
        {
            return "test=test\n";
        }

        if (target.Contains("empty.php", StringComparison.Ordinal))
        {
            return string.Empty;
        }

        if (target.Contains("servers.xml", StringComparison.Ordinal))
        {
            return $"""<settings><servers><server id="1" name="Here" sponsor="Loopback" url="{OoklaUrl}" lat="0" lon="0" /></servers></settings>""";
        }

        return new string('x', 4096);
    }
}
