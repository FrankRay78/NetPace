using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using NetPace.Core.Clients.Ookla;
using RichardSzalay.MockHttp;
using Shouldly;

namespace NetPace.Core.Tests;

public sealed partial class OoklaSpeedtestTests
{
    /// <summary>
    /// Per-request diagnostics: the detail a triager needs about how a run went, reported on its own
    /// channel so a consumer that renders no progress display still receives it.
    /// </summary>
    /// <remarks>
    /// Every request gets a record, including the latency probes made while choosing a server and the
    /// probe that resolves where uploads go. A request that failed carries the cause attributable to
    /// that request - the information the provider previously reduced to a failure count and threw away.
    /// </remarks>
    public sealed class Diagnostics
    {
        private const string TestServerUrl = "http://example.com/";

        [Fact]
        public async Task GetDownloadSpeedAsync_WhenEveryRequestSucceeds_ReportsOneDiagnosticPerRequest()
        {
            // Given a server that answers every download with a fixed payload.
            using var mockHttp = new MockHttpMessageHandler();
            mockHttp.When("*").Respond(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(new byte[2048])
            });

            var settings = new OoklaSpeedtestSettings
            {
                LatencyTest = new() { LoadedLatencyEnabled = false },
                DownloadSizes = [100],
                DownloadSizeIterations = 4,
                DownloadTest = new()
                {
                    DownloadParallelTasks = 2
                }
            };
            var speedtest = new OoklaSpeedtest(settings, mockHttp.ToHttpClient());
            var server = new Server { Url = TestServerUrl, Sponsor = "Test", Location = "Test" };

            var diagnostics = new List<RequestDiagnostic>();

            // When the download test runs with a diagnostic reporter.
            var result = await speedtest.GetDownloadSpeedAsync(server, null, Collect(diagnostics), TestContext.Current.CancellationToken);

            // Then every request is accounted for individually, and the records agree with the counts.
            diagnostics.Count.ShouldBe(4);
            diagnostics.Count(d => d.Outcome == RequestOutcome.Succeeded).ShouldBe(result.RequestsSucceeded);
            diagnostics.Select(d => d.Sequence).OrderBy(sequence => sequence).ShouldBe([1, 2, 3, 4]);
            diagnostics.ShouldAllBe(d => d.Url.StartsWith(TestServerUrl));
            diagnostics.ShouldAllBe(d => d.BytesProcessed == 2048);
            diagnostics.ShouldAllBe(d => d.FailureReason == null);
        }

        [Fact]
        public async Task GetDownloadSpeedAsync_WhenEveryRequestFails_ReportsTheCauseAgainstEachRequest()
        {
            // Given a server whose every download fails with a nested transport fault.
            using var mockHttp = new MockHttpMessageHandler();
            mockHttp.When("*").Throw(new HttpRequestException(
                "The SSL connection could not be established.",
                new InvalidOperationException("Authentication failed because the remote party sent a TLS alert.")));

            var settings = new OoklaSpeedtestSettings
            {
                LatencyTest = new() { LoadedLatencyEnabled = false },
                DownloadSizes = [100],
                DownloadSizeIterations = 2,
                DownloadTest = new()
                {
                    DownloadParallelTasks = 1
                }
            };
            var speedtest = new OoklaSpeedtest(settings, mockHttp.ToHttpClient());
            var server = new Server { Url = TestServerUrl, Sponsor = "Test", Location = "Test" };

            var diagnostics = new List<RequestDiagnostic>();

            // When the download test runs.
            var result = await speedtest.GetDownloadSpeedAsync(server, null, Collect(diagnostics), TestContext.Current.CancellationToken);

            // Then each failed request names its own cause, down the whole exception chain.
            diagnostics.Count.ShouldBe(2);
            diagnostics.Count(d => d.Outcome == RequestOutcome.Failed).ShouldBe(result.RequestsFailed);
            diagnostics.ShouldAllBe(d => d.Outcome == RequestOutcome.Failed);
            diagnostics.ShouldAllBe(d => d.BytesProcessed == 0);
            diagnostics.ShouldAllBe(d => d.FailureType == "HttpRequestException");
            diagnostics.ShouldAllBe(d => d.FailureReason!.Contains("The SSL connection could not be established."));
            diagnostics.ShouldAllBe(d => d.FailureReason!.Contains("Authentication failed because the remote party sent a TLS alert."));
            diagnostics.ShouldAllBe(d => d.FailureReason!.Contains(" <- "));
        }

        [Fact]
        public async Task GetUploadSpeedAsync_WithDiagnostics_RecordsTheEndpointProbeAndEveryUpload()
        {
            // Given a server that accepts the probe and every upload.
            using var mockHttp = new MockHttpMessageHandler();
            mockHttp.When("*").Respond(_ => new HttpResponseMessage(HttpStatusCode.OK));

            var settings = new OoklaSpeedtestSettings
            {
                LatencyTest = new() { LoadedLatencyEnabled = false },
                UploadTest = new()
                {
                    UploadIncrements = 1,
                    UploadSizeIterations = 2,
                    UploadParallelTasks = 1
                }
            };
            var speedtest = new OoklaSpeedtest(settings, mockHttp.ToHttpClient());
            var server = new Server { Url = TestServerUrl, Sponsor = "Test", Location = "Test" };

            var diagnostics = new List<RequestDiagnostic>();

            // When the upload test runs.
            await speedtest.GetUploadSpeedAsync(server, null, Collect(diagnostics), TestContext.Current.CancellationToken);

            // Then the request that resolved where uploads go is recorded alongside the uploads, and is
            // numbered first because it ran first.
            diagnostics.Count.ShouldBe(3);
            diagnostics.Select(d => d.Sequence).OrderBy(sequence => sequence).ShouldBe([1, 2, 3]);
            diagnostics.ShouldAllBe(d => d.Outcome == RequestOutcome.Succeeded);
            diagnostics.Single(d => d.Sequence == 1).BytesProcessed.ShouldBe(0);

            // And it is reported as the endpoint probe rather than as a transfer or a latency probe:
            // a diagnostic log counts a test's own requests by kind, so mislabelling this one would
            // put the upload summary out by one.
            diagnostics.Single(d => d.Sequence == 1).Kind.ShouldBe(RequestKind.EndpointProbe);
            diagnostics.Where(d => d.Sequence != 1).ShouldAllBe(d => d.Kind == RequestKind.Transfer);
        }

        [Fact]
        public async Task GetServerLatencyAsync_WithDiagnostics_ReportsOneDiagnosticPerProbe()
        {
            // Given a server answering the latency probe correctly.
            using var mockHttp = new MockHttpMessageHandler();
            mockHttp.When("*").Respond("text/plain", "test=test");

            var settings = new OoklaSpeedtestSettings
            {
                LatencyTest = new()
                {
                    LatencyTestIterations = 3,
                    LatencyTestIntervalMilliseconds = 0
                }
            };
            var speedtest = new OoklaSpeedtest(settings, mockHttp.ToHttpClient());
            var server = new Server { Url = TestServerUrl, Sponsor = "Test", Location = "Test" };

            var diagnostics = new List<RequestDiagnostic>();

            // When latency is measured.
            await speedtest.GetServerLatencyAsync(server, null, Collect(diagnostics), TestContext.Current.CancellationToken);

            // Then each probe is recorded individually, against the latency endpoint.
            diagnostics.Count.ShouldBe(3);
            diagnostics.Select(d => d.Sequence).ShouldBe([1, 2, 3]);
            diagnostics.ShouldAllBe(d => d.Outcome == RequestOutcome.Succeeded);
            diagnostics.ShouldAllBe(d => d.Url == TestServerUrl + "latency.txt");

            // And each is reported as a latency probe - which here is the measurement itself, not
            // something done alongside one.
            diagnostics.ShouldAllBe(d => d.Kind == RequestKind.LatencyProbe);
        }

        [Fact]
        public async Task GetServerLatencyAsync_WhenTheProbeFails_ReportsTheCauseBeforeSurfacingIt()
        {
            // Given a server that cannot be reached.
            using var mockHttp = new MockHttpMessageHandler();
            mockHttp.When("*").Throw(new HttpRequestException("Name or service not known"));

            var speedtest = new OoklaSpeedtest(new OoklaSpeedtestSettings(), mockHttp.ToHttpClient());
            var server = new Server { Url = TestServerUrl, Sponsor = "Test", Location = "Test" };

            var diagnostics = new List<RequestDiagnostic>();

            // When latency is measured, the failure still surfaces to the caller.
            await Should.ThrowAsync<HttpRequestException>(
                () => speedtest.GetServerLatencyAsync(server, null, Collect(diagnostics)));

            // Then the request that caused it was recorded first, so a diagnostic log names the cause.
            diagnostics.ShouldNotBeEmpty();
            diagnostics[0].Outcome.ShouldBe(RequestOutcome.Failed);
            diagnostics[0].FailureReason.ShouldBe("Name or service not known");
            diagnostics[0].FailureType.ShouldBe("HttpRequestException");
        }

        [Fact]
        public async Task GetFastestServerByLatencyAsync_WithDiagnostics_ReportsEveryScreeningRequest()
        {
            // Given two candidates, both answering the screening probe.
            using var mockHttp = new MockHttpMessageHandler();
            mockHttp.When("*").Respond("text/plain", "test=test");

            var settings = new OoklaSpeedtestSettings
            {
                ServerScreening = new()
                {
                    ScreeningRequestCount = 2,
                    ServerTimeoutMilliseconds = 30000
                }
            };
            var speedtest = new OoklaSpeedtest(settings, mockHttp.ToHttpClient());
            IServer[] servers =
            [
                new Server { Url = "http://one.example.com/", Sponsor = "One", Location = "One" },
                new Server { Url = "http://two.example.com/", Sponsor = "Two", Location = "Two" }
            ];

            var diagnostics = new List<RequestDiagnostic>();

            // When the candidates are screened.
            await speedtest.GetFastestServerByLatencyAsync(servers, null, Collect(diagnostics), TestContext.Current.CancellationToken);

            // Then every screening request is recorded, for every candidate - a failed selection would
            // otherwise carry no cause at all.
            diagnostics.Count.ShouldBe(4);
            diagnostics.Count(d => d.Url.StartsWith("http://one.example.com/")).ShouldBe(2);
            diagnostics.Count(d => d.Url.StartsWith("http://two.example.com/")).ShouldBe(2);
            diagnostics.ShouldAllBe(d => d.Outcome == RequestOutcome.Succeeded);
        }

        [Fact]
        public async Task GetDownloadSpeedAsync_WithAnInjectedClock_StampsWhenEachRequestStarted()
        {
            // Given a clock that starts at a known instant and moves on a second per request answered.
            var clock = new ControlledTimeProvider(new DateTimeOffset(1980, 1, 1, 10, 5, 0, TimeSpan.Zero));

            using var mockHttp = new MockHttpMessageHandler();
            mockHttp.When("*").Respond(_ =>
            {
                clock.Advance(TimeSpan.FromSeconds(1));
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(new byte[16])
                };
            });

            var settings = new OoklaSpeedtestSettings
            {
                LatencyTest = new() { LoadedLatencyEnabled = false },
                DownloadSizes = [100],
                DownloadSizeIterations = 2,
                DownloadTest = new()
                {
                    DownloadParallelTasks = 1
                }
            };
            var speedtest = new OoklaSpeedtest(settings, mockHttp.ToHttpClient(), timeProviderOverride: clock);
            var server = new Server { Url = TestServerUrl, Sponsor = "Test", Location = "Test" };

            var diagnostics = new List<RequestDiagnostic>();

            // When the download test runs.
            await speedtest.GetDownloadSpeedAsync(server, null, Collect(diagnostics), TestContext.Current.CancellationToken);

            // Then the stamps come from the injected clock, not from the wall clock.
            diagnostics.Select(d => d.StartedAt).ShouldBe(
            [
                new DateTime(1980, 1, 1, 10, 5, 0),
                new DateTime(1980, 1, 1, 10, 5, 1)
            ]);
        }

        [Fact]
        public async Task GetDownloadSpeedAsync_WhenTheByteBudgetCutsRequestsOff_RecordsThemAsCancelled()
        {
            // Given a byte budget one request's payload is enough to exhaust, and more requests queued
            // behind it than the budget allows. Only the first request answers; the rest never do, so
            // they are still in flight when it trips the cap and only the cap's cancellation ends them.
            // Every request gets its own permit so none is queued: with a queue, a freed permit lets a
            // waiter start before the cancellation reaches it, and the cancelled count moves.
            var settings = new OoklaSpeedtestSettings
            {
                LatencyTest = new() { LoadedLatencyEnabled = false },
                DownloadSizes = [100],
                DownloadSizeIterations = 8,
                DownloadTest = new()
                {
                    DownloadParallelTasks = 8,
                    DownloadSizeMb = 1
                }
            };

            // Derived from the settings rather than restated, so raising the iteration count moves the
            // barrier below with it. It still assumes one request per size per iteration, which is what
            // the download path issues today.
            var expectedRequests = settings.DownloadSizes.Length * settings.DownloadSizeIterations;

            // The barrier's other premise, stated in the Given above: it waits for every request at
            // once, so a parallelism ceiling that queued any of them would leave it waiting for an
            // arrival that cannot happen. Asserted rather than assumed, so lowering the ceiling fails
            // here by name instead of deadlocking into the HangGuard timeout below.
            settings.DownloadTest.DownloadParallelTasks.ShouldBeGreaterThanOrEqualTo(expectedRequests);

            // The answering request is held at a barrier until every request has reached the handler, so
            // the answer that trips the cap cannot land while the remaining requests are still being
            // started. One cut off before it starts is correctly reported as nothing at all, so without
            // the barrier the totals below see fewer records than requests.
            // GH#379 - `await Task.Yield()` here did not hold that order: it guarantees exactly one
            // reschedule, which orders nothing against the other requests, so under load the first
            // request answered mid-enumeration.
            var arrived = 0;

            // RunContinuationsAsynchronously so releasing the barrier does not run the first request's
            // completion - and with it the cap's cancellation - inline on the last request's stack,
            // while that request is still inside the handler.
            var allArrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var mockHttp = new MockHttpMessageHandler();
            mockHttp.When("*").Respond(async () =>
            {
                var arrivalOrder = Interlocked.Increment(ref arrived);

                if (arrivalOrder == expectedRequests)
                {
                    allArrived.SetResult();
                }

                if (arrivalOrder > 1)
                {
                    return await new TaskCompletionSource<HttpResponseMessage>().Task;
                }

                await allArrived.Task;

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(new byte[1024 * 1024])
                };
            });

            var speedtest = new OoklaSpeedtest(settings, mockHttp.ToHttpClient());
            var server = new Server { Url = TestServerUrl, Sponsor = "Test", Location = "Test" };

            var diagnostics = new List<RequestDiagnostic>();

            // When the download test runs under the budget.
            var result = await speedtest.GetDownloadSpeedAsync(server, null, Collect(diagnostics), TestContext.Current.CancellationToken).WaitAsync(HangGuard, TestContext.Current.CancellationToken);

            // Then the records still agree with the counts the result reports, and a request excluded by
            // the budget is accounted for as cancelled rather than silently dropped or counted a failure.
            // The counts below stay literal deliberately: expressed against expectedRequests they would
            // move with a wrong derivation and pass against it.
            diagnostics.Count(d => d.Outcome == RequestOutcome.Succeeded).ShouldBe(result.RequestsSucceeded);
            diagnostics.Count(d => d.Outcome == RequestOutcome.Failed).ShouldBe(result.RequestsFailed);
            diagnostics.Count.ShouldBe(8);
            diagnostics.Count(d => d.Outcome == RequestOutcome.Succeeded).ShouldBe(1);
            diagnostics.Count(d => d.Outcome == RequestOutcome.Cancelled).ShouldBe(7);
            diagnostics.Where(d => d.Outcome == RequestOutcome.Cancelled)
                .ShouldAllBe(d => d.FailureReason == "byte budget reached");
        }

        [Fact]
        public async Task GetDownloadSpeedAsync_WithoutADiagnosticReporter_StillMeasures()
        {
            // Given a working server and no diagnostic reporter.
            using var mockHttp = new MockHttpMessageHandler();
            mockHttp.When("*").Respond(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(new byte[512])
            });

            var settings = new OoklaSpeedtestSettings
            {
                LatencyTest = new() { LoadedLatencyEnabled = false },
                DownloadSizes = [100],
                DownloadSizeIterations = 2,
                DownloadTest = new()
                {
                    DownloadParallelTasks = 1
                }
            };
            var speedtest = new OoklaSpeedtest(settings, mockHttp.ToHttpClient());
            var server = new Server { Url = TestServerUrl, Sponsor = "Test", Location = "Test" };

            // When the download test runs with both reporters absent.
            var result = await speedtest.GetDownloadSpeedAsync(server, null, null, TestContext.Current.CancellationToken);

            // Then the measurement is unaffected.
            result.RequestsSucceeded.ShouldBe(2);
            result.BytesProcessed.ShouldBe(1024);
        }

        [Fact]
        public async Task GetFastestServerByLatencyAsync_WhenACandidateIsUnreachable_RecordsItAsFailedWithTheCause()
        {
            // Given a candidate whose transport refuses the connection.
            using var mockHttp = new MockHttpMessageHandler();
            mockHttp.When("*").Throw(new HttpRequestException("Connection refused"));

            var settings = new OoklaSpeedtestSettings
            {
                ServerScreening = new()
                {
                    ScreeningRequestCount = 1,
                    ServerTimeoutMilliseconds = 30000
                }
            };
            var speedtest = new OoklaSpeedtest(settings, mockHttp.ToHttpClient());
            IServer[] servers = [new Server { Url = "http://one.example.com/", Sponsor = "One", Location = "One" }];

            var diagnostics = new List<RequestDiagnostic>();

            // When screening runs and finds nothing reachable.
            var noServers = await Should.ThrowAsync<NoServersAvailableException>(() => speedtest.GetFastestServerByLatencyAsync(servers, null, Collect(diagnostics)));
            noServers.Message.ShouldBe("No servers available");

            // Then the candidate is recorded as failed, carrying the cause and the exception type: a
            // verdict on the server, not an abandonment. (How that renders on the wire is the console's
            // business and is pinned by its snapshot, not here.)
            var record = diagnostics.ShouldHaveSingleItem();
            record.Outcome.ShouldBe(RequestOutcome.Failed);
            record.FailureReason.ShouldNotBeNull().ShouldContain("Connection refused");
            record.FailureType.ShouldBe(nameof(HttpRequestException));
        }

        [Fact]
        public async Task GetFastestServerByLatencyAsync_WhenTheCallerCancels_DoesNotBlameTheScreeningCeiling()
        {
            // Given a caller who cancels, against a ceiling nowhere near expiring.
            using var cancellation = new CancellationTokenSource();

            using var mockHttp = new MockHttpMessageHandler();
            mockHttp.When("*").Respond(async () =>
            {
                cancellation.Cancel();
                await Task.Delay(50, CancellationToken.None);
                cancellation.Token.ThrowIfCancellationRequested();
                return new HttpResponseMessage(HttpStatusCode.OK);
            });

            var settings = new OoklaSpeedtestSettings
            {
                ServerScreening = new()
                {
                    ScreeningRequestCount = 1,
                    ServerTimeoutMilliseconds = 30000
                }
            };
            var speedtest = new OoklaSpeedtest(settings, mockHttp.ToHttpClient());
            IServer[] servers = [new Server { Url = "http://one.example.com/", Sponsor = "One", Location = "One" }];

            var diagnostics = new List<RequestDiagnostic>();
            var recorded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var collect = Collect(diagnostics);
            var reporter = new SynchronousProgress<RequestDiagnostic>(diagnostic =>
            {
                collect.Report(diagnostic);
                recorded.TrySetResult();
            });

            // When the pass is cancelled mid-screening.
            await Should.ThrowAsync<OperationCanceledException>(
                () => speedtest.GetFastestServerByLatencyAsync(servers, null, reporter, cancellation.Token));

            // The pass does not wait for an abandoned candidate, so its record can arrive after the
            // call has thrown.
            await recorded.Task.WaitAsync(HangGuard, TestContext.Current.CancellationToken);

            // Then the record blames the caller by name. Asserting only that it does NOT say "ceiling"
            // would pass on an empty list, and would still pass if the caller branch were reverted -
            // the ceiling token is linked to the caller's, so it reads as cancelled either way.
            var record = diagnostics.ShouldHaveSingleItem();
            record.Outcome.ShouldBe(RequestOutcome.Cancelled);
            record.FailureReason.ShouldBe("cancelled by caller");
        }

        [Fact]
        public async Task GetUploadSpeedAsync_WhenTheEndpointProbeIsRejected_RecordsItAsFailed()
        {
            // Given a server that rejects the zero-byte endpoint probe but accepts uploads.
            using var mockHttp = new MockHttpMessageHandler();
            var probeRejected = false;

            mockHttp.When("*").Respond(_ =>
            {
                if (!probeRejected)
                {
                    probeRejected = true;
                    return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                }

                return new HttpResponseMessage(HttpStatusCode.OK);
            });

            var settings = new OoklaSpeedtestSettings
            {
                LatencyTest = new() { LoadedLatencyEnabled = false },
                UploadTest = new()
                {
                    UploadIncrements = 1,
                    UploadSizeIterations = 1,
                    UploadParallelTasks = 1
                }
            };
            var speedtest = new OoklaSpeedtest(settings, mockHttp.ToHttpClient());
            var server = new Server { Url = TestServerUrl, Sponsor = "Test", Location = "Test" };

            var diagnostics = new List<RequestDiagnostic>();

            // When the upload test runs.
            await speedtest.GetUploadSpeedAsync(server, null, Collect(diagnostics), TestContext.Current.CancellationToken);

            // Then the probe is not recorded as a success. PostAsync does not throw on a non-success
            // status, so without this the one request that can silently misdirect every upload after it
            // is the one record that always reads ok.
            var probe = diagnostics.OrderBy(d => d.Sequence).First();
            probe.Outcome.ShouldBe(RequestOutcome.Failed);
            probe.FailureReason.ShouldNotBeNull().ShouldContain("503");
        }

        [Fact]
        public async Task GetFastestServerByLatencyAsync_WhenTheCeilingExpires_BlamesTheCeiling()
        {
            // Given a candidate slower than the pass is willing to wait for.
            using var mockHttp = new MockHttpMessageHandler();
            mockHttp.When("*").Respond(async () =>
            {
                await Task.Delay(5000, CancellationToken.None);
                return new HttpResponseMessage(HttpStatusCode.OK);
            });

            var settings = new OoklaSpeedtestSettings
            {
                ServerScreening = new()
                {
                    ScreeningRequestCount = 1,
                    ServerTimeoutMilliseconds = 100
                }
            };
            var speedtest = new OoklaSpeedtest(settings, mockHttp.ToHttpClient());
            IServer[] servers = [new Server { Url = "http://slow.example.com/", Sponsor = "Slow", Location = "Slow" }];

            var diagnostics = new List<RequestDiagnostic>();

            // When the ceiling expires before the candidate answers.
            await Should.ThrowAsync<Exception>(() => speedtest.GetFastestServerByLatencyAsync(servers, null, Collect(diagnostics)));

            // Then the record blames the ceiling by name. Nothing else asserts this branch, so without it
            // a regression here ships green while the test for the caller branch stays happy - and
            // asserting over every record would pass on an empty list.
            var record = diagnostics.ShouldHaveSingleItem();
            record.Outcome.ShouldBe(RequestOutcome.Cancelled);
            record.FailureReason.ShouldBe("screening ceiling reached");
        }

        [Fact]
        public async Task GetFastestServerByLatencyAsync_WhenACandidateIsNotASpeedTestServer_RecordsWhatAnsweredInstead()
        {
            // Given a candidate that answers, but with a body no speed test server would send.
            const string wrongBody = "<html>hello</html>";
            using var mockHttp = new MockHttpMessageHandler();
            mockHttp.When("*").Respond("text/plain", wrongBody);

            var settings = new OoklaSpeedtestSettings
            {
                ServerScreening = new()
                {
                    ScreeningRequestCount = 2,
                    ServerTimeoutMilliseconds = 30000
                }
            };
            var speedtest = new OoklaSpeedtest(settings, mockHttp.ToHttpClient());
            IServer[] servers = [new Server { Url = "http://one.example.com/", Sponsor = "One", Location = "One" }];

            var diagnostics = new List<RequestDiagnostic>();

            // When the candidate is screened. It ranks out, and with no other candidate the selection
            // has nothing to return.
            await Should.ThrowAsync<Exception>(
                () => speedtest.GetFastestServerByLatencyAsync(servers, null, Collect(diagnostics)));

            // Then the log separates "something is listening, but it is not a speed test server" from
            // "nothing answered" - the question --diagnostics exists to settle. The candidate ranks out
            // on the first wrong answer, so it is asked once rather than twice.
            var record = diagnostics.ShouldHaveSingleItem();
            record.Outcome.ShouldBe(RequestOutcome.Failed);
            record.FailureReason.ShouldBe("not a speed test server");
            record.FailureType.ShouldBeNull();
            record.BytesProcessed.ShouldBe(wrongBody.Length);
        }

        [Fact]
        public async Task GetServerLatencyAsync_WhenTheServerIsNotASpeedTestServer_RecordsTheRejectionBeforeSurfacingIt()
        {
            // Given a server that answers the latency probe with the wrong body.
            const string wrongBody = "<html>hello</html>";
            using var mockHttp = new MockHttpMessageHandler();
            mockHttp.When("*").Respond("text/plain", wrongBody);

            var speedtest = new OoklaSpeedtest(new OoklaSpeedtestSettings(), mockHttp.ToHttpClient());
            var server = new Server { Url = TestServerUrl, Sponsor = "Test", Location = "Test" };

            var diagnostics = new List<RequestDiagnostic>();

            // When latency is measured, the rejection still surfaces to the caller.
            await Should.ThrowAsync<InvalidOperationException>(
                () => speedtest.GetServerLatencyAsync(server, null, Collect(diagnostics)));

            // Then the request that caused it was recorded first, naming the rejection and the bytes
            // that did arrive - reporting zero here would read as "nothing came back".
            var record = diagnostics.ShouldHaveSingleItem();
            record.Outcome.ShouldBe(RequestOutcome.Failed);
            record.FailureType.ShouldBe("InvalidOperationException");
            record.FailureReason.ShouldBe("Server returned incorrect test string for latency.txt");
            record.BytesProcessed.ShouldBe(wrongBody.Length);
        }

        [Fact]
        public async Task GetFastestServerByLatencyAsync_WithDiagnostics_NumbersEveryScreeningRequestDistinctly()
        {
            // Given two candidates, both answering, screened under one diagnostic scope.
            using var mockHttp = new MockHttpMessageHandler();
            mockHttp.When("*").Respond("text/plain", "test=test");

            var settings = new OoklaSpeedtestSettings
            {
                ServerScreening = new()
                {
                    ScreeningRequestCount = 2,
                    ServerTimeoutMilliseconds = 30000
                }
            };
            var speedtest = new OoklaSpeedtest(settings, mockHttp.ToHttpClient());
            IServer[] servers =
            [
                new Server { Url = "http://one.example.com/", Sponsor = "One", Location = "One" },
                new Server { Url = "http://two.example.com/", Sponsor = "Two", Location = "Two" }
            ];

            var diagnostics = new List<RequestDiagnostic>();

            // When the candidates are screened.
            await speedtest.GetFastestServerByLatencyAsync(servers, null, Collect(diagnostics), TestContext.Current.CancellationToken);

            // Then no two requests of the pass share a sequence number. Numbering each candidate from
            // one would give four records the sequences 1, 1, 2, 2, leaving the url the only thing
            // telling them apart - and two feed entries can share a url.
            diagnostics.Count.ShouldBe(4);
            diagnostics.Select(d => d.Sequence).OrderBy(sequence => sequence).ShouldBe([1, 2, 3, 4]);
        }

        [Fact]
        public async Task GetUploadSpeedAsync_WhenTheEndpointRedirectsTwice_NumbersEveryProbeHopAndUpload()
        {
            // Given a server that redirects the upload endpoint twice before accepting.
            const string firstUrl = "http://example.com/speedtest/upload.php";
            const string secondUrl = "http://second.example.com/speedtest/upload.php";
            const string finalUrl = "http://final.example.com/speedtest/upload.php";

            using var mockHttp = new MockHttpMessageHandler();
            mockHttp.When(HttpMethod.Post, firstUrl).Respond(_ => new HttpResponseMessage(HttpStatusCode.TemporaryRedirect)
            {
                Headers = { Location = new Uri(secondUrl) }
            });
            mockHttp.When(HttpMethod.Post, secondUrl).Respond(_ => new HttpResponseMessage(HttpStatusCode.TemporaryRedirect)
            {
                Headers = { Location = new Uri(finalUrl) }
            });
            mockHttp.When(HttpMethod.Post, finalUrl).Respond(_ => new HttpResponseMessage(HttpStatusCode.OK));

            var settings = new OoklaSpeedtestSettings
            {
                LatencyTest = new() { LoadedLatencyEnabled = false },
                UploadTest = new()
                {
                    UploadIncrements = 1,
                    UploadSizeIterations = 2,
                    UploadParallelTasks = 1
                }
            };
            var speedtest = new OoklaSpeedtest(settings, mockHttp.ToHttpClient());
            var server = new Server { Url = firstUrl, Sponsor = "Test", Location = "Test" };

            var diagnostics = new List<RequestDiagnostic>();

            // When the upload test runs.
            await speedtest.GetUploadSpeedAsync(server, null, Collect(diagnostics), TestContext.Current.CancellationToken);

            // Then every hop of the probe is recorded and the measured uploads are numbered after all
            // of them, so no two requests of the test share a sequence number. A hop count that did not
            // reach the uploads would give the first upload a sequence a probe already used.
            diagnostics.Count.ShouldBe(5);
            diagnostics.Select(d => d.Sequence).OrderBy(sequence => sequence).ShouldBe([1, 2, 3, 4, 5]);
            diagnostics.Count(d => d.Url == firstUrl).ShouldBe(1);
            diagnostics.Count(d => d.Url == secondUrl).ShouldBe(1);
            diagnostics.Count(d => d.Url == finalUrl).ShouldBe(3);
        }

        [Fact]
        public async Task GetDownloadSpeedAsync_WhenTheCallerCancels_DoesNotBlameTheByteBudget()
        {
            // Given a caller who cancels mid-download, and no byte budget in play at all.
            using var cancellation = new CancellationTokenSource();

            using var mockHttp = new MockHttpMessageHandler();
            mockHttp.When("*").Respond(async () =>
            {
                cancellation.Cancel();
                await Task.Delay(50, CancellationToken.None);
                cancellation.Token.ThrowIfCancellationRequested();

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(new byte[2048])
                };
            });

            var settings = new OoklaSpeedtestSettings
            {
                LatencyTest = new() { LoadedLatencyEnabled = false },
                DownloadSizes = [100],
                DownloadSizeIterations = 1,
                DownloadTest = new()
                {
                    DownloadParallelTasks = 1
                }
            };
            var speedtest = new OoklaSpeedtest(settings, mockHttp.ToHttpClient());
            var server = new Server { Url = TestServerUrl, Sponsor = "Test", Location = "Test" };

            var diagnostics = new List<RequestDiagnostic>();

            // When the download is cancelled by the caller.
            await Should.ThrowAsync<OperationCanceledException>(
                () => speedtest.GetDownloadSpeedAsync(server, null, Collect(diagnostics), cancellation.Token));

            // Then the record blames the caller by name. Asserting only that it does not say "budget"
            // would pass on an empty list, and the two reasons share the Cancelled outcome, so the
            // outcome alone cannot tell a Ctrl-C from a measurement that hit its cap.
            var record = diagnostics.ShouldHaveSingleItem();
            record.Outcome.ShouldBe(RequestOutcome.Cancelled);
            record.FailureReason.ShouldBe("cancelled by caller");
        }
    }
}
