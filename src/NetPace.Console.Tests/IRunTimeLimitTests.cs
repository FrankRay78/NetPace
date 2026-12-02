using Microsoft.Extensions.Time.Testing;

namespace NetPace.Console.Tests;

/// <summary>
/// The run time limit a run gets when nothing replaces it: the one that reads a real clock.
/// </summary>
public sealed class IRunTimeLimitTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(10);

    [Fact]
    public void Start_WithTheLimitNotYetElapsed_HasNotAskedTheRunToStop()
    {
        // SCENARIO: The run time limit fires at the duration given

        // Given a limit of ten minutes on a clock the test moves itself.
        var time = new FakeTimeProvider();
        using var source = new RunTimeLimit(time).Start(Limit);

        // When all but the last tick of it has passed.
        time.Advance(Limit - TimeSpan.FromTicks(1));

        // Then the run has not been told to stop: a limit that fired early would cut a run short
        // of the duration the user asked for.
        Assert.False(source.IsCancellationRequested);
    }

    [Fact]
    public void Start_OnceTheLimitHasElapsed_AsksTheRunToStop()
    {
        // SCENARIO: The run time limit fires at the duration given

        // Given
        var time = new FakeTimeProvider();
        using var source = new RunTimeLimit(time).Start(Limit);

        // When the duration given has passed.
        time.Advance(Limit);

        // Then the run is told to stop, which is the whole of what bounds a scheduled run.
        Assert.True(source.IsCancellationRequested);
    }

    [Fact]
    public void Start_CalledAgain_GivesTheNextRunALimitOfItsOwn()
    {
        // Given a first run's limit reached.
        var time = new FakeTimeProvider();
        var limit = new RunTimeLimit(time);
        using var first = limit.Start(Limit);
        time.Advance(Limit);

        // When a second run starts.
        using var second = limit.Start(Limit);

        // Then it begins unbounded by what the first run used up.
        Assert.True(first.IsCancellationRequested);
        Assert.False(second.IsCancellationRequested);
    }
}
