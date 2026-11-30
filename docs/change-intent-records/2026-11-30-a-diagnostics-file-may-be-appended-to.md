# A Diagnostics File May Be Appended To

**Intent:** Let a scheduled run keep the records of the run that went wrong, by giving `--diagnostics-file` an append mode, without changing what anybody who leaves the option out sees.

**Behaviour:** See issue #584 and its confirmed decisions.

**Constraints:**

- A CLI option name is an interface contract, so `--diagnostics-file-mode` joins the surface frozen at 1.0 and takes `--file-mode`'s values and parser rather than a vocabulary of its own.
- In append mode a non-empty file that does not end on a line ending gets one before the first new record, so no record joins a line an earlier run left unfinished.

**Decisions:**

- Give the diagnostics file its own mode option, defaulting to `overwrite`. Rejected: reusing `--file-mode` for both files, which would stop anyone appending results while keeping a fresh diagnostics file, or the reverse; and defaulting to `append` to match `--file-mode`, which would change what today's users get, where a results file is a log to add rows to and a diagnostics file describes one run.
- Answer the unfinished-line question from the file's metadata where that settles it, otherwise by read-opening the file for its last byte, and treat a file whose end cannot be read as unfinished. Rejected: raising, which would end a run over whether to write one line break, and would make `append` stricter about permissions than the destructive `overwrite`; a named pipe or a write-only log is the case, and `SpeedTestCommand.StartsEmpty` already degrades rather than raising for the same question on `--file`.

**Date:** 2026-11-30
