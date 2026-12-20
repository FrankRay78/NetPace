using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace NetPace.Core.Clients.Ookla.Extensions;

internal static class XmlExtensions
{
    internal static OoklaServerList? DeserializeFromXml(this string data)
    {
        var doc = XDocument.Parse(data);
        var settings = doc.Element("settings")
            ?? throw new XmlException("Expected <settings> root element.");
        var serversElement = settings.Element("servers");

        var serverList = new OoklaServerList();

        if (serversElement is null)
        {
            return serverList;
        }

        var serverElements = serversElement.Elements("server").ToArray();
        if (serverElements.Length == 0)
        {
            serverList.Servers = Array.Empty<OoklaServer>();
            return serverList;
        }

        var servers = new OoklaServer[serverElements.Length];
        for (var i = 0; i < serverElements.Length; i++)
        {
            servers[i] = ParseServer(serverElements[i]);
        }

        serverList.Servers = servers;
        return serverList;
    }

    private static OoklaServer ParseServer(XElement element)
    {
        return new OoklaServer
        {
            Id = ParseRequiredInt(element, "id"),
            Location = ReadRequiredString(element, "name"),
            Country = element.Attribute("country")?.Value,
            Sponsor = ReadRequiredString(element, "sponsor"),
            Host = element.Attribute("host")?.Value,
            Url = ReadRequiredString(element, "url"),
            Latitude = ParseOptionalDouble(element, "lat"),
            Longitude = ParseOptionalDouble(element, "lon"),
        };
    }

    private static string ReadRequiredString(XElement element, string name)
    {
        var value = element.Attribute(name)?.Value
            ?? throw new XmlException($"Required attribute '{name}' missing on <{element.Name.LocalName}>.");
        return value;
    }

    private static int ParseRequiredInt(XElement element, string name)
    {
        var raw = ReadRequiredString(element, name);
        return int.Parse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture);
    }

    // Coordinates are optional because nothing in NetPace reads them: an entry without them is
    // still a server that can be tested, and losing the whole list to one would cost every user.
    private static double ParseOptionalDouble(XElement element, string name)
    {
        var raw = element.Attribute(name)?.Value;
        return raw is null ? 0 : double.Parse(raw, NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
