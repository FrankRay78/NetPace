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
        [InlineData("--downloadsize", "+1", "download-signed")]
        [InlineData("--uploadsize", " 1", "upload-padded")]
        [InlineData("--downloadsize", "2147483647", "download-past-the-largest")]
        [InlineData("--uploadsize", "2147483648", "upload-past-the-largest")]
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

            // Then
            Assert.Equal(2, result.ExitCode);
            Assert.Empty(serviceCalls);
            Assert.Contains(option, result.ErrorOutput, StringComparison.Ordinal);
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
            Assert.Contains(option, result.ErrorOutput, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("--downloadsize", "1", 1)]
        [InlineData("--uploadsize", "1", 1)]
        [InlineData("--downloadsize", "2147483646", 2147483646)]
        [InlineData("--uploadsize", "2147483646", 2147483646)]
        public async Task EitherSize_AtEitherEndOfTheAcceptedRange_IsAccepted(string option, string value, int expected)
        {
            // Given
            var (services, accessor) = BuildServicesWithSettingsAccessor();
            var host = GetCommandLineTestHost(services);

            // When
            var result = await host.RunAsync([option, value, "--simple"]);

            // Then both ends bind, so a range check written one off - refusing its own boundary -
            // fails here rather than only when a user types the largest size.
            Assert.Equal(0, result.ExitCode);
            var settings = Ookla(accessor);
            Assert.Equal(expected, option == "--downloadsize" ? settings.DownloadTest.DownloadSizeMb : settings.UploadTest.UploadSizeMb);
        }
    }
}
