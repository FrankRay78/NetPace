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
    /// a file that is not there yet is created. Append reads the end of an existing file to see
    /// whether it was left unfinished, and carries on where it cannot.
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
        bool append = mode == FileMode.Append;

        // Read on its own handle, and before the writer exists: the append writer cannot be read
        // back, and once a record has gone through it the answer would be about this run.
        bool endsMidLine = append && EndsMidLine(path);

        var writer = new StreamWriter(path, append, Utf8NoByteOrderMark);

        if (endsMidLine)
        {
            // A run killed part way through leaves its last line unfinished. Without this the
            // first new record would be read as the end of that line, and the two would read as
            // one record carrying neither's values.
            writer.WriteLine();
        }

        return writer;
    }

    /// <summary>
    /// Whether the file holds content whose last line was never finished. A file that is absent or
    /// empty has nothing for this run's records to join onto. A file whose end cannot be read is
    /// answered as if it were unfinished: a stray blank line costs a reader nothing, where a
    /// record joined onto an unfinished line costs it both of them.
    /// </summary>
    private static bool EndsMidLine(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                return false;
            }

            // A symlink reports the length of the path it stores, not of the file that will be
            // written, so ask the file it resolves to: a link to an empty file, or one whose file
            // was rotated away, has nothing to join onto. Resolving throws on a path that is not
            // there, hence after the check above.
            if (file.ResolveLinkTarget(returnFinalTarget: true) is FileInfo target)
            {
                file = target;
            }

            // Nothing to read means nothing to join onto, and is answered without opening the
            // file: a named pipe or a terminal reports no length and would block a read, the rule
            // SpeedTestCommand.StartsEmpty keeps for the --file target.
            if (!file.Exists || file.Length == 0)
            {
                return false;
            }

            // Shared read-write, so asking the question does not deny another holder its writes.
            using var existing = new FileStream(file.FullName, System.IO.FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

            existing.Seek(-1, SeekOrigin.End);

            // A file ending in a lone carriage return reads as unfinished and gains a line ending
            // it did not have. Deliberate: that is cheaper than deciding whether a bare CR ended a
            // line, and the records land on lines of their own either way.
            return existing.ReadByte() != '\n';
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // A log may be writable but not readable, which must not end the run: the whole
            // question here is whether to write one line break.
            return true;
        }
    }
}
