using System.Net;
using NetPace.Core;

namespace NetPace.Console.Commands;

/// <summary>
/// Settings for the SpeedTestCommand.
/// </summary>
public sealed record SpeedTestCommandSettings
{
    /// <summary>
    /// Performs the speed test on continuous loop.
    /// </summary>
    public required bool Loop { get; init; }

    /// <summary>
    /// Stop speed testing after this many times.
    /// </summary>
    public required int Count { get; init; }

    /// <summary>
    /// Time between multiple speed tests.
    /// </summary>
    public required TimeSpan Delay { get; init; }

    /// <summary>
    /// How long one speed test run may take, from choosing a server to the end of the upload test.
    /// Always a positive duration: a run always has a limit, and a user who wants a longer run sets
    /// a longer one. Each run of <c>--count</c> or <c>--loop</c> gets it afresh, and
    /// <see cref="Delay"/> does not count towards it.
    /// </summary>
    public required TimeSpan TimeLimit { get; init; }

    /// <summary>
    /// Display output as a single CSV row.
    /// </summary>
    public required bool CSV { get; init; }

    /// <summary>
    /// Leave the header row out of CSV output entirely, whatever its destination.
    /// </summary>
    public required bool NoCSVHeader { get; init; }

    /// <summary>
    /// Display output in Json format.
    /// </summary>
    public required bool Json { get; init; }

    /// <summary>
    /// Display output in Json format (pretty print).
    /// </summary>
    public required bool JsonPretty { get; init; }

    /// <summary>
    /// Do not perform latency test.
    /// </summary>
    public required bool NoLatency { get; init; }

    /// <summary>
    /// Do not perform download test.
    /// </summary>
    public required bool NoDownload { get; init; }

    /// <summary>
    /// Do not perform upload test.
    /// </summary>
    public required bool NoUpload { get; init; }

    /// <summary>
    /// The url of a specific speed test sever.
    /// </summary>
    public required string ServerUrl { get; init; }

    /// <summary>
    /// The server <c>--server-id</c> named, or <see langword="null"/> when no ID was given.
    /// </summary>
    public required ServerById? ServerById { get; init; }

    /// <summary>
    /// The path <c>--server-file</c> named, or an empty string when no file was named. What the
    /// file holds is <see cref="ListedServers"/>.
    /// </summary>
    public required string ServerFile { get; init; }

    /// <summary>
    /// The servers listed in the file <see cref="ServerFile"/> names, in the order the file gives
    /// them. Empty where no file was named: a file listing nothing is refused as it is read.
    /// </summary>
    /// <remarks>
    /// Set empty at construction and filled in after
    /// <see cref="SpeedTestCommandSettingsExtensions.Validate"/> has passed: the command line is
    /// checked before the file it names is opened, so a run that is both unusable and names an
    /// unreadable file reports the usage error. Every check in <c>Validate</c> therefore reads
    /// <see cref="ServerFile"/>, never this, and a caller that sets <see cref="ServerFile"/> and
    /// leaves this empty tests against discovered servers rather than the listed ones.
    /// </remarks>
    public required IReadOnlyList<IServer> ListedServers { get; init; }

    /// <summary>
    /// The address of this machine the run connects from, or <see langword="null"/> when none was
    /// given.
    /// </summary>
    public required IPAddress? LocalIPAddress { get; init; }

    /// <summary>
    /// Which kind of speed test server the run tests against.
    /// </summary>
    public required Provider Provider { get; init; }

    /// <summary>
    /// The traffic-load profile that bundles per-request shape and total-byte cap defaults.
    /// </summary>
    public required Profile Profile { get; init; }

    /// <summary>
    /// Stop the download test after this many megabytes (IEC MiB).
    /// </summary>
    public required int DownloadSizeMb { get; init; }

    /// <summary>
    /// Stop the upload test after this many megabytes (IEC MiB).
    /// </summary>
    public required int UploadSizeMb { get; init; }

    /// <summary>
    /// The maximum number of transfers the download and upload tests each run at once, or
    /// <c>null</c> to leave the profile's own count in place.
    /// </summary>
    public required int? Connections { get; init; }

    /// <summary>
    /// The speed unit.
    /// </summary>
    public required SpeedUnit SpeedUnit { get; init; }

    /// <summary>
    /// The speed unit scale.
    /// </summary>
    public required SpeedScale SpeedScale { get; init; }

    /// <summary>
    /// The speed unit system.
    /// </summary>
    public required SpeedUnitSystem SpeedUnitSystem { get; init; }

    /// <summary>
    /// Display the result as one named line per figure.
    /// </summary>
    public required bool Simple { get; init; }

    /// <summary>
    /// Display the result as a single line per run, opening with the time it was taken.
    /// </summary>
    public required bool Minimal { get; init; }

    /// <summary>
    /// Write output to file.
    /// </summary>
    public required string OutputFile { get; init; }

    /// <summary>
    /// Determines file output behavior.
    /// </summary>
    public required FileMode FileModeValue { get; init; }

    /// <summary>
    /// Suppress all normal console output.
    /// </summary>
    public required bool Quiet { get; init; }

    /// <summary>
    /// Whether a measurement outcome causes a non-zero exit code (opt-in; default <see cref="FailOn.None"/>).
    /// </summary>
    public required FailOn FailOn { get; init; }

    /// <summary>
    /// The download speed the run must reach, or <see langword="null"/> when no target was given.
    /// </summary>
    public required MeasurementThreshold? MinimumDownload { get; init; }

    /// <summary>
    /// The upload speed the run must reach, or <see langword="null"/> when no target was given.
    /// </summary>
    public required MeasurementThreshold? MinimumUpload { get; init; }

    /// <summary>
    /// The idle latency the run must stay under, or <see langword="null"/> when no target was
    /// given.
    /// </summary>
    public required MeasurementThreshold? MaximumLatency { get; init; }

    /// <summary>
    /// Write per-request diagnostic detail about the run to the error stream, unless
    /// <see cref="DiagnosticsFile"/> names a file, which takes every record instead.
    /// </summary>
    public required bool Diagnostics { get; init; }

    /// <summary>
    /// Whether the run was given any target to hold itself to.
    /// </summary>
    public bool HasThreshold => MinimumDownload is not null || MinimumUpload is not null || MaximumLatency is not null;

    /// <summary>
    /// The file the diagnostic records are written to instead of the error stream, or an empty
    /// string when none was named. A path here switches diagnostics on by itself, so
    /// <see cref="Diagnostics"/> adds nothing alongside it.
    /// </summary>
    public required string DiagnosticsFile { get; init; }

    /// <summary>
    /// What happens to whatever <see cref="DiagnosticsFile"/> already holds. Independent of
    /// <see cref="FileModeValue"/>, which governs <see cref="OutputFile"/> alone, and ignored
    /// where no diagnostics file was named.
    /// </summary>
    public required FileMode DiagnosticsFileModeValue { get; init; }

    /// <summary>
    /// The label for this machine recorded in CSV and JSON output, or <see langword="null"/> when
    /// no label was given. Null and empty are distinct: CSV writes an empty cell for either, while
    /// JSON leaves the field out only when no label was given at all.
    /// </summary>
    public required string? DeviceId { get; init; }

    /// <summary>
    /// The user-defined pairs recorded in CSV and JSON output, in the order they were given on the
    /// command line. Empty when none were given.
    /// </summary>
    public required IReadOnlyList<CustomField> CustomFields { get; init; }
}

public static class SpeedTestCommandSettingsExtensions
{
    /// <summary>
    /// Validate SpeedTestCommandSettings.
    /// </summary>
    /// <exception cref="UsageException">The command line cannot be run as given.</exception>
    public static void Validate(this SpeedTestCommandSettings settings)
    {
        // Exactly one output format may be selected. --json-pretty shapes the JSON format rather
        // than selecting a second one, so it counts as JSON and stays usable alongside --json.
        // Checked here rather than as a parse validator: a command-level parse error discards every
        // option-level error, which hid an unparseable --unit and the --verbosity removal notice
        // whenever a format conflict was present too.
        var formatsSelected = (settings.CSV ? 1 : 0) + (settings.Json || settings.JsonPretty ? 1 : 0) + (settings.Minimal ? 1 : 0) + (settings.Simple ? 1 : 0);
        if (formatsSelected > 1)
        {
            var switches = new List<string>();
            if (settings.CSV) switches.Add("--csv");
            if (settings.Json) switches.Add("--json");
            if (settings.JsonPretty) switches.Add("--json-pretty");
            if (settings.Minimal) switches.Add("--minimal");
            if (settings.Simple) switches.Add("--simple");

            throw new UsageException($"Only one output format may be specified: {string.Join(", ", switches)}.");
        }

        if (settings.NoLatency && settings.NoDownload && settings.NoUpload)
        {
            throw new UsageException("No tests selected. At least one of --no-latency, --no-download, or --no-upload must be omitted.");
        }

        if (settings.ServerById is not null)
        {
            if (!string.IsNullOrEmpty(settings.ServerUrl))
            {
                throw new UsageException("--server-id and --server-url both say which server to test, so only one of them can be given.");
            }

            if (!string.IsNullOrWhiteSpace(settings.ServerFile))
            {
                throw new UsageException("--server-id and --server-file both say which server to test, so only one of them can be given.");
            }

            // Ahead of the LibreSpeed check below, which would ask for a server the user has named.
            if (settings.Provider == Provider.LibreSpeed)
            {
                throw new UsageException("--server-id names an Ookla server, so it cannot be used with --provider librespeed. Name the LibreSpeed server with --server-url or --server-file.");
            }
        }

        // Refused rather than given a precedence, which would leave the user guessing which server the
        // figures came from. IsNullOrEmpty as selection uses, since a blank --server-url still routes there.
        if (!string.IsNullOrWhiteSpace(settings.ServerFile) && !string.IsNullOrEmpty(settings.ServerUrl))
        {
            throw new UsageException("--server-file and --server-url both say which server to test, so only one of them can be given.");
        }

        // A LibreSpeed server is always named, never discovered: LibreSpeed publishes no server
        // list to pick one from. Rejected here, before any test runs, so the user is told what is
        // missing rather than watching a run fail against nothing.
        if (settings.Provider == Provider.LibreSpeed && string.IsNullOrWhiteSpace(settings.ServerUrl) && string.IsNullOrWhiteSpace(settings.ServerFile))
        {
            throw new UsageException("A LibreSpeed server is needed: pass --server-url with the address LibreSpeed is installed at, such as --server-url http://pi.local:8080/, or --server-file with a file listing the servers to choose from.");
        }

        // A target answers one question about one run, and a run that repeats has no single answer
        // to give: whether the fifth test of fifty missed is not something an exit code can carry.
        // A count of one is a single run however it was spelled, so only a count above one is
        // refused. Checked before anything is measured, so the user is told at once rather than
        // after a test they will not get an answer about.
        if (settings.HasThreshold && (settings.Loop || settings.Count > 1))
        {
            throw new UsageException("A target checks a single run, so --min-download, --min-upload and --max-latency cannot be used with --loop or with --count above 1. Schedule repeated checks with cron, a systemd timer or Windows Task Scheduler.");
        }

        // A target for a test the same run turns off can never be answered either way, so it is
        // refused rather than quietly passing or quietly failing.
        if (settings.MaximumLatency is not null && settings.NoLatency)
        {
            throw new UsageException("--max-latency needs the latency test, so it cannot be used with --no-latency.");
        }

        if (settings.MinimumDownload is not null && settings.NoDownload)
        {
            throw new UsageException("--min-download needs the download test, so it cannot be used with --no-download.");
        }

        if (settings.MinimumUpload is not null && settings.NoUpload)
        {
            throw new UsageException("--min-upload needs the upload test, so it cannot be used with --no-upload.");
        }
    }
}
