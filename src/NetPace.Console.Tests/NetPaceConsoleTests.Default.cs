using Microsoft.Extensions.DependencyInjection;

namespace NetPace.Console.Tests;

public sealed partial class NetPaceConsoleTests
{
    public sealed class Default
    {
        [Fact]
        public async Task Should_Not_Include_LocalIPAddress_Or_Hostname_In_Default_Output()
        {
            // SCENARIO: Default output does not include LocalIPAddress or Hostname

            // Given
            var services = StubServices();
            services.AddSingleton<IClientInfoProvider>(new ClientInfoProviderStub());
            var host = GetCommandLineTestHost(services);

            // When
            var result = await host.RunAsync([]);

            // Then
            Assert.Equal(0, result.ExitCode);
            await Verify(result.Output);
        }

        [Fact]
        public async Task Should_Not_Include_LocalIPAddress_Or_Hostname_In_Default_Output_With_Stub_Providing_Error_Values()
        {
            // SCENARIO: Default output remains clean even when IClientInfoProvider reports ERROR values

            // Given
            var services = StubServices();
            services.AddSingleton<IClientInfoProvider>(new ClientInfoProviderErrorStub());
            var host = GetCommandLineTestHost(services);

            // When
            var result = await host.RunAsync([]);

            // Then
            Assert.Equal(0, result.ExitCode);
            await Verify(result.Output);
        }
    }
}
