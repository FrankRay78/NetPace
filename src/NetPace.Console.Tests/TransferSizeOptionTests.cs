using System.CommandLine;

namespace NetPace.Console.Tests;

public sealed class TransferSizeOptionTests
{
    [Fact]
    public void Parse_ValueOmittedOnAnOptionalValueOption_ReportsTheOptionAndTheRange()
    {
        // Given an option whose value may be omitted. That arity is the one that hands a custom
        // parser no token at all.
        var option = new Option<int>("--downloadsize")
        {
            Arity = ArgumentArity.ZeroOrOne,
            CustomParser = result => TransferSizeOption.Parse(result, "--downloadsize")
        };
        var command = new RootCommand();
        command.Options.Add(option);

        // When
        var result = command.Parse("--downloadsize");

        // Then
        string message = Assert.Single(result.Errors).Message;
        Assert.Contains("--downloadsize", message, StringComparison.Ordinal);
        Assert.Contains(TransferSizeOption.Sizes, message, StringComparison.Ordinal);
    }
}
