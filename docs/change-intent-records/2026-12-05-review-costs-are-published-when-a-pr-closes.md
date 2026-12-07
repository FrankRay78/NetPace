# Review Costs Are Published When A Pull Request Closes

**Intent:** Keep each pull request's full cost table, and gain its findings table, now that gaffer's chain sends its records to the repository instead of writing them into the description.

**Behaviour:** See [issue #644](https://github.com/FrankRay78/NetPace/issues/644) and FrankRay78/gaffer-claude#129, whose design this installs.

**Supersedes:** [2026-10-28-review-rounds-record-what-they-cost](2026-10-28-review-rounds-record-what-they-cost.md) and [2026-12-02-review-rows-are-named-by-their-caller](2026-12-02-review-rows-are-named-by-their-caller.md): the review workflows writing rows into the description, naming follow-ups from the rows already there, and the old reason for their shared concurrency group.

**Constraints:**

- `gaffer-record.yml`'s name and inputs, and the artifact name, are gaffer's contract.
- `gaffer-publish.yml` holds a write token and runs as the pull request has it, so it skips forks and must never check out or run anything else of the pull request's.

**Decisions:**

- Publish on `pull_request`, accepting that a pull request closed unmerged while conflicting with main gets no tables. Rejected: `pull_request_target`, which GitHub refuses to start on a public repository without an Actions policy, and which [2026-10-18-merge-clears-issue-workflow-labels](2026-10-18-merge-clears-issue-workflow-labels.md) declined as a standing hazard. This departs from gaffer's documented trigger; FrankRay78/gaffer-claude#135 tracks aligning it.
- Run gaffer's `pr-record.sh` from its `main`. Rejected: a NetPace copy, which would drift from the records the chain sends.

**Date:** 2026-12-05
