using System.Globalization;
using System.Text.Json;
using NetPace.Core;

namespace NetPace.Console;

/// <summary>
/// Reading the server list file <c>--server-file</c> names: a JSON array of entries, each giving a
/// <c>url</c> and an optional <c>name</c>, and for an Ookla run an optional numeric <c>id</c>.
/// </summary>
/// <remarks>
/// Why the format is this and why only its structure is checked:
/// <c>docs/change-intent-records/2026-11-24-a-server-file-lists-the-candidates.md</c>.
/// Why an entry may carry an <c>id</c>:
/// <c>docs/change-intent-records/2026-12-04-a-server-is-named-by-id.md</c>.
/// </remarks>
internal static class ServerFileReader
{
    /// <summary>
    /// The field naming the server, the one field an entry must carry.
    /// </summary>
    private const string UrlField = "url";

    /// <summary>
    /// The field naming the server the way the user wants it shown.
    /// </summary>
    private const string NameField = "name";

    /// <summary>
    /// The field numbering an Ookla server. The number is the user's own and is only recorded.
    /// </summary>
    private const string IdField = "id";

    private const string Example = """[{"url": "https://speedtest.example.com/"}]""";

    private const string IdExample = """{"url": "https://speedtest.example.com/", "id": 1234}""";

    /// <summary>
    /// Reads the servers listed in <paramref name="path"/>, or none where it is empty: no file was named.
    /// </summary>
    /// <returns>
    /// The servers listed, each carrying its entry's name as its sponsor and
    /// <see cref="Server.UnknownSponsor"/> where the entry gave none, and its entry's ID where it
    /// gave one. Empty where no file was named.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// The file is missing, unreadable, malformed or empty, or one of its entries is not a server.
    /// </exception>
    public static IReadOnlyList<IServer> Read(string path, Provider provider)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return [];
        }

        var json = ReadText(path);

        if (string.IsNullOrWhiteSpace(json))
        {
            throw new ArgumentException($"The server file {path} is empty. List at least one server, as {Example}.");
        }

        using var document = Parse(path, json);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Array)
        {
            throw new ArgumentException($"The server file {path} must hold a JSON array of servers, as {Example}.");
        }

        if (root.GetArrayLength() == 0)
        {
            throw new ArgumentException($"The server file {path} lists no servers. List at least one, as {Example}.");
        }

        var servers = new List<IServer>();
        var entry = 0;

        foreach (JsonElement element in root.EnumerateArray())
        {
            entry++;
            servers.Add(ReadEntry(path, entry, element, takesId: provider == Provider.Ookla));
        }

        return servers;
    }

    private static string ReadText(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Wrapped rather than reported raw: the framework's message says what went wrong but
            // not that it was the server file, and a run may name more than one file.
            throw new ArgumentException($"The server file {path} could not be read: {e.Message} Name a file you can read.", e);
        }
    }

    private static JsonDocument Parse(string path, string json)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException e)
        {
            // System.Text.Json advises changing the reader options, which is advice for a caller of
            // the API rather than for whoever wrote the file.
            var cause = e.Message.Replace(" Change the reader options.", string.Empty, StringComparison.Ordinal);

            throw new ArgumentException($"The server file {path} is not valid JSON: {cause} A server file holds an array of entries, as {Example}.", e);
        }
    }

    private static IServer ReadEntry(string path, int entry, JsonElement element, bool takesId)
    {
        var fields = takesId
            ? $"a \"{UrlField}\", with an optional \"{NameField}\" and \"{IdField}\""
            : $"a \"{UrlField}\" and an optional \"{NameField}\"";

        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException($"Entry {entry} of the server file {path} is not a server. Every entry is an object with {fields}, as {Example}.");
        }

        string? url = null;
        string? name = null;
        int? id = null;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case UrlField when url is null:
                    url = StringValue(path, entry, property);
                    break;

                case NameField when name is null:
                    name = StringValue(path, entry, property);
                    break;

                case IdField when takesId && id is null:
                    id = WholeNumberValue(path, entry, property);
                    break;

                case UrlField or NameField:
                case IdField when takesId:
                    throw new ArgumentException($"Entry {entry} of the server file {path} carries the field \"{property.Name}\" more than once. An entry gives each field once.");

                default:
                    throw new ArgumentException($"Entry {entry} of the server file {path} carries the field \"{property.Name}\". An entry takes {fields}, and nothing else.");
            }
        }

        if (url is null)
        {
            throw new ArgumentException($"Entry {entry} of the server file {path} has no \"{UrlField}\" field. Every entry names its server by URL, as {Example}.");
        }

        return new Server
        {
            Id = id,
            Url = url,
            Sponsor = name ?? Server.UnknownSponsor
        };
    }

    private static int WholeNumberValue(string path, int entry, JsonProperty property)
    {
        // The kind is checked first because TryGetInt32 throws on anything but a number.
        if (property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetInt32(out var value))
        {
            throw new ArgumentException($"Entry {entry} of the server file {path} gives \"{property.Name}\" as something other than a whole number from {int.MinValue.ToString(CultureInfo.InvariantCulture)} to {int.MaxValue.ToString(CultureInfo.InvariantCulture)}. Write it without quotes, as {IdExample}.");
        }

        return value;
    }

    private static string StringValue(string path, int entry, JsonProperty property)
    {
        // What the value says is the run's business, not this reader's, but it has to be text at
        // all: a number or an object there is a file written wrong, not a server to go and try.
        if (property.Value.ValueKind != JsonValueKind.String)
        {
            throw new ArgumentException($"Entry {entry} of the server file {path} gives \"{property.Name}\" as something other than text. Quote the value, as {Example}.");
        }

        return property.Value.GetString() ?? string.Empty;
    }
}
