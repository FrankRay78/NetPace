using NetPace.Console.Diagnostics;
using NetPace.Console.Tests.Theming;
using NetPace.Console.Theming;
using Spectre.Console;

namespace NetPace.Console.Tests;

public sealed partial class NetPaceConsoleTests
{
    /// <summary>
    /// Which stream carries an error. Standard output and a <c>--file</c> target carry results
    /// only, so a script reading a format never meets a line that is not part of it.
    /// </summary>
    public sealed class StandardError
    {
        /// <summary>
        /// The message a failing stub reports, distinctive enough that finding it in a stream says
        /// which stream carried the error rather than which words it used.
        /// </summary>
        private const string NetworkFailure = "Could not connect to server";

        /// <summary>
        /// A host whose every test fails the way an unreachable network does: a condition NetPace
        /// reports and exits 0 on, so the run reaches the end and each format writes whatever it
        /// writes for a test that produced nothing. <paramref name="message"/> is the failure's
        /// own wording, for a test about how a message is rendered rather than which stream it
        /// reached.
        /// </summary>
        private static CommandLineTestHost FailingHost(int consoleWidth = CommandLineTestHost.UnlimitedWidth, bool recordColour = false, IServiceCollection? services = null, string message = NetworkFailure)
        {
            services ??= new ServiceCollection();
            services.AddSingleton<ISpeedTestService>(new SpeedTestMock
            {
                GetServersAsyncFunc = _ => throw new HttpRequestException(message)
            });
            services.AddSingleton<IClock, ClockStub>();
            services.AddSingleton<IWaiter, NoDelayStub>();
            return new CommandLineTestHost(services, consoleWidth, recordColour: recordColour);
        }

        [Theory]
        [InlineData("--csv")]
        [InlineData("--json")]
        [InlineData("--minimal")]
        [InlineData("--simple")]
        public async Task A_Failed_Tests_Error_Goes_To_Standard_Error_In_Every_Machine_Format(string format)
        {
            // SCENARIO: A failed test's error goes to standard error

            // Given a run of two tests, both of which fail.
            var host = FailingHost();

            // When
            var result = await host.RunAsync([format, "--count", "2"], TestContext.Current.CancellationToken);

            // Then every error is on standard error, and standard output carries none of them.
            Assert.Equal(2, Occurrences(result.ErrorOutput, NetworkFailure));
            Assert.DoesNotContain(NetworkFailure, result.Output, StringComparison.Ordinal);
            Assert.DoesNotContain("Error:", result.Output, StringComparison.Ordinal);
        }

        [Fact]
        public async Task A_Failed_Tests_Error_Goes_To_Standard_Error_In_Default_Output()
        {
            // SCENARIO: A failed test's error goes to standard error

            // Given a run of two tests, both of which fail, in the format a person reads.
            var host = FailingHost();

            // When
            var result = await host.RunAsync(["--count", "2"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(2, Occurrences(result.ErrorOutput, NetworkFailure));
            Assert.DoesNotContain(NetworkFailure, result.Output, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("")]
        [InlineData("--csv")]
        [InlineData("--json")]
        [InlineData("--minimal")]
        [InlineData("--simple")]
        public async Task A_File_Log_Never_Receives_An_Error(string format)
        {
            // SCENARIO: A file log never receives an error

            // Given a --file target, in each format, and a run whose test fails.
            var testFile = Path.Join(Path.GetTempPath(), $"netpace-test-{Guid.NewGuid()}.txt");
            var host = FailingHost();
            string[] args = format.Length == 0 ? ["--file", testFile] : [format, "--file", testFile];

            try
            {
                // When
                var result = await host.RunAsync(args, TestContext.Current.CancellationToken);

                // Then the log holds results only, and the error reached standard error.
                Assert.Contains(NetworkFailure, result.ErrorOutput, StringComparison.Ordinal);

                // The run measured nothing, so the log is not merely free of the error: it is empty.
                var fileContent = await System.IO.File.ReadAllTextAsync(testFile, TestContext.Current.CancellationToken);
                Assert.Empty(fileContent);
            }
            finally
            {
                if (System.IO.File.Exists(testFile))
                {
                    System.IO.File.Delete(testFile);
                }
            }
        }

        [Fact]
        public async Task A_Failed_First_Run_Leaves_A_New_Csv_Log_Ready_For_Its_Header()
        {
            // SCENARIO: A failed first run leaves a new CSV log ready for its header

            // Given a new, empty --file target and a CSV run whose only test fails.
            var testFile = Path.Join(Path.GetTempPath(), $"netpace-test-{Guid.NewGuid()}.csv");

            try
            {
                var failed = await FailingHost().RunAsync(["--csv", "--file", testFile], TestContext.Current.CancellationToken);
                Assert.Equal(0, failed.ExitCode);

                // When a later CSV run into the same file succeeds.
                var succeeded = await GetCommandLineTestHost(StubServices()).RunAsync(["--csv", "--file", testFile], TestContext.Current.CancellationToken);
                Assert.Equal(0, succeeded.ExitCode);

                // Then the file's first line is the header and its second is that run's data row.
                var lines = await System.IO.File.ReadAllLinesAsync(testFile, TestContext.Current.CancellationToken);
                Assert.Equal(2, lines.Length);
                Assert.StartsWith("Timestamp,LatencyMilliseconds,", lines[0], StringComparison.Ordinal);
                Assert.DoesNotContain("Timestamp", lines[1], StringComparison.Ordinal);
            }
            finally
            {
                if (System.IO.File.Exists(testFile))
                {
                    System.IO.File.Delete(testFile);
                }
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Errors_Are_Reported_Under_Quiet(bool withFile)
        {
            // SCENARIO: Errors are reported under quiet

            // Given --quiet, with and without a --file target, and a run whose test fails.
            var testFile = Path.Join(Path.GetTempPath(), $"netpace-test-{Guid.NewGuid()}.txt");
            var host = FailingHost();
            string[] args = withFile ? ["--quiet", "--file", testFile] : ["--quiet"];

            try
            {
                // When
                var result = await host.RunAsync(args, TestContext.Current.CancellationToken);

                // Then the error is still reported, on standard error and nowhere else.
                Assert.Contains(NetworkFailure, result.ErrorOutput, StringComparison.Ordinal);
                Assert.Empty(result.Output);

                if (withFile)
                {
                    var fileContent = await System.IO.File.ReadAllTextAsync(testFile, TestContext.Current.CancellationToken);
                    Assert.DoesNotContain(NetworkFailure, fileContent, StringComparison.Ordinal);
                }
            }
            finally
            {
                if (System.IO.File.Exists(testFile))
                {
                    System.IO.File.Delete(testFile);
                }
            }
        }

        [Fact]
        public async Task A_Rejected_Option_Is_Reported_On_Standard_Error()
        {
            // SCENARIO: A rejected option is reported on standard error

            // Given an invalid option value.
            var host = FailingHost();

            // When
            var result = await host.RunAsync(["--profile", "huge"], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(2, result.ExitCode);
            Assert.Contains("huge", result.ErrorOutput, StringComparison.Ordinal);
            Assert.Empty(result.Output);
        }

        [Fact]
        public async Task An_Operational_Fault_Is_Reported_On_Standard_Error()
        {
            // Given a --file target that cannot be opened for writing.
            var unwritable = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName(), "out.csv");
            var host = GetCommandLineTestHost(StubServices());

            // When
            var result = await host.RunAsync(["--file", unwritable], TestContext.Current.CancellationToken);

            // Then
            Assert.Equal(1, result.ExitCode);
            Assert.Contains("out.csv", result.ErrorOutput, StringComparison.Ordinal);
            Assert.DoesNotContain("out.csv", result.Output, StringComparison.Ordinal);
        }

        [Fact]
        public async Task An_Error_From_The_Servers_Command_Is_Reported_On_Standard_Error()
        {
            // Given server discovery that fails.
            var services = new ServiceCollection();
            services.AddSingleton<ISpeedTestService>(new SpeedTestMock
            {
                GetServersAsyncFunc = _ => throw new HttpRequestException(NetworkFailure)
            });
            var host = new CommandLineTestHost(services);

            // When
            var result = await host.RunAsync(["servers"], TestContext.Current.CancellationToken);

            // Then
            Assert.Contains(NetworkFailure, result.ErrorOutput, StringComparison.Ordinal);
            Assert.DoesNotContain(NetworkFailure, result.Output, StringComparison.Ordinal);
        }

        [Fact]
        public async Task A_Failed_Tests_Error_Follows_That_Runs_Diagnostic_Records()
        {
            // Given diagnostics and errors written to one place, as they share the error stream in
            // every run, and a run whose test fails under --diagnostics.
            using var stream = new StringWriter();
            var services = new ServiceCollection();
            services.AddSingleton(new DiagnosticOutput(stream));
            services.AddSingleton(new ErrorOutput(AnsiConsole.Create(new AnsiConsoleSettings
            {
                Out = new AnsiConsoleOutput(stream),
                Ansi = AnsiSupport.No,
                ColorSystem = ColorSystemSupport.NoColors,
                Interactive = InteractionSupport.No
            })));

            // A download that throws, so the run reaches the records a test contributes before it
            // fails, rather than failing at discovery with only the run-level records written.
            services.AddSingleton<ISpeedTestService>(new ScriptedSpeedTester
            {
                DownloadFactory = _ => throw new HttpRequestException(NetworkFailure)
            });
            services.AddSingleton<IClock, ClockStub>();
            services.AddSingleton<IWaiter, NoDelayStub>();

            // When
            var result = await new CommandLineTestHost(services).RunAsync(["--simple", "--diagnostics"], TestContext.Current.CancellationToken);

            // Then the records that explain the failure come first and the error last, so a reader
            // of the stream meets what was attempted before what went wrong.
            Assert.Equal(0, result.ExitCode);
            var written = stream.ToString();
            var error = written.IndexOf("Error:", StringComparison.Ordinal);
            var testStarted = written.IndexOf("event=test.start", StringComparison.Ordinal);
            Assert.InRange(testStarted, 0, int.MaxValue);
            Assert.InRange(error, testStarted + 1, int.MaxValue);
        }

        [Fact]
        public async Task An_Error_Is_One_Unbroken_Line_However_Narrow_The_Terminal()
        {
            // Given a terminal narrower than the message, and a run whose test fails with one long
            // enough to wrap.
            var sentence = string.Join(' ', Enumerable.Repeat("unreachable", 12));
            var host = FailingHost(CommandLineTestHost.NarrowTerminalWidth, message: sentence);

            // When
            var result = await host.RunAsync([], TestContext.Current.CancellationToken);

            // Then the whole message sits on one line of standard error.
            var lines = result.ErrorOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.Single(lines);
            Assert.Contains(sentence, lines[0], StringComparison.Ordinal);
        }

        [Fact]
        public async Task An_Error_Is_Drawn_In_Colour_On_A_Colour_Capable_Terminal()
        {
            // Given a colour-capable terminal and the default theme.
            var host = FailingHost(CommandLineTestHost.RedirectedWidth, recordColour: true);

            // When
            var result = await host.RunAsync([], TestContext.Current.CancellationToken);

            // Then the error stream carries the colour a person would see, so the assertions below
            // about losing it are about the theme rather than about a colourless console.
            Assert.True(AnsiSnapshot.CarriesStyling(result.ErrorOutput));
        }

        [Fact]
        public async Task An_Error_Carries_No_Colour_Under_The_Plain_Theme()
        {
            var services = new ServiceCollection();
            services.AddSingleton<IThemeProvider>(new FixedThemeProvider(Theme.Plain));
            var host = FailingHost(CommandLineTestHost.RedirectedWidth, recordColour: true, services: services);

            // When
            var result = await host.RunAsync([], TestContext.Current.CancellationToken);

            // Then
            Assert.Contains(NetworkFailure, AnsiSnapshot.WithoutStyling(result.ErrorOutput), StringComparison.Ordinal);
            Assert.False(AnsiSnapshot.CarriesStyling(result.ErrorOutput));
        }

        [Fact]
        public async Task An_Error_Carries_No_Colour_Under_No_Color()
        {
            // Given NO_COLOR set in the environment the run reads.
            var services = new ServiceCollection();
            services.AddSingleton<IThemeProvider>(new EnvironmentThemeProvider(
                name => name == EnvironmentThemeProvider.NoColourVariable ? "1" : null));
            var host = FailingHost(CommandLineTestHost.RedirectedWidth, recordColour: true, services: services);

            // When
            var result = await host.RunAsync([], TestContext.Current.CancellationToken);

            // Then
            Assert.Contains(NetworkFailure, AnsiSnapshot.WithoutStyling(result.ErrorOutput), StringComparison.Ordinal);
            Assert.False(AnsiSnapshot.CarriesStyling(result.ErrorOutput));
        }

        /// <summary>
        /// The registrations a real run makes, which the test host replaces with its own captures:
        /// every test above would pass just the same with the process wired to the wrong stream.
        /// </summary>
        public sealed class Wiring
        {
            [Fact]
            public void Every_Output_That_Is_Not_The_Result_Carries_The_Process_Error_Stream()
            {
                // Given
                var services = new ServiceCollection();
                Program.AddStreamOutputs(services);
                using var provider = services.BuildServiceProvider();

                // Then
                Assert.Same(System.Console.Error, provider.GetRequiredService<NoticeOutput>().Writer);
                Assert.Same(System.Console.Error, provider.GetRequiredService<DiagnosticOutput>().Writer);
                Assert.Same(System.Console.Error, provider.GetRequiredService<ErrorOutput>().Console.Profile.Out.Writer);
            }

            [Fact]
            public void An_Errors_Colour_Commands_Go_To_The_Stream_Carrying_It()
            {
                // Given
                var services = new ServiceCollection();
                Program.AddStreamOutputs(services);
                using var provider = services.BuildServiceProvider();

                // Then the error console writes its escape sequences to the writer it was given.
                // Left to detect ANSI support, Spectre.Console reads a redirected error stream as
                // unable to take them and falls back to setting colour through System.Console's
                // colour properties. On Unix, .NET writes those to standard OUTPUT - escape bytes
                // in a result that is meant to carry nothing but its format; on Windows they write
                // no bytes, as Program.ErrorAnsiSupport's remarks explain. Under dotnet test the
                // error stream is captured, so this is the forced answer here;
                // An_Errors_Ansi_Support_Is_Detected_On_A_Windows_Terminal_So_The_Console_Mode_Is_Switched_On
                // covers the one case that detects instead.
                Assert.True(provider.GetRequiredService<ErrorOutput>().Console.Profile.Capabilities.Ansi);
            }

            [Theory]
            [InlineData(false, false)] // Unix terminal
            [InlineData(false, true)]  // Unix, redirected
            [InlineData(true, true)]   // Windows, redirected
            public void An_Errors_Ansi_Support_Is_Forced_Unless_A_Windows_Terminal_Is_Writing_It(bool isWindows, bool isRedirected)
            {
                // Then Spectre.Console is told ANSI is supported instead of detecting it, so the
                // error console keeps writing to the one writer it was given. Detecting would be
                // unsafe on a Unix terminal and pointless on a redirected stream, which is never
                // styled anyway; Program.ErrorAnsiSupport's remarks carry why.
                // Regression: #567 - pins the setting so the fix cannot widen detection to where it spills.
                Assert.Equal(AnsiSupport.Yes, Program.ErrorAnsiSupport(isWindows, isRedirected));
            }

            [Fact]
            public void An_Errors_Ansi_Support_Is_Detected_On_A_Windows_Terminal_So_The_Console_Mode_Is_Switched_On()
            {
                // Then Spectre.Console detects support for itself, because detecting it is what
                // switches virtual terminal processing on for the error handle. Told outright that
                // ANSI is supported, it never makes that call, and a classic console window whose
                // mode nothing else switched on shows the escape sequences instead of the colour.
                // Regression: #567 - error colour showed as literal escapes on a classic Windows console with the result redirected.
                Assert.Equal(AnsiSupport.Detect, Program.ErrorAnsiSupport(isWindows: true, isRedirected: false));
            }

            [Fact]
            public void An_Error_Written_To_A_Redirected_Stream_Carries_No_Escape_Bytes()
            {
                // Given the production error console over a redirected stream, under the one theme
                // whose error marker is bold as well as coloured: emphasis is written as an escape
                // sequence even where colour has been taken away.
                using var stream = new StringWriter();
                var errorOutput = Program.CreateErrorOutput(stream, isRedirected: true, isWindows: false);
                errorOutput.ApplyTheme(Theme.Green);

                // When
                errorOutput.WriteLine(Theme.Green, NetworkFailure);

                // Then a scheduler's captured error log holds the words and nothing else.
                Assert.Equal($"Error: {NetworkFailure}", stream.ToString().TrimEnd());
                Assert.DoesNotContain('\u001b', stream.ToString());

                // And the console is the ANSI one, which writes only to the writer it was given.
                // A fallback to System.Console's colour properties would leave this stream just as
                // clean while colouring standard OUTPUT, so the absence of escape bytes above does
                // not on its own rule out the failure this test exists for.
                // Regression: #567 - detecting on a redirected stream would reach that fallback.
                Assert.True(errorOutput.Console.Profile.Capabilities.Ansi);
            }

            [Fact]
            public void An_Error_Written_To_A_Terminal_Is_Drawn_In_The_Theme()
            {
                // Given the production error console over a stream that is a terminal. Not on
                // Windows: there a terminal detects, and detection would read the handles of the
                // process running the suite rather than this writer.
                using var stream = new StringWriter();
                var errorOutput = Program.CreateErrorOutput(stream, isRedirected: false, isWindows: false);
                errorOutput.ApplyTheme(Theme.Green);

                // When
                errorOutput.WriteLine(Theme.Green, NetworkFailure);

                // Then the error marker is styled, and the words are intact beneath it.
                Assert.True(AnsiSnapshot.CarriesStyling(stream.ToString()));
                Assert.Equal($"Error: {NetworkFailure}", AnsiSnapshot.WithoutStyling(stream.ToString()).TrimEnd());
            }
        }
    }
}
