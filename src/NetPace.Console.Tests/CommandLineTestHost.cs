using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetPace.Console;
using NetPace.Console.Diagnostics;
using NetPace.Console.Tests.Theming;
using NetPace.Console.Theming;
using Spectre.Console;
using Spectre.Console.Testing;

namespace NetPace.Console.Tests;

/// <summary>
/// Test host for System.CommandLine that captures output for testing.
/// </summary>
public sealed class CommandLineTestHost
{
    /// <summary>
    /// Spectre.Console's default buffer width - what it falls back to when stdout is not a terminal,
    /// so the width a piped or redirected run sees.
    /// </summary>
    public const int RedirectedWidth = 80;

    /// <summary>
    /// A width narrower than a machine-readable result line, standing in for a small terminal
    /// window. A width alone does not make a run interactive; pass <c>interactive</c> for that.
    /// </summary>
    public const int NarrowTerminalWidth = 40;

    /// <summary>
    /// A plausible terminal width for an interactive run: wide enough for a progress bar, its
    /// percentage and the live speed figure beside it without wrapping.
    /// </summary>
    public const int InteractiveTerminalWidth = 80;

    /// <summary>
    /// No width limit at all, so nothing the run writes can be wrapped by the console.
    /// </summary>
    public const int UnlimitedWidth = int.MaxValue;

    private readonly IServiceCollection serviceCollection;
    private readonly int consoleWidth;
    private readonly bool _interactive;
    private readonly bool _recordColour;
    private readonly bool _unicode;
    private readonly bool _ansi;

    /// <summary>
    /// Initializes a new instance of the <see cref="CommandLineTestHost"/> class.
    /// </summary>
    /// <param name="services">The service collection to use for dependency injection.</param>
    /// <param name="consoleWidth">
    /// The console width the run sees. Defaults to <see cref="UnlimitedWidth"/>, which keeps output
    /// unwrapped whatever the production code does; a test that cares how a narrow destination is
    /// handled passes <see cref="RedirectedWidth"/> or <see cref="NarrowTerminalWidth"/> instead.
    /// </param>
    /// <param name="interactive">
    /// Whether the run sees an interactive terminal, so the live progress display renders and the
    /// captured output carries the screen the user would watch. Defaults to <c>false</c>, the piped
    /// or redirected destination every other test here stands for. An interactive run needs a
    /// finite width: pass <see cref="InteractiveTerminalWidth"/> rather than leaving the default.
    /// </param>
    /// <param name="recordColour">
    /// Whether the run sees a colour-capable terminal that emits ANSI sequences, so the captured
    /// output carries the colours the user would see rather than the bare text. Defaults to
    /// <c>false</c>, which is what every snapshot of NetPace's wording relies on: a colourless
    /// console leaves the text readable in a snapshot and unaffected by any later change to which
    /// colour an element is drawn in. Turn it on only to assert something about colour itself, and
    /// pass the captured output through <see cref="AnsiSnapshot.Readable"/> before snapshotting it.
    /// </param>
    /// <param name="unicode">
    /// Whether the run sees a console that can draw Unicode. Defaults to <c>true</c>, what a modern
    /// terminal reports. Pass <c>false</c> for the legacy console that can draw only ASCII, so a
    /// test can read what NetPace writes in place of the characters it cannot draw.
    /// </param>
    /// <param name="ansi">
    /// Whether the run sees a console that supports ANSI escape sequences. Defaults to <c>true</c>,
    /// what a modern terminal reports. Pass <c>false</c> for an interactive terminal that cannot
    /// act on them, such as one with <c>TERM=dumb</c>.
    /// </param>
    public CommandLineTestHost(IServiceCollection? services, int consoleWidth = UnlimitedWidth, bool interactive = false, bool recordColour = false, bool unicode = true, bool ansi = true)
    {
        serviceCollection = services ?? new ServiceCollection();
        this.consoleWidth = consoleWidth;
        _interactive = interactive;
        _recordColour = recordColour;
        _unicode = unicode;
        _ansi = ansi;
    }

    /// <summary>
    /// Runs the command with the specified arguments and captures the output.
    /// </summary>
    /// <param name="args">The command-line arguments.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A test result containing the exit code and output.</returns>
    public async Task<TestResult> RunAsync(string[] args, CancellationToken cancellationToken = default)
    {
        using var testConsole = CreateConsole();

        if (_interactive)
        {
            testConsole.Interactive();
        }

        serviceCollection.TryAddSingleton<IAnsiConsole>(testConsole);

        // The diagnostic stream is captured separately from the result stream, so a test can assert
        // that each carries only its own content.
        using var diagnosticWriter = new StringWriter();
        serviceCollection.TryAddSingleton(new DiagnosticOutput(diagnosticWriter));

        // The real opener, so a run asked for a diagnostics file writes one the test can read back.
        // A test about a destination that fails once the run is under way registers its own.
        serviceCollection.TryAddSingleton<IDiagnosticFileOpener, DiagnosticFileOpener>();

        // Where a notice to the user goes — the process error stream in production. Captured apart
        // from both the result and the diagnostics, so a test can assert which stream carried what.
        using var noticeWriter = new StringWriter();
        serviceCollection.TryAddSingleton(new NoticeOutput(noticeWriter));

        // Where every error goes — the process error stream in production, captured apart from the
        // result for the same reason. Built the same way as the result console: at the width the
        // run was given rather than at an unlimited one, so the lift that keeps an error on one
        // line is the production code's and not this host's, and with the same colour, so a test
        // about an error's colour asks for it the same way.
        using var errorConsole = CreateConsole();

        serviceCollection.TryAddSingleton(new ErrorOutput(errorConsole));

        // A fixed theme unless a test chooses otherwise, so no snapshot depends on what the person
        // running the tests has NETPACE_THEME set to.
        serviceCollection.TryAddSingleton<IThemeProvider>(new FixedThemeProvider(Theme.Default));

        // Default IClientInfoProvider stub unless a test already registered one
        serviceCollection.TryAddSingleton<IClientInfoProvider, ClientInfoProviderStub>();

        // Fixed stand-in values for the version, runtime, OS and architecture, and a counting clock
        // for record timestamps: all of them differ between machines, which would make a snapshot
        // machine-specific.
        serviceCollection.TryAddSingleton<IEnvironmentInfoProvider, EnvironmentInfoProviderStub>();
        serviceCollection.TryAddSingleton<IDiagnosticClock, IncrementingDiagnosticClockStub>();

        // And a live display that does not redraw as it goes: how many frames Spectre's own
        // refresh interval draws depends on how long the measurement took, machine-specific in
        // the same way.
        serviceCollection.TryAddSingleton<ILiveDisplayRefresh, NoRefreshStub>();

        // And a run time limit no test ever reaches, so a run that does not care about the limit
        // behaves as it did before there was one. A test about the limit registers a
        // RecordingRunTimeLimit of its own and reaches it when it chooses.
        serviceCollection.TryAddSingleton<IRunTimeLimit>(new RecordingRunTimeLimit());

        // Default SpeedTestSettingsAccessor (matches production DI). Tests that want to
        // inspect the bound settings register their own instance before calling RunAsync.
        serviceCollection.TryAddSingleton<SpeedTestSettingsAccessor>();

        await using var serviceProvider = serviceCollection.BuildServiceProvider();
        var exitCode = await Program.RunAsync(serviceProvider, args, cancellationToken);

        return new TestResult
        {
            ExitCode = exitCode,
            Output = testConsole.Output,
            DiagnosticOutput = diagnosticWriter.ToString(),
            NoticeOutput = noticeWriter.ToString(),
            ErrorOutput = errorConsole.Output,
        };
    }

    /// <summary>
    /// A console capturing what is written to it, at the width this host was given and emitting
    /// ANSI sequences only where the host was asked to record colour. Every console the run writes
    /// through is built here, so neither the result nor the error stream sees a width or a colour
    /// capability the other does not.
    /// </summary>
    private TestConsole CreateConsole()
    {
        var console = new TestConsole().Width(consoleWidth);
        console.Profile.Capabilities.Unicode = _unicode;
        console.Profile.Capabilities.Ansi = _ansi;

        if (_recordColour)
        {
            console.Colors(ColorSystem.TrueColor);
            console.EmitAnsiSequences();
        }

        return console;
    }
}

/// <summary>
/// Result from running a command in the test host.
/// </summary>
public sealed record TestResult
{
    /// <summary>
    /// Gets the exit code returned by the command.
    /// </summary>
    public required int ExitCode { get; init; }

    /// <summary>
    /// Gets the output written to stdout.
    /// </summary>
    public required string Output { get; init; }

    /// <summary>
    /// Gets what was written to the diagnostic stream — empty unless <c>--diagnostics</c> was passed.
    /// </summary>
    public required string DiagnosticOutput { get; init; }

    /// <summary>
    /// Gets what the run said to the user alongside its result — empty unless something about the
    /// way NetPace was asked to run needed remarking on.
    /// </summary>
    public required string NoticeOutput { get; init; }

    /// <summary>
    /// Gets what was written to the error stream — empty unless something went wrong.
    /// </summary>
    public required string ErrorOutput { get; init; }
}
