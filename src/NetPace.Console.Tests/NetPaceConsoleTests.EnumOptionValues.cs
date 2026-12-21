using NetPace.Core.Clients.Ookla;

namespace NetPace.Console.Tests;

public sealed partial class NetPaceConsoleTests
{
    public sealed class EnumOptionValues
    {
        private static CommandLineTestHost GetOptionValuesTestHost()
        {
            return GetCommandLineTestHost(StubServices());
        }

        [InlineData("--profile", "huge")]
        [InlineData("--unit", "BitsPerSecond")]
        [InlineData("--unit-scale", "Enormous")]
        [InlineData("--unit-system", "Imperial")]
        [InlineData("--file-mode", "Truncate")]
        [InlineData("--diagnostics-file-mode", "Truncate")]
        [InlineData("--fail-on", "Everything")]
        [InlineData("--provider", "fibrebox")]
        [Theory]
        public async Task UnknownOptionValue_IsRejectedAndTheValidValuesAreListed(string option, string value)
        {
            // SCENARIO: Rejected value lists the valid values as the help shows them

            // Given
            var host = GetOptionValuesTestHost();

            // When
            var result = await host.RunAsync([option, value], TestContext.Current.CancellationToken);

            // Then
            Assert.NotEqual(0, result.ExitCode);
            await Verify(result.ErrorOutput).UseParameters(option, value);
        }

        [InlineData("BitsPerSecond")]
        [InlineData("BytesPerSecond")]
        [InlineData("bitspersecond")]
        [Theory]
        public async Task Unit_RejectsTheFormerPerSecondSpellings(string value)
        {
            // Given
            var host = GetOptionValuesTestHost();

            // When
            var result = await host.RunAsync(["--unit", value], TestContext.Current.CancellationToken);

            // Then
            Assert.NotEqual(0, result.ExitCode);
        }

        public static TheoryData<string, string> EveryValueTheHelpLists()
        {
            var data = new TheoryData<string, string>();

            Add("--profile", OptionValues.Profiles);
            Add("--unit", OptionValues.Units);
            Add("--unit-scale", OptionValues.UnitScales);
            Add("--unit-system", OptionValues.UnitSystems);
            Add("--file-mode", OptionValues.FileModes);
            Add("--diagnostics-file-mode", OptionValues.FileModes);
            Add("--fail-on", OptionValues.FailOnModes);

            return data;

            void Add<T>(string option, OptionValueSet<T> set) where T : struct, Enum
            {
                foreach (T value in Enum.GetValues<T>())
                {
                    data.Add(option, set.Spell(value));
                }
            }
        }

        [Theory]
        [MemberData(nameof(EveryValueTheHelpLists))]
        public async Task EveryValueTheHelpLists_IsAccepted(string option, string value)
        {
            // A value an option can take but the set does not spell arrives here as its enumeration
            // member name, which the parser rejects — so a forgotten spelling fails rather than hiding.

            // Given
            var host = GetOptionValuesTestHost();

            // When
            var result = await host.RunAsync(["--simple", option, value], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(0, result.ExitCode);
        }

        [InlineData("tiny", Profile.Tiny)]
        [InlineData("small", Profile.Small)]
        [InlineData("medium", Profile.Medium)]
        [InlineData("large", Profile.Large)]
        [InlineData("mega", Profile.Mega)]
        [Theory]
        public async Task Profile_EachSpelling_BindsToItsProfile(string value, Profile profile)
        {
            // Given
            var (services, accessor) = BuildServicesWithSettingsAccessor();
            var host = GetCommandLineTestHost(services);

            // When
            var result = await host.RunAsync(["--profile", value], TestContext.Current.CancellationToken);

            // Then — assert field-for-field (int[] DownloadSizes uses reference equality).
            Assert.Equal(0, result.ExitCode);
            var expected = new OoklaSpeedtestSettings(profile);
            var ookla = Ookla(accessor);
            Assert.Equal(expected.DownloadSizes, ookla.DownloadSizes);
            Assert.Equal(expected.DownloadSizeIterations, ookla.DownloadSizeIterations);
            Assert.Equal(expected.DownloadTest.DownloadParallelTasks, ookla.DownloadTest.DownloadParallelTasks);
            Assert.Equal(expected.DownloadTest.DownloadSizeMb, ookla.DownloadTest.DownloadSizeMb);
            Assert.Equal(expected.UploadTest.UploadSizeIncrementKb, ookla.UploadTest.UploadSizeIncrementKb);
            Assert.Equal(expected.UploadTest.UploadIncrements, ookla.UploadTest.UploadIncrements);
            Assert.Equal(expected.UploadTest.UploadSizeIterations, ookla.UploadTest.UploadSizeIterations);
            Assert.Equal(expected.UploadTest.UploadParallelTasks, ookla.UploadTest.UploadParallelTasks);
            Assert.Equal(expected.UploadTest.UploadSizeMb, ookla.UploadTest.UploadSizeMb);
        }

        [InlineData("auto")]
        [InlineData("base")]
        [InlineData("giga")]
        [InlineData("tera")]
        [InlineData("peta")]
        [Theory]
        public async Task UnitScale_EachSpelling_ShowsSpeedsInItsScale(string value)
        {
            // Given
            var host = GetOptionValuesTestHost();

            // When
            var result = await host.RunAsync(["--simple", "--unit-scale", value], TestContext.Current.CancellationToken);

            // Then — the snapshot shows the scale each spelling selects.
            Assert.Equal(0, result.ExitCode);
            await Verify(result.Output).UseParameters(value);
        }

        [InlineData("bits", "Bits", "BITS")]
        [InlineData("bytes", "Bytes", "BYTES")]
        [Theory]
        public async Task Unit_IsAcceptedInAnyCase(string lower, string mixed, string upper)
        {
            // Given — a host per run; one host captures output for a single run only.
            // When
            var lowerResult = await GetOptionValuesTestHost().RunAsync(["--simple", "--unit", lower], TestContext.Current.CancellationToken);
            var mixedResult = await GetOptionValuesTestHost().RunAsync(["--simple", "--unit", mixed], TestContext.Current.CancellationToken);
            var upperResult = await GetOptionValuesTestHost().RunAsync(["--simple", "--unit", upper], TestContext.Current.CancellationToken);

            // Then — all three spellings are accepted and report the same speeds.
            Assert.Equal(0, lowerResult.ExitCode);
            Assert.Equal(lowerResult.Output, mixedResult.Output);
            Assert.Equal(lowerResult.Output, upperResult.Output);
        }
    }
}
