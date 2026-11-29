using System.CommandLine.Parsing;
using System.Globalization;

namespace NetPace.Console;

/// <summary>
/// Reading the value of a transfer-size option: <c>--downloadsize</c> and <c>--uploadsize</c>,
/// which each take a whole number of mebibytes to stop that test after.
/// </summary>
internal static class TransferSizeOption
{
    /// <summary>
    /// The smallest size either option accepts. Below it there is no transfer to measure.
    /// </summary>
    private const int Smallest = 1;

    /// <summary>
    /// The largest size either option accepts, one below the <see cref="int.MaxValue"/> that
    /// <c>DownloadTestSettings</c> and <c>UploadTestSettings</c> read as "no cap": a run given that
    /// value outright would have its cap dropped in favour of the profile's own.
    /// </summary>
    private const int Largest = int.MaxValue - 1;

    /// <summary>
    /// The sizes either option accepts, as the message refusing a value names them.
    /// </summary>
    public static string Sizes => $"{Smallest} or more";

    /// <summary>
    /// Reads a transfer-size option's value, reporting an unusable one against
    /// <paramref name="optionName"/> with the range that would have worked.
    /// </summary>
    /// <param name="result">The argument result the parser is handed, holding the token typed.</param>
    /// <param name="optionName">The option the value was given to, as the message names it.</param>
    /// <returns>The size given, or the no-cap default where the value was refused.</returns>
    /// <remarks>
    /// The value returned after an error is read by nobody: <c>Program.RunAsync</c> returns on a
    /// non-empty <c>ParseResult.Errors</c> before invoking the command.
    /// </remarks>
    public static int Parse(ArgumentResult result, string optionName)
    {
        ArgumentNullException.ThrowIfNull(result);

        // System.CommandLine's own arity check refuses a missing value before this parser runs, so
        // the token list is empty only for an option that sets ArgumentArity.ZeroOrOne; indexing it
        // unguarded would throw there instead of reporting the option.
        string value = result.Tokens.Count > 0 ? result.Tokens[0].Value : string.Empty;

        // Read as a long so that a size past the ceiling can be told what the ceiling is, rather
        // than reaching the message for values that are not numbers at all. NumberStyles.None is
        // what refuses a leading sign and surrounding whitespace, which the default styles accept.
        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long size) || size < Smallest)
        {
            result.AddError($"{optionName} must be a whole number of {Sizes}, but was '{value}'.");
            return int.MaxValue;
        }

        if (size > Largest)
        {
            result.AddError($"{optionName} must be {Largest} or less, but was '{value}'.");
            return int.MaxValue;
        }

        return (int)size;
    }
}
