namespace NetPace.Console;

/// <summary>
/// Bounds how long one speed test run may take.
/// </summary>
/// <remarks>
/// A seam rather than a bare timer, so a test can decide when a run is cut short instead of
/// waiting out a duration: a suite that had to sit through the limit to watch it fire would be
/// neither fast nor repeatable.
/// </remarks>
public interface IRunTimeLimit
{
    /// <summary>
    /// Starts the limit for one run, returning the source that fires when it is reached. The
    /// caller owns it and disposes it when the run ends, so the next run starts a limit of its own.
    /// </summary>
    /// <param name="limit">How long the run may take. Always a positive duration.</param>
    CancellationTokenSource Start(TimeSpan limit);
}

/// <summary>
/// The run time limit as a clock keeps it.
/// </summary>
/// <param name="timeProviderOverride">The clock the limit runs on; the system clock when omitted.</param>
public sealed class RunTimeLimit(TimeProvider? timeProviderOverride = null) : IRunTimeLimit
{
    private readonly TimeProvider timeProvider = timeProviderOverride ?? TimeProvider.System;

    /// <inheritdoc/>
    public CancellationTokenSource Start(TimeSpan limit) => new(limit, timeProvider);
}
