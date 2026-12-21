using Microsoft.Extensions.DependencyInjection;

namespace NetPace.Console.Tests;

public sealed partial class NetPaceConsoleTests
{
    public sealed class TransferSize
    {
        [Theory]
        [InlineData("--download-size", "0", "download-zero")]
        [InlineData("--download-size", "-1", "download-negative")]
        [InlineData("--download-size", "2.5", "download-fraction")]
        [InlineData("--download-size", "lots", "download-words")]
        [InlineData("--upload-size", "0", "upload-zero")]
        [InlineData("--upload-size", "-1", "upload-negative")]
        [InlineData("--upload-size", "2.5", "upload-fraction")]
        [InlineData("--upload-size", "lots", "upload-words")]
        [InlineData("--download-size", "1,024", "download-separated")]
        [InlineData("--download-size", "+1", "download-signed")]
        [InlineData("--upload-size", " 1", "upload-padded")]
        [InlineData("--download-size", "2147483647", "download-past-the-largest")]
        [InlineData("--upload-size", "2147483648", "upload-past-the-largest")]
        public async Task EitherSize_GivenAValueTheRunCannotUse_IsRefusedBeforeAnyTestRuns(string option, string value, string caseName)
        {
            // SCENARIO: A download or upload size below one exits two

            // Given
            var (host, serviceCalls) = HostRecordingMeasurements();

            // When
            var result = await host.RunAsync([option, value], TestContext.Current.CancellationToken);

            // Then the command line itself is what was refused, so the code is the usage error and
            // nothing was measured on the way to it.
            Assert.Equal(2, result.ExitCode);
            Assert.Empty(serviceCalls);
            Assert.Empty(result.Output);

            await Verify(result.ErrorOutput).UseTextForParameters(caseName);
        }

        [Theory]
        [InlineData("--download-size", "0", "--no-download")]
        [InlineData("--upload-size", "0", "--no-upload")]
        public async Task EitherSize_GivenAValueTheRunCannotUse_IsRefusedEvenWhereThatTestWouldNotHaveRun(string option, string value, string skipSwitch)
        {
            // Given a size the run cannot use, alongside the switch that turns that very test off.
            var (host, serviceCalls) = HostRecordingMeasurements();

            // When
            var result = await host.RunAsync([option, value, skipSwitch], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(2, result.ExitCode);
            Assert.Empty(serviceCalls);
            Assert.Contains(option, result.ErrorOutput, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("--download-size")]
        [InlineData("--upload-size")]
        public async Task EitherSize_GivenNoValueAtAll_IsRefusedBeforeAnyTestRuns(string option)
        {
            // Given the option named with nothing after it.
            var (host, serviceCalls) = HostRecordingMeasurements();

            // When
            var result = await host.RunAsync([option], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(2, result.ExitCode);
            Assert.Empty(serviceCalls);
            Assert.Contains(option, result.ErrorOutput, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("--downloadsize 5", "--download-size")]
        [InlineData("--downloadsize=5", "--download-size")]
        [InlineData("--downloadsize", "--download-size")]
        [InlineData("--uploadsize 5", "--upload-size")]
        [InlineData("--uploadsize=5", "--upload-size")]
        [InlineData("--uploadsize", "--upload-size")]
        [InlineData("--downloadsize 5 servers", "--download-size")]
        [InlineData("--uploadsize 5 servers", "--upload-size")]
        [InlineData("servers --downloadsize 5", "--download-size")]
        [InlineData("servers --uploadsize 5", "--upload-size")]
        public async Task ARenamedSizeOption_IsRefusedWithTheNameThatReplacesIt(string commandLine, string replacement)
        {
            // SCENARIO: A renamed size option names its replacement

            // Given
            var (host, serviceCalls) = HostRecordingMeasurements();

            // When
            var result = await host.RunAsync(commandLine.Split(' '), TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(2, result.ExitCode);
            Assert.Empty(serviceCalls);
            Assert.Contains(replacement, result.ErrorOutput, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("--download-size", "1", 1)]
        [InlineData("--upload-size", "1", 1)]
        [InlineData("--download-size", "2147483646", 2147483646)]
        [InlineData("--upload-size", "2147483646", 2147483646)]
        public async Task EitherSize_AtEitherEndOfTheAcceptedRange_IsAccepted(string option, string value, int expected)
        {
            // SCENARIO: The new size options cap the test

            // Given
            var (services, accessor) = BuildServicesWithSettingsAccessor();
            var host = GetCommandLineTestHost(services);

            // When
            var result = await host.RunAsync([option, value, "--simple"], TestContext.Current.CancellationToken);

            // Then both ends bind, so a range check written one off - refusing its own boundary -
            // fails here rather than only when a user types the largest size.
            Assert.Equal(0, result.ExitCode);
            var settings = Ookla(accessor);
            Assert.Equal(expected, option == "--download-size" ? settings.DownloadTest.DownloadSizeMb : settings.UploadTest.UploadSizeMb);
        }
    }
}
