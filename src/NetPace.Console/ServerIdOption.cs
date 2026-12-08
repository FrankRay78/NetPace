using System.CommandLine;
using System.CommandLine.Parsing;
using System.Globalization;

namespace NetPace.Console;

/// <summary>
/// Reading the value of <c>--server-id</c>: the number of a server in a server file or in Ookla's
/// nearby list.
/// </summary>
internal static class ServerIdOption
{
    /// <summary>
    /// Reads the ID given, reporting a value that is not a positive whole number against
    /// <paramref name="optionName"/>. The refusal says where to find the IDs, which depends on
    /// whether <paramref name="serverFileOption"/> was given.
    /// </summary>
    /// <returns>The ID given, or <see langword="null"/> where the value was refused.</returns>
    public static int? Parse(ArgumentResult result, string optionName, Option<string> serverFileOption)
    {
        ArgumentNullException.ThrowIfNull(result);

        string value = result.Tokens.Count > 0 ? result.Tokens[0].Value : string.Empty;

        // NumberStyles.None is what refuses a sign and surrounding whitespace.
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id < 1)
        {
            // Read from the tokens, which do not depend on the other option having been parsed yet.
            string? serverFile = result.GetResult(serverFileOption)?.Tokens.FirstOrDefault()?.Value;
            string whereTheIdsAre = string.IsNullOrWhiteSpace(serverFile)
                ? "Run 'netpace servers' to see the IDs."
                : $"The IDs are in the \"id\" fields of the server file {serverFile}.";

            result.AddError($"{optionName} must be a server ID, a whole number of 1 or more such as 1234, but was '{value}'. {whereTheIdsAre}");
            return null;
        }

        return id;
    }
}
