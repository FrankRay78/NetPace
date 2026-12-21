# Default Output Animates Only Where The Terminal Acts On ANSI

**Intent:** Stop default output repeating its table header on every frame in an interactive terminal that writes no ANSI escapes, such as a `TERM=dumb` pseudo-terminal or an editor's shell buffer. Refs #696.

**Supersedes:** [`2026-11-09-default-output-is-for-a-modern-terminal`](2026-11-09-default-output-is-for-a-modern-terminal.md) — its decision that interactivity alone decides whether default output animates. The premise was that interactivity answers the question; Spectre.Console reports a `TERM=dumb` pseudo-terminal as interactive while writing no escapes, so it does not.

**Behaviour:** `DefaultConsoleWriter.CanAnimate` requires the destination to be both interactive and ANSI-capable, and every other destination gets the `--simple` lines, as before.

**Decisions:**

- Interactive and ANSI-capable, both read from Spectre.Console's own capabilities. Rejected: sniffing `TERM` ourselves, which repeats the sniffing the 2026-11-09 record rejected and answers a question Spectre.Console already answers.
- Colour stays out of it: `NO_COLOR` and the `plain` theme already govern it, and the `plain` theme leaves ANSI on, so it keeps animating.
