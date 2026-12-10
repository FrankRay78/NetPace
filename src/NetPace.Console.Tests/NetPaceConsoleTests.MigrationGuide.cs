using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;

namespace NetPace.Console.Tests;

public sealed partial class NetPaceConsoleTests
{
    public sealed partial class MigrationGuide
    {
        private const int UsageError = 2;

        [Fact]
        public async Task CommandLines_InTheMigrationGuide_AreNoUsageError()
        {
            // Given
            var guide = await System.IO.File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "MIGRATING_FROM_SPEEDTEST_CLI.md"));
            var commandLines = CommandLinesIn(guide);
            var outputDirectory = Directory.CreateTempSubdirectory("netpace-guide-");
            var usageErrors = new List<string>();

            try
            {
                foreach (var arguments in commandLines)
                {
                    // Ends a --loop line at its first pause.
                    using var cancellation = new CancellationTokenSource();
                    var services = new ServiceCollection();
                    services.AddSingleton<ISpeedTestService, SpeedTestStub>();
                    services.AddSingleton<IClock, ClockStub>();
                    services.AddSingleton<IWaiter>(new SelfCancellingWaiter(1, cancellation));

                    // When
                    var result = await GetCommandLineTestHost(services)
                        .RunAsync(WritingInto(outputDirectory.FullName, arguments), cancellation.Token);

                    if (result.ExitCode == UsageError)
                    {
                        usageErrors.Add($"netpace {string.Join(' ', arguments)}: {result.ErrorOutput.Trim()}");
                    }
                }
            }
            finally
            {
                outputDirectory.Delete(recursive: true);
            }

            // Then
            Assert.NotEmpty(commandLines);
            Assert.Empty(usageErrors);
        }

        /// <summary>
        /// The arguments of every NetPace command line in the guide: those in fenced blocks, as a
        /// shell line or an argument list, and those quoted inline.
        /// </summary>
        private static List<string[]> CommandLinesIn(string markdown)
        {
            var commandLines = new List<string[]>();
            var fenced = false;

            foreach (var line in markdown.ReplaceLineEndings("\n").Split('\n'))
            {
                if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
                {
                    fenced = !fenced;
                    continue;
                }

                var argumentLists = ArgumentList().Matches(line);

                if (argumentLists.Count > 0)
                {
                    commandLines.AddRange(argumentLists.Select(list =>
                        Quoted().Matches(list.Value).Skip(1).Select(word => word.Groups[1].Value).ToArray()));
                }
                else if (fenced)
                {
                    commandLines.AddRange(Command().Matches(line).Select(match => Arguments(match.Groups[1].Value)));
                }
                else
                {
                    commandLines.AddRange(InlineCode().Matches(line)
                        .SelectMany(code => Command().Matches(code.Groups[1].Value))
                        .Select(match => Arguments(match.Groups[1].Value)));
                }
            }

            return commandLines;
        }

        // Stops where the shell would: a pipe, a redirect, the next command or a comment.
        private static string[] Arguments(string text) =>
            Word().Matches(text)
                .Select(word => word.Value)
                .TakeWhile(word => !ShellSyntax().IsMatch(word))
                .Select(word => word.Trim('"', '\''))
                .ToArray();

        // The lines run as written, except that what they would write goes to a scratch directory.
        private static string[] WritingInto(string directory, string[] arguments) =>
            arguments
                .Select((argument, index) => index > 0 && arguments[index - 1] is "-f" or "--file" or "--diagnostics-file"
                    ? Path.Combine(directory, Path.GetFileName(argument))
                    : argument)
                .ToArray();

        // The program itself, bare or by path, but not a file or package named after it.
        [GeneratedRegex(@"(?<![\w.-])netpace(?![\w./-])(.*)")]
        private static partial Regex Command();

        [GeneratedRegex(@"\[\s*""netpace""[^\]]*\]")]
        private static partial Regex ArgumentList();

        [GeneratedRegex(@"""([^""]*)""")]
        private static partial Regex Quoted();

        [GeneratedRegex("`([^`]+)`")]
        private static partial Regex InlineCode();

        [GeneratedRegex(@"""[^""]*""|'[^']*'|[^\s""']+")]
        private static partial Regex Word();

        [GeneratedRegex(@"^(\d?>|[|<;&#)])")]
        private static partial Regex ShellSyntax();
    }
}
