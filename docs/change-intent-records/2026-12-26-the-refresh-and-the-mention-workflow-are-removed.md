# The Refresh, The Mention Workflow And The PR-Creation Test Run Are Removed

**Intent:** Leave less to understand, secure and keep working around the parts of the pipeline the maintainer uses.

**Behaviour:** See [issue #711](https://github.com/FrankRay78/NetPace/issues/711).

**Constraints:** The three rulesets stay. They bound writers other than the removed workflow, including the Claude GitHub App, which is still installed with write access.

**Decisions:**

- Remove the refresh of open pull requests. Rejected: keeping it. Most recent runs found nothing to do, it passed over all but the lowest pull request of a stack, and it was the most complicated automation here, holding a token that could push to pull request branches. A behind branch is now brought level by hand.
- Remove the `@claude` workflow. Rejected: keeping it. Its use had all but stopped, and it was the most powerful agent in CI.
- Remove the build-and-test hook on `gh pr create`. Rejected: keeping it. It repeated the run `/gaffer:verify` had just made and could not block; the required `build` check gates the merge.

**Supersedes:** [A refresh pushes with a credential only main can read](2026-12-06-a-refresh-pushes-with-a-credential-only-main-can-read.md) — the whole record. [CI agents reach neither config nor credentials](2026-12-01-ci-agents-reach-neither-config-nor-credentials.md) — what it says of the `@claude` workflow only; its decisions on the review workflows stand.

**Date:** 2026-12-26
