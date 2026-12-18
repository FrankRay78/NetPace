# Release Credentials Need An Environment Only Main Can Use

**Intent:** Keep a workflow on any branch other than `main` from publishing a release or reading a release credential, since the agent's token can push a branch carrying its own workflow.

**Behaviour:** See [issue #687](https://github.com/FrankRay78/NetPace/issues/687) and `docs/RELEASING.md`, *Release credentials*.

**Constraints:**

- nuget.org trusts a workflow file by name and issues a key to any run of it, so moving secrets alone does not close the NuGet route; the policies must require the environment.
- The NuGet publishes start through `workflow_run`, which runs on `main`, so a job's ref is never the tag.
- A new job that reads a release credential or logs in to NuGet must name its environment, or it gets an empty secret or no key.

**Decisions:**

- Two environments: `release-credentials` for the Homebrew and winget tokens, `nuget-publish` for NuGet. Rejected: one for all three, since a NuGet job needs no token and a token job needs no key.
- `nuget-publish` limited to `main`. Rejected: limiting it to release tags, which would refuse every publish.
- Keep `NUGET_USER` a repository secret. Rejected: moving it, since it names an account and grants nothing.

**Date:** 2026-12-18
