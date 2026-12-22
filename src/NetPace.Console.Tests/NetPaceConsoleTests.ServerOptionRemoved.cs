namespace NetPace.Console.Tests;

/// <summary>
/// The <c>--server</c> switch is gone, and carries no hint of what to use instead.
/// </summary>
public sealed partial class NetPaceConsoleTests
{
    public sealed class ServerOptionRemoved
    {
        [Theory]
        [InlineData("--server http://test1.com")]
        [InlineData("--server 1234")]
        [InlineData("--server")]
        public async Task ServerOption_IsRejectedAsUnrecognisedWithoutMeasuring(string commandLine)
        {
            // Given
            var (host, serviceCalls) = HostRecordingMeasurements();

            // When
            var result = await host.RunAsync(commandLine.Split(' '), TestContext.Current.CancellationToken);

            // Then it fails as any other unrecognised option does, rather than being read as one
            // of the options that replaced it.
            Assert.Empty(serviceCalls);
            Assert.Equal(2, result.ExitCode);
            Assert.Contains("'--server'", result.ErrorOutput, StringComparison.Ordinal);
            Assert.DoesNotContain("--server-url", result.ErrorOutput, StringComparison.Ordinal);
        }
    }
}
