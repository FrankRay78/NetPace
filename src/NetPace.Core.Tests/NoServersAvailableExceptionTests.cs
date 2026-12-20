using Shouldly;

namespace NetPace.Core.Tests;

public sealed class NoServersAvailableExceptionTests
{
    [Fact]
    public void Constructor_WithMessage_CarriesThatMessage()
    {
        // Given a consumer's own message
        // When
        var exception = new NoServersAvailableException("Nothing answered in Frankfurt");

        // Then it replaces the one NetPace reports, and there is no cause
        exception.Message.ShouldBe("Nothing answered in Frankfurt");
        exception.InnerException.ShouldBeNull();
    }

    [Fact]
    public void Constructor_WithMessageAndInnerException_CarriesBoth()
    {
        // Given a consumer's own message and the failure behind it
        var cause = new HttpRequestException("No such host is known");

        // When
        var exception = new NoServersAvailableException("Nothing answered in Frankfurt", cause);

        // Then
        exception.Message.ShouldBe("Nothing answered in Frankfurt");
        exception.InnerException.ShouldBeSameAs(cause);
    }
}
