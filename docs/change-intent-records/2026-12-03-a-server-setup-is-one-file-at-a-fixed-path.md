# A Server Setup Is One File at a Fixed Path

**Intent:** Give a user a LibreSpeed or OoklaServer of their own with one download and one start. Requirements and their reasoning: [issue #579](https://github.com/FrankRay78/NetPace/issues/579).

**Behaviour:** See `USER_GUIDE.md`, *Running your own test server*.

**Constraints:** Users download `docker/servers/compose.<name>.yaml` from `main` and keep it, so the paths, the two port variables and the Compose project names are contracts. Moving or renaming one strands documented commands or running servers.

**Decisions:**

- OoklaServer's Dockerfile is inline in its Compose file. Rejected: a separate Dockerfile, which makes the setup two downloads.
- Named `compose.<name>.yaml`. Rejected: a `netpace-<name>.yaml` style, which Dependabot does not read, so the LibreSpeed pin would not be bumped.
- Project names `netpace-server-<name>`. Rejected: `netpace-librespeed`, which `docker/lab/start.sh` removes as a leftover of an earlier lab.
- Separate from `docker/lab/`. Rejected: reusing its OoklaServer Dockerfile, which turns settings off for shaped links, where a user's server stays stock.

**Date:** 2026-12-03
