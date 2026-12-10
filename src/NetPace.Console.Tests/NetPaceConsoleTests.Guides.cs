using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;

namespace NetPace.Console.Tests;

public sealed partial class NetPaceConsoleTests
{
    public sealed partial class Guides
    {
        private const int UsageError = 2;

        private static readonly string[] OutputFileOptions = ["-f", "--file", "--diagnostics-file"];

        [Fact]
        public async Task CommandLines_InTheMigrationGuide_AreNoUsageError()
        {
            // Given
            List<string[]> commandLines = await CommandLinesInGuideAsync("MIGRATING_FROM_SPEEDTEST_CLI.md");

            // When
            List<string> usageErrors = await UsageErrorsAsync(commandLines);

            // Then
            // One line of each form: a fenced shell line, an argument list and inline code.
            Assert.Contains(commandLines, line => line.Contains("--min-download"));
            Assert.Contains(commandLines, line => line.SequenceEqual(["--json", "--fail-on", "total"]));
            Assert.Contains(commandLines, line => line.SequenceEqual(["--connections", "1"]));
            Assert.Empty(usageErrors);
        }

        [Fact]
        public async Task CommandLines_InTheUnattendedGuide_AreNoUsageError()
        {
            // Given
            List<string[]> commandLines = await CommandLinesInGuideAsync("RUNNING_UNATTENDED.md");

            // When
            List<string> usageErrors = await UsageErrorsAsync(commandLines);

            // Then
            // Each script's command is continued over several lines, and is read whole.
            Assert.Contains(commandLines, line => line.Contains("--server-url") && line.Contains("--min-download"));
            Assert.Contains(commandLines, line => line.Contains("librespeed") && line.Contains("--device-id"));
            Assert.Empty(usageErrors);
        }

        [Fact]
        public async Task CutColumns_InTheUnattendedGuide_AreTheOnesItDescribes()
        {
            // Given
            string guide = await ReadGuideAsync("RUNNING_UNATTENDED.md");
            int[] columns = CutFields().Match(guide).Groups[1].Value.Split(',').Select(int.Parse).ToArray();

            // When
            var result = await GetCommandLineTestHost(StubServices()).RunAsync(["--csv"]);

            // Then
            string[] header = result.Output.ReplaceLineEndings("\n").Split('\n')[0].Split(',');
            Assert.Equal(
                ["Timestamp", "LatencyMilliseconds", "DownloadSpeedBitsPerSecond", "DownloadFailed", "UploadSpeedBitsPerSecond", "UploadFailed"],
                columns.Select(column => header[column - 1]));
        }

        private static Task<string> ReadGuideAsync(string fileName) =>
            System.IO.File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, fileName));

        private static async Task<List<string[]>> CommandLinesInGuideAsync(string fileName) =>
            CommandLinesIn(await ReadGuideAsync(fileName));

        private static async Task<List<string>> UsageErrorsAsync(List<string[]> commandLines)
        {
            DirectoryInfo outputDirectory = Directory.CreateTempSubdirectory("netpace-guide-");
            var usageErrors = new List<string>();

            try
            {
                foreach (string[] arguments in commandLines)
                {
                    // Ends a --loop line at its first pause.
                    using var cancellation = new CancellationTokenSource();
                    var services = new ServiceCollection();
                    services.AddSingleton<ISpeedTestService, SpeedTestStub>();
                    services.AddSingleton<IClock, ClockStub>();
                    services.AddSingleton<IWaiter>(new SelfCancellingWaiter(1, cancellation));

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

            return usageErrors;
        }

        /// <summary>
        /// The arguments of every NetPace command line in the guide: those in fenced blocks, as a
        /// shell line or an argument list, and those quoted inline.
        /// </summary>
        private static List<string[]> CommandLinesIn(string markdown)
        {
            var commandLines = new List<string[]>();
            var fenced = false;

            // A shell line ending in a backslash is one command with the line after it.
            foreach (string line in markdown.ReplaceLineEndings("\n").Replace("\\\n", " ").Split('\n'))
            {
                if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
                {
                    fenced = !fenced;
                    continue;
                }

                MatchCollection argumentLists = ArgumentList().Matches(line);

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

        // Stops at a pipe, redirect, next command or comment set off by a space.
        private static string[] Arguments(string text) =>
            Word().Matches(text)
                .Select(word => word.Value)
                .TakeWhile(word => !ShellSyntax().IsMatch(word))
                .Select(word => word.Trim('"', '\''))
                .ToArray();

        // The lines run as written, except that what they would write goes to a scratch directory.
        private static string[] WritingInto(string directory, string[] arguments)
        {
            // --file=path becomes --file path, so that its path is redirected too.
            string[] words = arguments
                .SelectMany(argument => argument.StartsWith("--", StringComparison.Ordinal) ? argument.Split('=', 2) : [argument])
                .ToArray();

            // -f is also --fastest, which takes no value.
            return words
                .Select((word, index) => index > 0 && OutputFileOptions.Contains(words[index - 1]) && !word.StartsWith('-')
                    ? Path.Combine(directory, Path.GetFileName(word))
                    : word)
                .ToArray();
        }

        [GeneratedRegex(@"\bcut -d, -f([\d,]+)")]
        private static partial Regex CutFields();

        // "netpace" bare or after a path, not inside a longer name such as netpace.csv. The
        // lookahead leaves the rest of the line to be matched again, for a second command.
        [GeneratedRegex(@"(?<![\w.-])netpace(?![\w./-])(?=(.*))")]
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
