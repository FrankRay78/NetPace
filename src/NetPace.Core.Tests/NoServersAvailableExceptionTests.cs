using Shouldly;

namespace NetPace.Core.Tests;

public sealed class NoServersAvailableExceptionTests
{
    [Fact]
    public void Constructor_WithAMessage_CarriesIt()
    {
        // Given a consumer's own message
        // When the exception is built with it
        var exception = new NoServersAvailableException("Nothing answered from here");

        // Then it replaces the one NetPace reports
        exception.Message.ShouldBe("Nothing answered from here");
        exception.InnerException.ShouldBeNull();
    }

    [Fact]
    public void Constructor_WithAMessageAndAnInnerException_CarriesBoth()
    {
        // Given a consumer's own message and the failure behind it
        var cause = new HttpRequestException("connection refused");

        // When the exception is built with them
        var exception = new NoServersAvailableException("Nothing answered from here", cause);

        // Then both are readable from it
        exception.Message.ShouldBe("Nothing answered from here");
        exception.InnerException.ShouldBeSameAs(cause);
    }
}
