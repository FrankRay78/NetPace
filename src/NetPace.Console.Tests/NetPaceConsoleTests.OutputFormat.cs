namespace NetPace.Console.Tests;

/// <summary>
/// CLI behaviour for choosing an output format: <c>--minimal</c>, <c>--simple</c>, <c>--csv</c>
/// and <c>--json</c> are mutually exclusive peers, the retired <c>--verbosity</c> switch is
/// rejected outright, and the default format carries no diagnostic prose.
/// </summary>
public sealed partial class NetPaceConsoleTests
{
    public sealed class OutputFormat
    {
        private static CommandLineTestHost HostWith()
        {
            return new CommandLineTestHost(StubServices());
        }

        private static string[] ArgsFrom(string commandLine)
        {
            return commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        }

        [Fact]
        public async Task Simple_Produces_A_Named_Line_Per_Figure()
        {
            // Given
            var host = HostWith();

            // When
            var result = await host.RunAsync(["--simple"], TestContext.Current.CancellationToken);

            // Then the whole output is a named line per figure.
            Assert.Equal(0, result.ExitCode);
            await Verify(result.Output);
        }

        [Fact]
        public async Task Simple_Composes_With_The_Result_Shaping_Options()
        {
            // Given
            var host = HostWith();

            // When the line-per-figure format is combined with unit and scale selection.
            var result = await host.RunAsync(["--simple", "--unit", "bytes", "--unit-scale", "Kilo", "--unit-system", "IEC"], TestContext.Current.CancellationToken);

            // Then each figure carries the chosen units.
            Assert.Equal(0, result.ExitCode);
            await Verify(result.Output);
        }

        [Theory]
        [InlineData("")]
        [InlineData("--simple")]
        [InlineData("--minimal")]
        [InlineData("--csv")]
        [InlineData("--json")]
        [InlineData("--no-download")]
        public async Task No_Invocation_Emits_Bytes_And_Duration_Prose(string commandLine)
        {
            // The bytes-and-duration lines the retired --verbosity Debug added (Refs #267) are
            // gone, and no format brings them back. Every row here is an invocation that runs to
            // completion and reaches a writer: the exit-code assertion is what keeps that true,
            // because an invocation rejected at parse time would satisfy the prose assertions
            // without ever producing output. --verbosity itself is covered by the rejection
            // theory below, not here.

            // Given
            var host = HostWith();

            // When
            var result = await host.RunAsync(ArgsFrom(commandLine), TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(0, result.ExitCode);
            Assert.DoesNotContain("downloaded in", result.Output);
            Assert.DoesNotContain("uploaded in", result.Output);
        }

        [Theory]
        [InlineData("--verbosity")]
        [InlineData("--verbosity Minimal")]
        [InlineData("--verbosity Normal")]
        [InlineData("--verbosity Debug")]
        [InlineData("--verbosity NotAValue")]
        public async Task Verbosity_Is_Rejected_With_The_Same_Error_Whatever_Its_Value(string commandLine)
        {
            // Given
            var host = HostWith();

            // When
            var result = await host.RunAsync(ArgsFrom(commandLine), TestContext.Current.CancellationToken);

            // Then the error says the switch is gone and points at --help, and names no
            // replacement - --simple replaces only one of the three former values.
            Assert.Equal(2, result.ExitCode);
            Assert.Contains("--verbosity has been removed, see --help.", result.ErrorOutput);
            Assert.DoesNotContain("--simple", result.ErrorOutput);
        }

        [Theory]
        [InlineData("--csv --json", "--csv, --json")]
        [InlineData("--csv --simple", "--csv, --simple")]
        [InlineData("--json --simple", "--json, --simple")]
        [InlineData("--csv --json-pretty", "--csv, --json-pretty")]
        [InlineData("--json-pretty --simple", "--json-pretty, --simple")]
        [InlineData("--csv --json --simple", "--csv, --json, --simple")]
        [InlineData("--csv --minimal", "--csv, --minimal")]
        [InlineData("--minimal --simple", "--minimal, --simple")]
        [InlineData("--json --minimal", "--json, --minimal")]
        public async Task More_Than_One_Output_Format_Is_Rejected_Naming_The_Conflict(string commandLine, string conflict)
        {
            // Given
            var host = HostWith();

            // When
            var result = await host.RunAsync(ArgsFrom(commandLine), TestContext.Current.CancellationToken);

            // Then the error identifies which switches conflicted rather than silently picking one.
            Assert.Equal(2, result.ExitCode);
            Assert.Contains($"Only one output format may be specified: {conflict}.", result.ErrorOutput);
        }

        [Theory]
        [InlineData("-q")]
        [InlineData("--quiet")]
        public async Task Output_Format_Conflict_Is_Reported_Even_When_Quiet(string quiet)
        {
            // A script that suppresses output still needs to be told why it got nothing back,
            // so the conflict is reported despite --quiet - as configuration errors already are.

            // Given
            var host = HostWith();

            // When
            var result = await host.RunAsync([quiet, "--csv", "--simple"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(2, result.ExitCode);
            Assert.Contains("Only one output format may be specified: --csv, --simple.", result.ErrorOutput);
        }

        [Fact]
        public async Task Output_Format_Conflict_Does_Not_Hide_An_Unrelated_Option_Error()
        {
            // Regression (Refs #267): reporting the conflict as a command-level parse error made
            // System.CommandLine discard every option-level error, so a run with two mistakes
            // reported only the format one - and the --verbosity removal notice, the message most
            // likely to accompany a stale format flag, was the one hidden.

            // Given
            var host = HostWith();

            // When both a format conflict and an unparseable option value are present.
            var result = await host.RunAsync(["--csv", "--json", "--unit", "NotAUnit"], TestContext.Current.CancellationToken);

            // Then the option error is reported rather than masked by the conflict.
            Assert.Equal(2, result.ExitCode);
            Assert.Contains("NotAUnit", result.ErrorOutput);
        }

        [Fact]
        public async Task Retired_Verbosity_Is_Reported_Alongside_An_Output_Format_Conflict()
        {
            // Regression (Refs #267): see above - a script migrating off --verbosity is exactly
            // the script carrying a stale format flag, so this pair must not swallow the notice.

            // Given
            var host = HostWith();

            // When
            var result = await host.RunAsync(["--verbosity", "Minimal", "--csv", "--json"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(2, result.ExitCode);
            Assert.Contains("--verbosity has been removed, see --help.", result.ErrorOutput);
        }

        [Fact]
        public async Task Json_And_JsonPretty_Together_Remain_Accepted()
        {
            // --json-pretty shapes the same format rather than selecting a second one.

            // Given
            var host = HostWith();

            // When
            var result = await host.RunAsync(["--json", "--json-pretty"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(0, result.ExitCode);
            Assert.DoesNotContain("Only one output format", result.ErrorOutput);
        }
    }
}
