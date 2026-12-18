# CI Agents Reach Neither Config Nor Credentials

**Intent:** In the pull request review workflows, nothing PR text, an issue or a reviewer's reply can get the agent to do may write a file a later command reads as config, git's above all, nor reach the long-lived `CLAUDE_CODE_OAUTH_TOKEN`. The `@claude` mention workflow holds neither: its token is bounded by three rulesets, not its deny rules: `Main CI/CD`, `Only the maintainer merges into main` and `Only the maintainer pushes tags`. They leave merging and tagging to the Repository admin role, so the app can push a branch but cannot merge it or push a tag to start a release. The release credentials sit in environments only `main` may deploy to, so a branch the agent pushes cannot read them. The token is not fully bounded: such a branch can still read `CLAUDE_CODE_OAUTH_TOKEN` and `GAFFER_STATS_APP_KEY`, an accepted risk because the review and close-record workflows use them on pull request branches and a leak ships no release.

**Behaviour:** See FrankRay78/gaffer-claude#71, FrankRay78/gaffer-claude#98, FrankRay78/gaffer-claude#101 and FrankRay78/gaffer-claude#102, which harden gaffer's copies of these workflows in step, and NetPace issue #613 for what differs here.

**Constraints:** Since claude-code-action started agents in auto mode, a safety review can pass any command no rule covers, so an allowlist alone is a floor. Nothing bounds what an allowed call may *read*: `gh api -F body=@<path>` posts any file the runner user can read. The Read tool runs in Claude's own process, so the subprocess scrub does not cover it. Ubuntu's runner image blocks the unprivileged user namespace bubblewrap needs. On a dispatch the action restores nothing from the base branch.

**Decisions:**

- Reviews in `default` mode, which loses them nothing. Rejected for `@claude`: it would stop it running the tests and scripts, so it keeps auto mode, with deny rules on the plain spellings of the riskiest commands.
- Load user settings only. Rejected: the default, which merges the project's `.claude/settings.json`, written for a person at a terminal, into the reviews' allowlist.
- Scrub the token from every subprocess, sandbox each one, and deny `Read(//proc/**)`, at the cost of an `apt-get install` per run. Rejected: trusting the allowlist, which bounds writes only.
- Count only `github-actions[bot]`'s and `FrankRay78`'s marked reviews as rounds. Rejected: counting every marked review — the repository is public, so a stranger's would spend a round or satisfy a post-condition.
- Pin the action to a commit. Rejected: `@v1`, which moves under reasoning that rests on what the action does today.
- Re-run a review from the Actions tab. Rejected: keeping `workflow_dispatch`.

**Date:** 2026-12-01
