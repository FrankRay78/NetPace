# A Refresh Pushes With A Credential Only Main Can Read

**Intent:** Keep the maintainer's other open pull requests mergeable after every merge, without giving the agent that resolves conflicts, or a workflow on any other branch, a credential that can push.

**Behaviour:** See [issue #642](https://github.com/FrankRay78/NetPace/issues/642) and FrankRay78/gaffer-claude#130, whose `chain/refresh-pr.sh` splits the refresh into a merge half and a push half.

**Constraints:** A push under a workflow's own `GITHUB_TOKEN` starts no workflows, so the required checks would never run on it.

**Decisions:**

- Push with the maintainer's fine-grained token, in an environment only `main` may deploy to, named by the push job alone. Rejected: the `@claude` app's token, which no environment keeps from other branches.
- Post the comment with the job's own token, so the push token needs no pull-request write. Rejected: commenting as the maintainer, whose comments a mention workflow trusts.
- Give the token workflow write, and refuse in the push job a resolution that changes a workflow file (`scripts/refresh-guard.sh`). Rejected: no workflow write, since main's own workflow changes would then fail the push.
- Select by how far a head is behind main. Rejected: `mergeStateStatus`, which GitHub works out lazily and reports as `BLOCKED` while a required check runs.

**Date:** 2026-12-06
