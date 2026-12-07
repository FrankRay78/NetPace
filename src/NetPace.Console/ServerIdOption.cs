using System.CommandLine.Parsing;
using System.Globalization;

namespace NetPace.Console;

/// <summary>
/// Reading the value of <c>--server-id</c>: the number of a server in Ookla's nearby list.
/// </summary>
internal static class ServerIdOption
{
    /// <summary>
    /// Reads the ID given, reporting a value that is not a positive whole number against
    /// <paramref name="optionName"/>.
    /// </summary>
    /// <returns>The ID given, or <see langword="null"/> where the value was refused.</returns>
    public static int? Parse(ArgumentResult result, string optionName)
    {
        ArgumentNullException.ThrowIfNull(result);

        string value = result.Tokens.Count > 0 ? result.Tokens[0].Value : string.Empty;

        // NumberStyles.None is what refuses a sign and surrounding whitespace.
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id < 1)
        {
            result.AddError($"{optionName} must be a server ID, a whole number of 1 or more such as 1234, but was '{value}'. Run 'netpace servers' to see the IDs.");
            return null;
        }

        return id;
    }
}
