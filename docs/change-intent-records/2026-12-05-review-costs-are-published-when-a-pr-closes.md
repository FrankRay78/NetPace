# Review Costs Are Published When A Pull Request Closes

**Intent:** Keep each pull request's full cost table, and gain its findings table, now that gaffer's chain sends its records to the repository instead of writing them into the description.

**Behaviour:** See [issue #644](https://github.com/FrankRay78/NetPace/issues/644) and FrankRay78/gaffer-claude#129, whose design this installs.

**Supersedes:** [2026-10-28-review-rounds-record-what-they-cost](2026-10-28-review-rounds-record-what-they-cost.md) and [2026-12-02-review-rows-are-named-by-their-caller](2026-12-02-review-rows-are-named-by-their-caller.md): the review workflows writing rows into the description, and naming follow-ups from the rows already there.

**Constraints:**

- `gaffer-record.yml`'s name and inputs, and the artifact name, are gaffer's contract.
- `gaffer-publish.yml` holds a write token, so it must never check out or run anything of the pull request's.

**Decisions:**

- Publish on `pull_request`, accepting that a pull request closed unmerged while it conflicts with main gets no tables, since GitHub starts no `pull_request` run on a conflicted pull request. Rejected: `pull_request_target`, which GitHub refuses to start on a public repository without an Actions policy; allowing it would loosen that default for one narrow case, a hazard [2026-10-18-merge-clears-issue-workflow-labels](2026-10-18-merge-clears-issue-workflow-labels.md) already declined. gaffer's own copy is being switched to match (FrankRay78/gaffer-claude#135).
- Run gaffer's `pr-record.sh` from its `main`. Rejected: a NetPace copy, which would drift from the records the chain sends.

**Date:** 2026-12-05
