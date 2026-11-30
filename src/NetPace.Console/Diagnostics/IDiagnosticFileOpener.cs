using System.Text;

namespace NetPace.Console.Diagnostics;

/// <summary>
/// Opens the file <c>--diagnostics-file</c> names, so the records go there instead of to the error
/// stream.
/// </summary>
/// <remarks>
/// An abstraction over one <see cref="StreamWriter"/> because a destination that fails part way
/// through a run is behaviour NetPace reports, and no real path fails that way on demand on every
/// platform the suite runs on.
/// </remarks>
public interface IDiagnosticFileOpener
{
    /// <summary>
    /// Opens the diagnostics file for writing.
    /// </summary>
    /// <param name="path">The path the user named.</param>
    /// <param name="mode">
    /// What happens to whatever the file already holds: <see cref="FileMode.Overwrite"/> replaces
    /// it, <see cref="FileMode.Append"/> keeps it and puts this run's records after it. Either way
    /// a file that is not there yet is created.
    /// </param>
    /// <returns>The writer the records are flushed to. The caller owns it and closes it.</returns>
    /// <remarks>
    /// An open that fails raises, and the caller treats that as fatal. The type raised is whatever
    /// the destination produced, so a caller catches by intent rather than by type: a file path
    /// alone reaches here as <see cref="IOException"/> for a missing directory,
    /// <see cref="UnauthorizedAccessException"/> for a denied one or for a directory given as the
    /// path, and <see cref="ArgumentException"/> or <see cref="NotSupportedException"/> for a path
    /// the platform will not take.
    /// </remarks>
    TextWriter Open(string path, FileMode mode);
}

/// <summary>
/// Opens the real file the user named.
/// </summary>
/// <remarks>
/// UTF-8 with no byte-order mark, for the reason <see cref="FileConsole"/> states: nothing stands
/// in front of the first record, so a Unix text tool reads it as a record. A file being appended to
/// keeps whatever it already holds, byte-order mark included, because an earlier run's records are
/// not this run's to rewrite.
/// </remarks>
public sealed class DiagnosticFileOpener : IDiagnosticFileOpener
{
    private static readonly UTF8Encoding Utf8NoByteOrderMark = new(encoderShouldEmitUTF8Identifier: false);

    /// <inheritdoc />
    public TextWriter Open(string path, FileMode mode)
    {
        if (mode != FileMode.Append)
        {
            return new StreamWriter(path, append: false, Utf8NoByteOrderMark);
        }

        // Read on its own handle, and before the writer exists: the append writer cannot be read
        // back, and once a record has gone through it the answer would be about this run.
        bool endsMidLine = EndsMidLine(path);

        var writer = new StreamWriter(path, append: true, Utf8NoByteOrderMark);

        if (endsMidLine)
        {
            // A run killed part way through leaves its last line unfinished. Without this the
            // first new record would be read as the end of that line, and neither record would
            // parse.
            writer.WriteLine();
        }

        return writer;
    }

    /// <summary>
    /// Whether the file holds content whose last line was never finished. A file that is absent or
    /// empty has nothing for this run's records to join onto. Failing to read a file that is there
    /// is left to raise, so the caller reports it against the path as it does any other open
    /// failure.
    /// </summary>
    private static bool EndsMidLine(string path)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        using var existing = new FileStream(path, System.IO.FileMode.Open, FileAccess.Read);

        if (existing.Length == 0)
        {
            return false;
        }

        existing.Seek(-1, SeekOrigin.End);

        // A file ending in a lone carriage return reads as unfinished and so gains a blank line.
        // Deliberate: that is cheaper than deciding whether a bare CR ended a line, and the
        // records land on lines of their own either way.
        return existing.ReadByte() != '\n';
    }
}
