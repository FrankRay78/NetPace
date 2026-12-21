using NetPace.Console.Diagnostics;
using NetPace.Core;

namespace NetPace.Console.Tests;

/// <summary>
/// The scope that brackets one test in the diagnostic log. Its summary must total exactly the
/// request records written above it - a summary that disagrees with the lines a reader can see
/// makes the whole log untrustworthy for triage, which is its only job.
/// </summary>
public sealed class DiagnosticTestScopeTests
{
    [Fact]
    public void For_WhenNothingIsBeingRecorded_ReturnsNoScope()
    {
        // Given the recorder in play when --diagnostics was not passed.
        // When a scope is asked for.
        var scope = DiagnosticTestScope.For(NullDiagnosticRecorder.Instance, "download", TestContext.Current.CancellationToken);

        // Then there is none, so the provider is handed no reporter and skips building records
        // nobody will read.
        Assert.Null(scope);
    }

    [Fact]
    public void For_WithABlankTestName_ThrowsWhetherOrNotDiagnosticsAreOn()
    {
        // Given a blank test name - a programmer error either way.
        // When a scope is asked for, with recording off and then on.
        // Then it is rejected both times: a guard that only fires under --diagnostics turns a
        // mistake into a crash that only one code path ever sees.
        Assert.Throws<ArgumentException>(() => DiagnosticTestScope.For(NullDiagnosticRecorder.Instance, " ", TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(() => DiagnosticTestScope.For(new RecordingRecorder(), " ", TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Dispose_CalledTwice_RecordsOneSummary()
    {
        // Given a scope over a recorder that remembers what it was told.
        var recorder = new RecordingRecorder();
        var scope = DiagnosticTestScope.For(recorder, "download", TestContext.Current.CancellationToken)!;

        // When it is disposed twice, as a nested using and an explicit call both would.
        scope.Dispose();
        scope.Dispose();

        // Then one summary was written, not two - two would double every count a reader adds up.
        Assert.Equal(1, recorder.Events.Count(e => e == "test.end"));
    }

    [Fact]
    public void Report_AfterTheSummaryIsWritten_IsNotRecordedAndDoesNotMoveTheCounts()
    {
        // Given a scope that has already closed, as the screening scope has by the time a candidate
        // abandoned at the ceiling finishes.
        var recorder = new RecordingRecorder();
        var scope = DiagnosticTestScope.For(recorder, "screening", TestContext.Current.CancellationToken)!;

        scope.Report(Diagnostic(1, RequestOutcome.Succeeded));
        scope.Dispose();

        var eventsAtClose = recorder.Events.Count;

        // When a late report arrives.
        scope.Report(Diagnostic(2, RequestOutcome.Cancelled));

        // Then nothing is written for it. Its line would otherwise sit below the test.end that was
        // supposed to total it, and the summary would be a false account of the records above it.
        Assert.Equal(eventsAtClose, recorder.Events.Count);
        Assert.Equal("requests=1 succeeded=1 failed=0 cancelled=0", recorder.Summary);
    }

    [Fact]
    public void Dispose_SummarisesExactlyTheRecordsItAccepted()
    {
        // Given one request of each outcome, each of which moved some data: a request the server
        // cut off, and one dropped at the byte budget, both delivered what they delivered.
        var recorder = new RecordingRecorder();

        using (var scope = DiagnosticTestScope.For(recorder, "download", TestContext.Current.CancellationToken)!)
        {
            scope.Report(Diagnostic(1, RequestOutcome.Succeeded, bytes: 500));
            scope.Report(Diagnostic(2, RequestOutcome.Failed, bytes: 120));
            scope.Report(Diagnostic(3, RequestOutcome.Cancelled, bytes: 40));
        }

        // Then the summary counts each one once, and totals the bytes of all three - the counts
        // are derived from the records, so they cannot disagree with them, and the total is the
        // one the measurement itself reports.
        Assert.Equal("requests=3 succeeded=1 failed=1 cancelled=1", recorder.Summary);
        Assert.Equal(660, recorder.SummaryBytes);
    }

    [Theory]
    [InlineData("download")]
    [InlineData("upload")]
    public void Report_ALatencyProbeDuringATransfer_RecordsItAsAProbeAndLeavesItOutOfTheSummary(string test)
    {
        // Given a transfer test that reports one of its own requests and one latency probe.
        var recorder = new RecordingRecorder();

        using (var scope = DiagnosticTestScope.For(recorder, test, TestContext.Current.CancellationToken)!)
        {
            scope.Report(Diagnostic(1, RequestOutcome.Succeeded, bytes: 500));
            scope.Report(Diagnostic(1, RequestOutcome.Succeeded, bytes: 9, kind: RequestKind.LatencyProbe));
        }

        // Then the probe gets a record of its own, and the summary totals only the transfer's own
        // request - which is what keeps that summary reconciling with the request lines above it.
        Assert.Contains("probe", recorder.Events);
        Assert.Equal("requests=1 succeeded=1 failed=0 cancelled=0", recorder.Summary);
        Assert.Equal(500, recorder.SummaryBytes);
    }

    [Theory]
    [InlineData("download")]
    [InlineData("upload")]
    public void Report_ALatencyProbeStoppedByTheCaller_NamesTheRunTimeLimitAsItsReason(string test)
    {
        // SCENARIO: A loaded-latency probe stopped at the limit names the limit

        // Given a transfer test whose outstanding latency probe was abandoned by the caller's
        // stop, which for a NetPace run is what the time limit asks for.
        var recorder = new RecordingRecorder();

        using (var scope = DiagnosticTestScope.For(recorder, test, TestContext.Current.CancellationToken)!)
        {
            scope.Report(Diagnostic(1, RequestOutcome.Cancelled, kind: RequestKind.LatencyProbe, reason: RequestDiagnostic.StoppedByCaller));
        }

        // Then that probe's own line names the limit rather than the library's generic stop, so a
        // triager reading a cut-short run is told what cut the probe short.
        var probe = recorder.Records.Single(record => record.Event == "probe");
        Assert.Equal("run time limit reached", probe.Fields.Single(field => field.Key == "reason").Value);
    }

    [Fact]
    public void Report_AnUploadEndpointProbe_CountsItAsAnOrdinaryRequest()
    {
        // Given an upload that resolves its endpoint with a probe before measuring.
        var recorder = new RecordingRecorder();

        using (var scope = DiagnosticTestScope.For(recorder, "upload", TestContext.Current.CancellationToken)!)
        {
            scope.Report(Diagnostic(1, RequestOutcome.Succeeded, kind: RequestKind.EndpointProbe));
        }

        // Then it stays an ordinary request line and is counted - only latency probes are set apart.
        Assert.Contains("request", recorder.Events);
        Assert.DoesNotContain("probe", recorder.Events);
        Assert.Equal("requests=1 succeeded=1 failed=0 cancelled=0", recorder.Summary);
    }

    [Theory]
    [InlineData("latency")]
    [InlineData("screening")]
    public void Report_ALatencyProbeWhereTheProbesAreTheMeasurement_CountsItAsAnOrdinaryRequest(string test)
    {
        // Given a test whose probes are the measurement rather than something done alongside it.
        var recorder = new RecordingRecorder();

        using (var scope = DiagnosticTestScope.For(recorder, test, TestContext.Current.CancellationToken)!)
        {
            scope.Report(Diagnostic(1, RequestOutcome.Succeeded, bytes: 9, kind: RequestKind.LatencyProbe));
        }

        // Then it stays an ordinary request line and is counted.
        Assert.Contains("request", recorder.Events);
        Assert.DoesNotContain("probe", recorder.Events);
        Assert.Equal("requests=1 succeeded=1 failed=0 cancelled=0", recorder.Summary);
    }

    private static RequestDiagnostic Diagnostic(int sequence, RequestOutcome outcome, long bytes = 0, RequestKind kind = RequestKind.Transfer, string? reason = null) =>
        new()
        {
            StartedAt = new DateTime(1980, 1, 1, 10, 5, 0),
            Kind = kind,
            Sequence = sequence,
            Url = "http://example.com/",
            Outcome = outcome,
            BytesProcessed = bytes,
            ElapsedMilliseconds = 10,
            FailureReason = reason
        };

    /// <summary>
    /// A recorder that keeps what it was handed, so a test can assert on the records rather than
    /// on formatted text.
    /// </summary>
    private sealed class RecordingRecorder : IDiagnosticRecorder
    {
        public List<string> Events { get; } = [];

        public List<(string Event, (string Key, string? Value)[] Fields)> Records { get; } = [];

        public string? Summary { get; private set; }

        public long SummaryBytes { get; private set; }

        public bool IsEnabled => true;

        public void Record(string eventName, params (string Key, string? Value)[] fields)
        {
            Events.Add(eventName);
            Records.Add((eventName, fields));

            if (eventName != "test.end")
            {
                return;
            }

            string Field(string key) => fields.Single(f => f.Key == key).Value!;

            Summary = $"requests={Field("requests")} succeeded={Field("succeeded")} failed={Field("failed")} cancelled={Field("cancelled")}";
            SummaryBytes = long.Parse(Field("bytes"));
        }

        public void RecordAt(DateTime timestamp, string eventName, params (string Key, string? Value)[] fields) =>
            Record(eventName, fields);

        public void Flush()
        {
        }
    }
}
