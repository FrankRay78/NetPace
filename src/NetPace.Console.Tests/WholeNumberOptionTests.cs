using System.CommandLine;

namespace NetPace.Console.Tests;

public sealed class WholeNumberOptionTests
{
    [Fact]
    public void Parse_ValueOmittedOnAnOptionalValueOption_ReportsTheOptionAndTheRange()
    {
        // Given an option whose value may be omitted. That arity is the one that hands a custom
        // parser no token at all.
        var option = new Option<int>("--count")
        {
            Arity = ArgumentArity.ZeroOrOne,
            CustomParser = result => WholeNumberOption.Parse(result, "--count", largest: int.MaxValue)
        };
        var command = new RootCommand();
        command.Options.Add(option);

        // When
        var result = command.Parse("--count");

        // Then
        string message = Assert.Single(result.Errors).Message;
        Assert.Contains("--count", message, StringComparison.Ordinal);
        Assert.Contains(WholeNumberOption.Range, message, StringComparison.Ordinal);
    }
}
