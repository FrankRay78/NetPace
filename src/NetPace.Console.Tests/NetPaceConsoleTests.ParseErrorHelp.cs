namespace NetPace.Console.Tests;

/// <summary>
/// A command line the parser rejects is answered with the error and a pointer to <c>--help</c>, so
/// a user who mistyped is not left to guess where the options are listed.
/// </summary>
public sealed partial class NetPaceConsoleTests
{
    public sealed class ParseErrorHelp
    {
        // SCENARIO: A command-line parse error points to help
        [Theory]
        [InlineData("--bogus")]
        [InlineData("--file")]
        public async Task ParseError_TellsTheUserHowToGetHelp_AndKeepsTheUsageExitCode(string argument)
        {
            // Given an unrecognised option, or an option missing its argument
            var (host, serviceCalls) = HostRecordingMeasurements();

            // When netpace runs
            var result = await host.RunAsync([argument]);

            // Then nothing was measured, the error output says how to get help, and the exit code is the usage error's
            Assert.Empty(serviceCalls);
            Assert.Contains("--help", result.ErrorOutput);
            Assert.Equal(ExitCode.UsageError, result.ExitCode);
        }
    }
}
