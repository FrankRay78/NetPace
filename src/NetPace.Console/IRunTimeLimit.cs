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
/// <param name="timeProvider">
/// The clock the limit runs on, or <see langword="null"/> for the system clock. A test passes one
/// it moves itself, so what fires at the duration given can be checked without waiting it out.
/// </param>
public sealed class RunTimeLimit(TimeProvider? timeProvider = null) : IRunTimeLimit
{
    private readonly TimeProvider timeProvider = timeProvider ?? TimeProvider.System;

    /// <inheritdoc/>
    public CancellationTokenSource Start(TimeSpan limit) => new(limit, timeProvider);
}
