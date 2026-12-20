# Review criteria

NetPace's additions to the review method in the [gaffer](https://github.com/FrankRay78/gaffer-claude) plugin's [`/gaffer:review-pr`](https://github.com/FrankRay78/gaffer-claude/blob/main/commands/review-pr.md) and [`/gaffer:review-followup`](https://github.com/FrankRay78/gaffer-claude/blob/main/commands/review-followup.md). The commands hold the method — severities, tiers, dimensions, verification, the verdict — and run on the plugin's default `REVIEW.md`; each section here is read together with the default section of the same heading, the part of the method it extends, as the command's *Repository criteria* table lists them, and where the two conflict, this file wins. A change to a command is reviewed in gaffer, not here. In CI the review reads `main`'s copy of this file, never the pull request's, so a change here takes effect on merge, and is itself a change that always needs the maintainer.

## Where it runs

`.github/workflows/review-pr.yml` runs `/gaffer:review-pr` on every pull request `FrankRay78` opens, once it is opened ready or marked ready; it re-runs by re-running that pull request's *Review PR* run from the Actions tab, and has no *Run workflow* button, because a dispatched run would execute the checkout's own `.claude/` hooks. Adding the `review-followup` label runs `/gaffer:review-followup` in `.github/workflows/review-followup.yml`, and the label comes off when the run ends. Both put `main`'s copy of this file and of `CONVENTIONS.md` in place before the agent starts.

Both post as `github-actions[bot]`, and a hand run of either posts as `FrankRay78`. Those two accounts are the review's authors here, and no other: a follow-up round counts only their marked reviews as rounds, and each workflow's own post-condition counts only `github-actions[bot]`'s. The repository is public, so anyone can post a review carrying the round marker, and counting a stranger's would spend a round or reach the cap on their say-so.

## Severity

- **Major** includes a breach of a codebase rule in `CONVENTIONS.md` → *Test-driven development*, *Testing*, *Acceptance criteria*, *Code quality*, *Dependencies*, *Public API and breaking changes* or *Commit messages*, or of a product principle `CLAUDE.md` → *Product Principles* states.
- **Minor** includes a comment that breaks the comment rule `CONVENTIONS.md` → *Code quality* states. It is Minor despite sitting under *Code quality* in the Major bullet above. Report it only against a comment the pull request writes or edits; the rule does not ask for a sweep of the comments around it.

## What not to flag

- Anything a CI check already gates here — build and tests, traceability (`scripts/traceability-check.sh`), issue link — unless the check itself is what the PR breaks. All five fixed-name checks, `issue-link` among them, are required checks in the `Main CI/CD` ruleset.
- Breaking changes, stated in the pull request or not. While NetPace is pre-1.0 they need no approval or deprecation period (`CONVENTIONS.md` → *Public API and breaking changes*).
- The absence of a "this option was removed" message for a removed or renamed option. While NetPace is pre-1.0 that message is a preference (`CLAUDE.md` → *Product Principles*), never a gap.

## Risk tier

- A changed snapshot (`src/NetPace.Console.Tests/Expectations/*.verified.txt`) is never Low: a snapshot is a user-visible contract, and a changed one means the output changed. It is Medium at least.
- **High** includes logic in server selection or measurement — server screening, the latency probe and the download and upload measurement, written once in `src/NetPace.Core/SpeedTestProviderBase.cs` and supplied with its provider specifics under `src/NetPace.Core/Clients/`, which [`docs/architecture/server-screening-and-measurement.md`](docs/architecture/server-screening-and-measurement.md) describes.

## Always a person

- anything under `.github/` or `scripts/`
- the release and publish pipeline, including `docs/RELEASING.md`
- `src/Directory.Packages.props`, and package-reference changes in project files

## Contracts

What a user, a script or a `NetPace.Core` consumer touches directly: a CLI option, an exit code, a CSV or JSON field, a public `NetPace.Core` member. A changed contract must update the documents `CONVENTIONS.md` → *Documentation* names for it. Code that breaks `CONVENTIONS.md` → *Code quality* → *Trim and AOT safety* is a finding, not a contract change.

## Context to load

`CLAUDE.md` and `CONVENTIONS.md` always, and the convention docs `CLAUDE.md` points to for the layers the PR touches: `docs/conventions/csharp-style.md` for `.cs` files, `docs/conventions/testing.md` for tests, and [`docs/architecture/server-screening-and-measurement.md`](docs/architecture/server-screening-and-measurement.md) for server selection or measurement.

## Change map

The areas to group changed files by: the `NetPace.Core` library, the `NetPace.Console` CLI, tests and snapshots, CI workflows and scripts, the Claude harness under `.claude/`, and docs.

## Tests

A test that asserts mechanism rather than outcome breaches `CONVENTIONS.md` → *Acceptance criteria*. Console output belongs in a Verify snapshot, never in hand-rolled string matching, and no test may be skipped (`CONVENTIONS.md` → *Testing*).
