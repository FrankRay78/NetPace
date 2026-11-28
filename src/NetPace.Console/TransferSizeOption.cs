using System.CommandLine.Parsing;
using System.Globalization;

namespace NetPace.Console;

/// <summary>
/// Reading the value of a transfer-size option: <c>--downloadsize</c> and <c>--uploadsize</c>,
/// which each take a whole number of mebibytes to stop that test after.
/// </summary>
/// <remarks>
/// Both options read their value through here, so neither can quietly accept a size the other
/// refuses. The value is read rather than left to <see cref="int"/>'s own conversion so that every
/// unusable value lands on one message naming the option and the smallest size that works: the
/// built-in conversion answers <c>2.5</c> with a type-name failure that mentions neither, and
/// accepts <c>0</c> and <c>-1</c> outright, which <c>NetPace.Core</c> then refuses only once the
/// test has started.
/// </remarks>
internal static class TransferSizeOption
{
    /// <summary>
    /// The smallest size either option accepts. Below it there is no transfer to measure, and
    /// <c>NetPace.Core</c> refuses the setting outright.
    /// </summary>
    internal const int Smallest = 1;

    /// <summary>
    /// The sizes either option accepts, as the help text of both names them, so neither can
    /// describe a set this parser does not read.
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
    /// non-empty <c>ParseResult.Errors</c> before invoking the command. It is the no-cap default
    /// rather than <see cref="Smallest"/> so that a caller which ignored the reported error gets
    /// the run it would have had without the option, not one cut to a single mebibyte.
    /// </remarks>
    public static int Parse(ArgumentResult result, string optionName)
    {
        ArgumentNullException.ThrowIfNull(result);

        // System.CommandLine's own arity check refuses a missing value before this parser runs, so
        // the token list is empty only for an option that sets ArgumentArity.ZeroOrOne; indexing it
        // unguarded would throw there instead of reporting the option.
        string value = result.Tokens.Count > 0 ? result.Tokens[0].Value : string.Empty;

        // NumberStyles.None reads digits alone, so a leading sign, a decimal point and a thousands
        // separator all fall to the one message rather than to three different refusals.
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int size) || size < Smallest)
        {
            result.AddError($"{optionName} must be a whole number of {Sizes}, but was '{value}'.");
            return int.MaxValue;
        }

        return size;
    }
}
