using Microsoft.Extensions.DependencyInjection;

namespace NetPace.Console.Tests;

public sealed partial class NetPaceConsoleTests
{
    public sealed class TransferSize
    {
        [Theory]
        [InlineData("--downloadsize", "0", "download-zero")]
        [InlineData("--downloadsize", "-1", "download-negative")]
        [InlineData("--downloadsize", "2.5", "download-fraction")]
        [InlineData("--downloadsize", "lots", "download-words")]
        [InlineData("--uploadsize", "0", "upload-zero")]
        [InlineData("--uploadsize", "-1", "upload-negative")]
        [InlineData("--uploadsize", "2.5", "upload-fraction")]
        [InlineData("--uploadsize", "lots", "upload-words")]
        [InlineData("--downloadsize", "1,024", "download-separated")]
        public async Task EitherSize_GivenAValueTheRunCannotUse_IsRefusedBeforeAnyTestRuns(string option, string value, string caseName)
        {
            // SCENARIO: A download or upload size below one exits two

            // Given
            var (host, serviceCalls) = HostRecordingMeasurements();

            // When
            var result = await host.RunAsync([option, value]);

            // Then the command line itself is what was refused, so the code is the usage error and
            // nothing was measured on the way to it.
            Assert.Equal(2, result.ExitCode);
            Assert.Empty(serviceCalls);
            Assert.Empty(result.Output);

            // The snapshot is named for the refused case in words, so the filename reads as the
            // case it covers rather than as the raw value.
            await Verify(result.ErrorOutput).UseTextForParameters(caseName);
        }

        [Theory]
        [InlineData("--downloadsize", "0", "--no-download")]
        [InlineData("--uploadsize", "0", "--no-upload")]
        public async Task EitherSize_GivenAValueTheRunCannotUse_IsRefusedEvenWhereThatTestWouldNotHaveRun(string option, string value, string skipSwitch)
        {
            // Given a size the run cannot use, alongside the switch that turns that very test off.
            var (host, serviceCalls) = HostRecordingMeasurements();

            // When
            var result = await host.RunAsync([option, value, skipSwitch]);

            // Then the value is refused on its own terms, rather than excused by the test it caps
            // never being run.
            Assert.Equal(2, result.ExitCode);
            Assert.Empty(serviceCalls);
        }

        [Theory]
        [InlineData("--downloadsize")]
        [InlineData("--uploadsize")]
        public async Task EitherSize_GivenNoValueAtAll_IsRefusedBeforeAnyTestRuns(string option)
        {
            // Given the option named with nothing after it.
            var (host, serviceCalls) = HostRecordingMeasurements();

            // When
            var result = await host.RunAsync([option]);

            // Then
            Assert.Equal(2, result.ExitCode);
            Assert.Empty(serviceCalls);
            Assert.NotEmpty(result.ErrorOutput);
        }

        [Theory]
        [InlineData("--downloadsize")]
        [InlineData("--uploadsize")]
        public async Task EitherSize_GivenOneMegabyte_IsAccepted(string option)
        {
            // Given
            var (services, accessor) = BuildServicesWithSettingsAccessor();
            var host = GetCommandLineTestHost(services);

            // When
            var result = await host.RunAsync([option, "1", "--simple"]);

            // Then the smallest usable cap is a cap the run honours, not one it refuses.
            Assert.Equal(0, result.ExitCode);
            var settings = Ookla(accessor);
            Assert.Equal(1, option == "--downloadsize" ? settings.DownloadTest.DownloadSizeMb : settings.UploadTest.UploadSizeMb);
        }

        [Theory]
        [InlineData("--count", "2")]
        [InlineData("--loop")]
        public async Task ADelayTheRunCannotWait_IsRefusedBeforeAnyTestRuns(params string[] repeat)
        {
            // SCENARIO: A delay the run cannot wait exits two

            // Given a repeating run asked to wait longer than it can between tests.
            var (host, serviceCalls) = HostRecordingMeasurements();

            // When
            var result = await host.RunAsync([.. repeat, "--delay", "31d"]);

            // Then the delay is refused up front, so a --loop run never starts rather than
            // throwing after its first test.
            Assert.Equal(2, result.ExitCode);
            Assert.Empty(serviceCalls);
            Assert.Contains("--delay", result.ErrorOutput, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("-1")]
        [InlineData("-00:00:00.001")]
        public async Task ANegativeDelay_IsRefusedBeforeAnyTestRuns(string value)
        {
            // Given a delay below zero, which no run can wait: -00:00:00.001 is .NET's own
            // infinite timeout, so a run that accepted it would wait for ever.
            var (host, serviceCalls) = HostRecordingMeasurements();

            // When
            var result = await host.RunAsync(["--delay", value]);

            // Then
            Assert.Equal(2, result.ExitCode);
            Assert.Empty(serviceCalls);
            Assert.Contains("--delay", result.ErrorOutput, StringComparison.Ordinal);
        }
    }
}
