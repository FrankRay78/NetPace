using System.CommandLine.Parsing;
using System.Globalization;
using System.Numerics;

namespace NetPace.Console;

/// <summary>
/// Reading the value of an option that takes a whole number of one or more: <c>--count</c>,
/// <c>--download-size</c> and <c>--upload-size</c>.
/// </summary>
internal static class WholeNumberOption
{
    /// <summary>
    /// The smallest value accepted: below it there is no test to run, or no transfer to measure.
    /// </summary>
    private const int Smallest = 1;

    /// <summary>
    /// The largest size <c>--download-size</c> and <c>--upload-size</c> accept, one below the
    /// <see cref="int.MaxValue"/> that <c>DownloadTestSettings</c> and <c>UploadTestSettings</c>
    /// read as "no cap": a run given that value outright would have its cap dropped in favour of
    /// the profile's own.
    /// </summary>
    public const int LargestTransferSize = int.MaxValue - 1;

    /// <summary>
    /// The values accepted, as the message refusing one names them.
    /// </summary>
    public static string Range => $"{Smallest} or more";

    /// <summary>
    /// Reads an option's value, reporting an unusable one against <paramref name="optionName"/>
    /// with the range that would have worked.
    /// </summary>
    /// <param name="result">The argument result the parser is handed, holding the token typed.</param>
    /// <param name="optionName">The option the value was given to, as the message names it.</param>
    /// <param name="largest">The largest value this option accepts.</param>
    /// <returns>The number given, or zero where the value was refused.</returns>
    /// <remarks>
    /// The value returned after an error is read by nobody: <c>Program.RunAsync</c> returns on a
    /// non-empty <c>ParseResult.Errors</c> before invoking the command.
    /// </remarks>
    public static int Parse(ArgumentResult result, string optionName, int largest)
    {
        ArgumentNullException.ThrowIfNull(result);

        // System.CommandLine's own arity check refuses a missing value before this parser runs, so
        // the token list is empty only for an option that sets ArgumentArity.ZeroOrOne; indexing it
        // unguarded would throw there instead of reporting the option.
        string value = result.Tokens.Count > 0 ? result.Tokens[0].Value : string.Empty;

        // Read as a BigInteger so that a number past the ceiling can be told what the ceiling is,
        // rather than reaching the message for values that are not numbers at all. NumberStyles.None
        // is what refuses a leading sign and surrounding whitespace, which the default styles accept.
        if (!BigInteger.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out BigInteger number) || number < Smallest)
        {
            result.AddError($"{optionName} must be a whole number of {Range}, but was '{value}'.");
            return 0;
        }

        if (number > largest)
        {
            result.AddError($"{optionName} must be {largest} or less, but was '{value}'.");
            return 0;
        }

        return (int)number;
    }
}
