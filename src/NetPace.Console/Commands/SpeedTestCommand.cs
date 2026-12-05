using System.Globalization;
using System.Text;
using NetPace.Console.ConsoleWriters;
using NetPace.Console.Diagnostics;
using NetPace.Console.Theming;
using NetPace.Core;

namespace NetPace.Console.Commands;

public sealed class SpeedTestCommand(IAnsiConsole console, ErrorOutput errorOutput, NoticeOutput noticeOutput, ISpeedTestService speedTestClient, IClock clock, IClientInfoProvider clientInfoProvider, IDiagnosticRecorder recorder, IWaiter waiter, IRunTimeLimit runTimeLimit, ILiveDisplayRefresh liveDisplayRefresh, Theme theme)
{
    /// <summary>
    /// What the user is told about a request abandoned at its own timeout: one composed line for
    /// every timeout that surfaces as an exception - a latency probe or the server-list fetch. The
    /// exception's own wording names the configured timeout that elapsed, which describes NetPace's
    /// own plumbing rather than telling the user the server never answered.
    /// </summary>
    private const string TimedOutMessage = "The speed test failed because the server did not respond in time.";

    /// <summary>
    /// The test count that stands for a run with no end of its own: what <c>--loop</c> asks for,
    /// where only a cancellation, <c>--fail-on</c> or an operational fault stops the run.
    /// </summary>
    private const int Unbounded = -1;

    /// <summary>
    /// Whether the user has already been told that the diagnostics file could not be written, so a
    /// run that keeps failing to write says it once.
    /// </summary>
    private bool _diagnosticWriteReported;

    /// <summary>
    /// Executes the speed test command using the provided settings.
    /// </summary>
    /// <remarks>
    /// Network and discovery outcomes are data, not errors: they are reported through the output
    /// counts and leave the exit code at <see cref="ExitCode.Success"/> unless the consumer opts
    /// in, with <c>--fail-on</c> for <see cref="ExitCode.FailOnTriggered"/> or with a
    /// <c>--min-download</c>, <c>--min-upload</c> or <c>--max-latency</c> target for
    /// <see cref="ExitCode.MissedTarget"/>. Otherwise only operational failures (which propagate
    /// out of this method to the top-level handler) produce a non-zero exit code.
    /// </remarks>
    public async Task<int> ExecuteAsync(SpeedTestCommandSettings settings, CancellationToken cancellationToken)
    {
        int exitCode = ExitCode.OperationalFault;

        try
        {
            exitCode = await RunAsync(settings, cancellationToken);
            return exitCode;
        }
        finally
        {
            // Written after the last per-iteration flush, and from a finally because a run that
            // threw an operational fault is exactly when its diagnostics matter most. exitCode is
            // the fault code here when RunAsync threw, which matches what the top-level handler
            // returns for anything it does not recognise as a usage error.
            recorder.Record("run.end", ("exit", exitCode.ToString(CultureInfo.InvariantCulture)));
            FlushDiagnostics(settings);
        }
    }

    private async Task<int> RunAsync(SpeedTestCommandSettings settings, CancellationToken cancellationToken)
    {
        IConsoleWriter writer = settings switch
        {
            { CSV: true } => new CSVConsoleWriter(),
            { Json: true } or { JsonPretty: true } => new JsonConsoleWriter(),
            { Minimal: true } => new MinimalConsoleWriter(),
            { Simple: true } => new SimpleConsoleWriter(),
            _ => new DefaultConsoleWriter(liveDisplayRefresh, theme)
        };

        if (writer.MachineReadable || !DefaultConsoleWriter.CanAnimate(console))
        {
            // Spectre wraps what it writes to the console's width - 80 when stdout is a pipe or a
            // redirect, the window width in a narrow terminal - and those breaks are real newlines in
            // the output, landing inside JSON string values and CSV header names. A record another
            // program reads carries only the breaks its own format defines, so the limit comes off for
            // these writers while the default human-readable output goes on wrapping to fit the
            // screen. CompositeAnsiConsole delegates Profile to its primary, so the terminal leg
            // shares this profile object and the lift reaches it wherever the composite is built.
            // An error needs no part of this: it goes to the error stream, whose console is given
            // no width limit at all.
            // --file output has never wrapped: FileConsole reports no width limit of its own.
            // Default output goes the same way wherever it cannot redraw, because there it writes
            // the --simple lines and those are the same contract whichever switch asked for them.
            console.Profile.Width = int.MaxValue;
        }

        // The one destination this run opens, and so the only one it closes. The terminal console
        // was handed to this command by its host and outlives it: the host writes an operational
        // fault to the console it registered once this method has thrown. Closing what it was
        // handed would break that line for any host whose console is disposable, which is what
        // the test host demonstrates; Spectre's own facade is not, so the shipped CLI never lost
        // it. Null wherever the run writes to no file.
        //
        // Whether the target already holds content is read here, as the file is opened, once per
        // run and before this run has written anything to it: a run that appends is itself about
        // to add content, so asking any later would answer about this run's own output.
        using FileConsole? openedFile = string.IsNullOrWhiteSpace(settings.OutputFile)
            ? null
            : new FileConsole(settings.OutputFile, settings.FileModeValue, StartsEmpty(settings));

        if (settings.Quiet || openedFile is not null)
        {
            var consoles = new List<IAnsiConsole>();

            if (!settings.Quiet)
            {
                // Add terminal output.
                consoles.Add(console);
            }

            if (openedFile is not null)
            {
                // Add file output.
                consoles.Add(openedFile);
            }

            // Composite console based on output targets.
            console = new CompositeAnsiConsole(console, consoles.ToArray());
        }

        // How many tests this run performs. The three ways to ask for a run - once, --count
        // times, or --loop until something stops it - differ in nothing below but this, so
        // every rule a run obeys is written once: what a failed test does, what --fail-on does,
        // what a cancellation does, which faults end the run, and when the pause happens.
        // --count carries no validator, so a count below one arrives here and is floored at one
        // test, which is also what keeps a user's -1 off the Unbounded sentinel.
        int tests = settings.Loop ? Unbounded : Math.Max(settings.Count, 1);

        // Whether any target the run was given went unmet. A target is refused alongside
        // --loop and a count above one, so this only ever answers for one test; it is carried
        // out of the loop all the same, rather than returned from inside it, so that the run
        // ends where every other run ends.
        var missedThreshold = false;

        for (var test = 0; tests == Unbounded || test < tests; test++)
        {
            // Pause between tests - before each one but the first, rather than after each one
            // but the last, so where the run ends is stated only in the loop condition above:
            // a pause waiting on the next test would have to ask whether there is one,
            // repeating that bound and testing the sentinel the other way round.
            if (test > 0)
            {
                try
                {
                    await waiter.Delay(settings.Delay, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    // User requested cancellation.
                    return ExitCode.Success;
                }
            }

            // Started here rather than once for the whole invocation, and disposed before the
            // next pause: every test gets the limit afresh, and the wait between tests is not
            // billed to either of the tests it sits between. A run cut short at the limit is
            // not a failure: the writer reports what was measured and the run carries on to the
            // next test. A limit reached before a server was chosen is the exception, ending
            // the run as one with no server available.
            using var limit = runTimeLimit.Start(settings.TimeLimit);

            try
            {
                var outcome = await writer.PerformSpeedTestAsync(console, clock, clientInfoProvider, recorder, speedTestClient, settings, cancellationToken, limit.Token);

                // Reported before --fail-on decides anything, so a run that trips both still
                // tells the user what the line fell short of, even though the exit code goes
                // to --fail-on. The test's records are flushed first, for the reason a failed
                // test's are flushed before its error: on a shared error stream, what was
                // measured reads before what it fell short of.
                FlushDiagnostics(settings);
                missedThreshold |= ReportMisses(outcome, settings);

                if (FailOnTriggered(outcome, settings)) return ExitCode.FailOnTriggered;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // User requested cancellation. Nothing is reported about the targets: a run
                // stopped part-way measured nothing to hold to them.
                return ExitCode.Success;
            }
            catch (Exception e) when (OperationalFault.Matches(e))
            {
                throw;
            }
            catch (Exception e)
            {
                // The records this test produced are flushed before the error is written, so a
                // reader of the error stream meets them in the order they explain the failure:
                // what was attempted first, what went wrong last. Unless --diagnostics-file
                // takes the records elsewhere, diagnostics and errors share the error stream,
                // so their order on it is the order they are read in.
                //
                // From a finally, because the flush must not be able to cost the user the
                // message. FlushDiagnostics absorbs the failure it is written for, but a
                // writer that throws anything else would otherwise leave the test's own
                // error unreported and replace it with a complaint about diagnostics.
                try
                {
                    FlushDiagnostics(settings);
                }
                finally
                {
                    errorOutput.WriteLine(theme, LocalIPAddressOption.NameOnError(Describe(e), settings.LocalIPAddress));
                }

                // No outcome survived the failure, so there is no figure to hold to any
                // target the run was given, and all of them are missed: a check that cannot
                // see the line is not a check that passed.
                missedThreshold |= ReportMisses(outcome: null, settings);

                if (FailOnRequested(settings)) return ExitCode.FailOnTriggered;
            }

            // Flushed per iteration so a long run reports as it goes and the buffer does
            // not grow without bound.
            FlushDiagnostics(settings);
        }

        return missedThreshold ? ExitCode.MissedTarget : ExitCode.Success;
    }

    /// <summary>
    /// Whether the <c>--file</c> target holds nothing this run would be adding to: a path that does
    /// not exist yet, one that exists and is empty, or any path in overwrite mode, where whatever
    /// was there is replaced.
    /// </summary>
    private static bool StartsEmpty(SpeedTestCommandSettings settings)
    {
        if (settings.FileModeValue == FileMode.Overwrite) return true;

        var file = new FileInfo(settings.OutputFile);
        if (!file.Exists) return true;

        // A symlink reports the length of the path it stores, not of the file that will be written,
        // so ask the file it resolves to. A link whose target has been rotated away is a new log.
        // Resolving is only safe once the path is known to exist, because it throws otherwise.
        if (file.ResolveLinkTarget(returnFinalTarget: true) is FileInfo target)
        {
            file = target;
        }

        // Nothing to read means empty, and is answered without opening the file: a named pipe or a
        // terminal reports no length and would block a read, and a log may be writable but not
        // readable.
        if (!file.Exists || file.Length == 0) return true;

        // A file holding only a byte-order mark and/or a line ending counts as empty, not as
        // content. NetPace writes no byte-order mark of its own, but the target may already carry
        // one — from a log an older NetPace started, or from any other tool that saves UTF-8 with
        // a signature — and `echo > log.csv` leaves a bare line ending; either way a reader shows
        // the file as empty. Reading one as content would suppress the
        // header on that log for good, which is the one outcome this check exists to prevent.
        // FileConsole replaces such a file rather than appending to it, so the header lands on the
        // first line; anything else, however short, is kept.
        var preamble = Encoding.UTF8.GetPreamble();
        if (file.Length > preamble.Length + 2) return false;

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(file.FullName);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A file that cannot be read is taken as content, so it is appended to and never
            // replaced.
            return false;
        }

        ReadOnlySpan<byte> content = bytes;
        if (content.StartsWith(preamble)) content = content[preamble.Length..];

        return content.IndexOfAnyExcept((byte)'\r', (byte)'\n') < 0;
    }

    /// <summary>
    /// Writes the buffered diagnostic records out. A destination that cannot be written is never
    /// raised, and is reported to the user only where there is somewhere to report it.
    /// </summary>
    /// <remarks>
    /// Diagnostics are a second stream alongside the result, so one that cannot be written must not
    /// decide the run's fate: raising here would turn a completed measurement into a non-zero exit,
    /// and from the <c>finally</c> in <see cref="ExecuteAsync"/> it would replace the very exception
    /// the records were written to explain. The unwritten records stay buffered, so a later flush
    /// still carries them.
    /// <para>
    /// Where <c>--diagnostics-file</c> named the destination, the error stream is a different place
    /// and says once which path failed, because a user who asked for a file and got none would
    /// otherwise learn that only when they went looking for it. It says so as a notice, not an
    /// error: the run succeeded, and a script scanning the error stream for errors must not read it
    /// as failed. Nor does <c>--quiet</c> silence it, since <c>--quiet</c> leaves diagnostics alone. Under <c>--diagnostics</c> alone
    /// there is nowhere to say it: the stream that would carry the message is the one that just
    /// failed. At most once per run, so a <c>--loop</c> over a destination that is gone for
    /// good does not fill the error stream with the same line.
    /// </para>
    /// </remarks>
    /// <param name="settings">The settings the run was asked for, which name the destination.</param>
    private void FlushDiagnostics(SpeedTestCommandSettings settings)
    {
        try
        {
            recorder.Flush();
        }
        catch (IOException e)
        {
            if (!_diagnosticWriteReported && !string.IsNullOrWhiteSpace(settings.DiagnosticsFile))
            {
                _diagnosticWriteReported = true;
                noticeOutput.Writer.WriteLine($"The diagnostics could not be written to {settings.DiagnosticsFile}: {e.Message}");
            }
        }
    }

    /// <summary>
    /// What to tell the user about a network condition that ended a test: the exception's own
    /// message, unless the request was abandoned at its own timeout rather than failing on its own
    /// merits.
    /// </summary>
    /// <remarks>
    /// A timeout and a cancellation arrive as the same exception type, so the two are told apart by
    /// what the cancellation carries: .NET's HTTP client reports its own
    /// <see cref="HttpClient.Timeout"/> as a cancellation with a <see cref="TimeoutException"/>
    /// inside, and <c>NetPace.Core</c>'s latency probe reports its per-probe timeout the same way.
    /// A cancellation the caller asked for never reaches here - the catch above it claims one
    /// whenever this command's own token has been cancelled.
    /// </remarks>
    private static string Describe(Exception e) =>
        e is OperationCanceledException && e.InnerException is TimeoutException
            ? TimedOutMessage
            : e.Message;

    /// <summary>
    /// Writes one line per target the run missed, and says whether there were any.
    /// </summary>
    /// <remarks>
    /// The lines go to the error stream rather than through the console: the result another program
    /// is reading must be the same text with the targets as without them, in every output format
    /// and in a <c>--file</c> target, and a user who asked for <c>--quiet</c> still wants to hear
    /// that the line fell short, which is the whole reason they set a target.
    /// </remarks>
    private bool ReportMisses(SpeedTestOutcome? outcome, SpeedTestCommandSettings settings)
    {
        IReadOnlyList<string> misses = ThresholdCheck.Misses(outcome, settings);

        foreach (string miss in misses)
        {
            noticeOutput.Writer.WriteLine(miss);
        }

        return misses.Count > 0;
    }

    /// <summary>
    /// Evaluates the <c>--fail-on</c> threshold against a single measurement (fail-fast).
    /// </summary>
    private static bool FailOnTriggered(SpeedTestOutcome outcome, SpeedTestCommandSettings settings)
    {
        if (settings.FailOn == FailOn.None) return false;

        foreach (var test in new[] { outcome.Download, outcome.Upload }.OfType<SpeedTestResult>())
        {
            if (settings.FailOn == FailOn.Total && test.IsAllFailed()) return true;
            if (settings.FailOn == FailOn.Partial && test.HasFailures()) return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the consumer opted in to failure exit codes at all.
    /// </summary>
    /// <remarks>
    /// Used where a measurement threw rather than completing. <c>Partial</c> is the stricter
    /// threshold, so it must fire wherever <c>Total</c> does - a run that produced nothing cannot
    /// be more acceptable to a pristine-run check than one that produced an all-failed result.
    /// </remarks>
    private static bool FailOnRequested(SpeedTestCommandSettings settings) =>
        settings.FailOn != FailOn.None;
}
