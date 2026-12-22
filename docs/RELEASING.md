# Releasing NetPace

This document describes the release pipeline that runs when a semver tag is pushed: it tests the tagged commit, builds, runs and attaches downloadable artifacts to a GitHub Release, then publishes the `NetPace` .NET tool package and the `NetPace.Core` library package to NuGet, and — for a stable `MAJOR.MINOR.PATCH` tag only — submits an updated winget package for Windows users and pushes an updated Homebrew formula for macOS and Linux users.

## Release gating

Nothing is published anywhere, archives or NuGet, unless both the test suite and the vulnerable-package check pass on the tagged commit, and the test suite passes on every Windows and macOS runner a release builds on.

1. `release-binaries.yml` starts with a `gate` job, which calls `dotnet.yml`: the same job that runs on a pull request, so the same tests and the same vulnerable-package check over the same packages. That job runs on Linux alone.
2. A `test-platforms` job then runs the .NET test suite (`dotnet test src`) on each Windows and macOS runner in the release matrix: `windows-latest`, `windows-11-arm`, `macos-15-intel` and `macos-latest` (*Runner per RID*). The Windows runners leave out the tests in the `UnixFileModes` category, which drive Unix file modes and fail there by design. A test that fails on any of them stops the release before any archive is built, because every build entry needs both `gate` and `test-platforms`. The pull request workflow does not run on those platforms, so this is where a Windows-only or macOS-only regression is first caught. It lists the four runners itself, so a runner added to or retired from the build matrix is changed here too.
3. Every archive is then built and run (*Smoke-test contract*). `attach-to-release` needs every entry, so one archive that fails to run means none is attached.
4. `publish-nuget.yml` and `publish-tool.yml` start only when that run succeeds, through `workflow_run`. Each checks out the release tag, stops unless it still points at the commit the release run tested, and takes the version from it. Prereleases publish like any other release.

A `workflow_run` trigger matches `release-binaries.yml`'s `name:` verbatim and runs the triggered workflow's copy on `main`, not the one at the tag. Renaming the binary release silently stops both publishes, so change them together.

## Release matrix

Each tag produces one archive per filled cell of the matrix below — currently 13 (7 Native AOT plus 6 self-contained). Every RID but `linux-arm` fills both cells; `linux-arm` is native-only, so its row has one.

| Runtime ID | Self-contained | Native AOT |
|------------|----------------|------------|
| `win-x64` | `netpace-{ver}-win-x64-standalone.zip` | `netpace-{ver}-win-x64-aot.zip` |
| `win-arm64` | `netpace-{ver}-win-arm64-standalone.zip` | `netpace-{ver}-win-arm64-aot.zip` |
| `linux-x64` | `netpace-{ver}-linux-x64-standalone.tar.gz` | `netpace-{ver}-linux-x64-aot.tar.gz` |
| `linux-arm64` | `netpace-{ver}-linux-arm64-standalone.tar.gz` | `netpace-{ver}-linux-arm64-aot.tar.gz` |
| `linux-arm` | — | `netpace-{ver}-linux-arm-aot.tar.gz` |
| `osx-x64` | `netpace-{ver}-osx-x64-standalone.tar.gz` | `netpace-{ver}-osx-x64-aot.tar.gz` |
| `osx-arm64` | `netpace-{ver}-osx-arm64-standalone.tar.gz` | `netpace-{ver}-osx-arm64-aot.tar.gz` |

There is no framework-dependent archive. Someone with the .NET SDK installs the tool package instead.

## Naming convention

`netpace-{version}-{runtime-id}-{variant}.{archive-format}`

- `version` — semver tag (e.g. `0.6.0`), no `v` prefix.
- `runtime-id` — .NET RID (`win-x64`, `linux-arm64`, …).
- `variant` — `standalone` (self-contained) or `aot` (native AOT).
- `archive-format` — `.zip` for Windows, `.tar.gz` everywhere else.

## Runner per RID

Both variants of a RID build and run on the same runner.

| RID | Runner | Rationale |
|-----|--------|-----------|
| `linux-x64` | `ubuntu-latest` | Native x64 host — no cross-compile toolchain needed. |
| `linux-arm64` | `ubuntu-24.04-arm` | Native ARM64 host — AOT cross-compilation is fragile, smoke test must run natively. GitHub-hosted ARM64 runners became free for public repos in January 2025. |
| `linux-arm` (AOT only) | `ubuntu-latest` | The one deliberately cross-compiled target. GitHub hosts no 32-bit ARM runner, and its ARM64 runners do not execute ARM32 code, so this one is built on x64 against a Debian 12 armhf sysroot and checked under emulation. See *32-bit ARM Linux cross-compilation*. |
| `win-x64` | `windows-latest` | Native x64 host — no cross-compile toolchain needed; `windows-latest` ships MSVC v143 and the Windows 11 SDK pre-installed. |
| `win-arm64` | `windows-11-arm` | Native ARM64 host — AOT cross-compilation across architectures is fragile, smoke test must run natively. `windows-11-arm` runners became free for public repos in April 2025. |
| `osx-x64` | `macos-15-intel` | Native Intel host. Building `osx-x64` on an Apple silicon runner would leave the smoke test depending on Rosetta. `macos-15-intel` is GitHub's last x86_64 macOS image, supported until around August 2027 — see *When the Intel Mac runner retires*. |
| `osx-arm64` | `macos-latest` | Native Apple silicon host. Hosted Mac runners are free for public repos. |

Native AOT cannot be cross-compiled across operating systems — `dotnet publish` errors out with `Cross-OS native compilation is not supported`. Hence the per-RID native runners on Linux, Windows and macOS. A self-contained publish could be cross-built, but its archive could not then be run, which is why `standalone` uses the same runners. Splitting the two Mac RIDs across two runners is the smoke test's doing rather than the compiler's. Crossing architectures within one operating system is a different matter and does work; `linux-arm` is the only target that relies on it, because no hosted 32-bit ARM runner exists. Every other target builds on its own architecture, so its smoke test needs no emulator.

Every `build-cross-platform` entry guards the runner it landed on: `RUNNER_OS` and `RUNNER_ARCH` must both match the RID. Architecture matters because an x64 binary also runs on the ARM64 Windows and Apple silicon runners, by emulation, so a wrong `runs_on` there would pass the smoke test. `uname -m` is not used because it reports the shell's architecture. `linux-arm` is pinned to an x64 runner, because its cross-toolchain step assumes one.

### 32-bit ARM Linux cross-compilation

`linux-arm` is the only target not built on its own architecture, because none of GitHub's hosted runners is a 32-bit ARM machine and the ARM64 runners do not execute ARM32 code. Cross-compiling across architectures within one operating system does work, unlike across operating systems, so the job builds on `ubuntu-latest` with three additions:

- `clang` and `lld`, installed by apt. The AOT toolchain's link command passes `--target=armv7-linux-gnueabihf`, which the runner's default `gcc` rejects outright, and its `ld.bfd` is configured for x86 alone and refuses the ARM emulation mode. `lld` is multi-target and accepts both, selected with `-p:LinkerFlavor=lld`.
- `binutils-arm-linux-gnueabihf`, because `StripSymbols` defaults to true on Linux and the binary is stripped with the target's `objcopy`, named by `-p:ObjCopyName=arm-linux-gnueabihf-objcopy`.
- A **Debian 12 (Bookworm) armhf sysroot**, named by `-p:SysRoot=`. It is assembled in the job by running `apt-get install libc6-dev libgcc-12-dev zlib1g-dev` inside a `debian:12` armhf container under QEMU, then `docker export`ing the result. The step asserts that the sysroot holds `libc.so` and `crtbeginS.o` before the publish, so a drifting package set fails where the cause is still visible rather than pages later in the linker.

**The sysroot sets the oldest system the binary starts on**, which is why it is Debian 12 rather than the armhf packages on the Ubuntu runner's own ports: Bookworm carries glibc 2.36, and a binary linked against Ubuntu's much newer glibc would not start on a Bookworm board at all. Raspberry Pi OS Bookworm is therefore NetPace's floor for these devices, and `INSTALLATION.md` states it. Moving the floor means changing the container tag in both the sysroot step and the smoke test, which must stay the same distribution, the `libgcc-N-dev` package to the one that distribution ships, the `12` in the `crtbeginS.o` probe path, and the floor `INSTALLATION.md` states.

ARMv6 boards (the original Raspberry Pi 1, Pi Zero and Pi Zero W) are out of reach because .NET does not support ARMv6, and musl-based 32-bit systems because the release has no musl target on any architecture.

The alternatives weighed and rejected, for the sysroot and for the linker, are in CIR [`2026-11-11-arm32-linux-is-cross-compiled-against-bookworm`](change-intent-records/2026-11-11-arm32-linux-is-cross-compiled-against-bookworm.md).

### When the Intel Mac runner retires

`macos-15-intel` has an announced end of life. When it goes:

- **AOT:** drop the `osx-x64` AOT archive and the `osx-x64` entry from `pack-native` in `publish-tool.yml`, and move `NetPace.osx-x64` back to a framework-dependent cross-pack in the `publish` job (the form it had before macOS AOT). The changes reach `scripts/homebrew-formula.sh` too, which requires that archive, the size check in `attach-to-release`, which expects an AOT archive for every RID in its loop, the check in `publish-tool.yml` that every RID package is Native AOT, and `homebrew-publish.yml`, which installs on `macos-15-intel`.
- **Standalone:** keep the `osx-x64-standalone` download, built and checked under Rosetta on an Apple silicon runner; the runner guard then expects `macOS ARM64` for it. If Rosetta is unavailable there, drop the archive rather than ship one that is never run.

Intel Mac users keep a working `dotnet tool install` and, while Rosetta is available to check it, the `standalone` archive; they lose the `-aot` download and `brew install`, and the tool no longer starts without a .NET runtime.

## Smoke-test contract

Every archive is run before the release is published. Each build job runs two local-only commands against the freshly extracted archive on its own runner. Both MUST exit `0` for the job to succeed; non-zero exit aborts the release.

```bash
./netpace --version
./netpace --help
```

The binary is named `netpace` in every variant. On Windows the binary is `netpace.exe`; on Linux/macOS it is `netpace`.

The `linux-x64` and `linux-arm64` `standalone` archives run their two commands inside a stock `debian:12` container instead of on the runner, whose image carries libraries a bare system lacks. Both are published with `InvariantGlobalization=true`: without it, a self-contained build aborts on start where `libicu` is not installed. These two commands do not use HTTPS, so they do not show that OpenSSL or CA certificates are present; a stock `debian:12` has neither, and a speed test needs both.

`linux-arm` is the one emulated exception to "on its own platform". Its two commands run inside a stock `debian:12` armhf container under QEMU, registered earlier in the same job. The container is deliberately stock and deliberately Bookworm: running there asserts that the binary starts on a base Debian 12 install. Both commands MUST still exit `0`, and the container's exit code is the step's. That the binary is 32-bit ARM is asserted separately, from its ELF header before the container runs, because passing inside an armhf rootfs is weaker evidence than it looks: a host-targeted binary fails there only for want of its interpreter, which a statically linked one would not need. Emulation is not hardware either, since QEMU accepts a wider instruction set than a real ARMv7 board, so a board-only failure remains possible.

## macOS code signing

No macOS binary is signed with an Apple Developer ID or notarised. Apple silicon requires native code to be at least ad-hoc signed, which Apple's linker does by default, so the binaries run — but a `-aot` or `standalone` archive downloaded through a browser carries the quarantine flag and raises the usual Gatekeeper warning. Files laid down by `dotnet tool install` carry no quarantine flag, so the tool-package path is unaffected.

## Archive-contents contract

Every release archive contains **exactly one entry** — the executable, named `netpace.exe` on Windows and `netpace` elsewhere.

The "Create archive" workflow step uses a **whitelist** approach: it archives the binary by name (`netpace.exe` on Windows, `netpace` elsewhere) rather than zipping/tarring the entire publish directory. All variants are designed to produce a single binary — `-p:PublishSingleFile=true` for non-AOT, native AOT for the AOT variants — but the publish directory also contains toolchain by-products that must not ship to end users:

- `NetPace.Core.xml` — emitted because `NetPace.Core.csproj` sets `<GenerateDocumentationFile>true</GenerateDocumentationFile>` for NuGet consumers. Removed from publish output by the `ExcludeDocXmlFromPublish` target in `NetPace.Console.csproj`, which the whitelist then makes moot for archives.
- `netpace.dbg` (Linux) / `netpace.pdb` (Windows) / `netpace.dSYM` (macOS, a folder rather than a file) — the native symbols the AOT toolchain emits beside the binary. `NetPace.Console.csproj` sets `<CopyOutputSymbolsToPublishDirectory>false</CopyOutputSymbolsToPublishDirectory>` for AOT publishes, so it no longer reaches the publish directory at all. That matters beyond the archives: the AOT publish directory is also what the RID-specific tool package is packed from, and no whitelist filters that — they are roughly twice the size of the binary, and would otherwise make every native tool package about two and a half times its packed size. The AOT targets copy them in *after* `Publish` has run, so a publish-output filter cannot reach them; suppressing the copy is the only lever.

Archiving by name keeps the release contract immune to whatever the next toolchain version decides to emit alongside the binary — no per-extension scrub logic to maintain. The `tar` invocation sets `COPYFILE_DISABLE=1` for the same reason: Apple's `tar` otherwise serialises a file's extended attributes into a sibling `._netpace` member, which would add a second entry on the macOS runners alone. GNU `tar` ignores the variable.

A "Verify archive contents" step asserts both invariants on every archive before upload as a safety net — exactly one entry, carrying the expected name — by comparing the archive listing against that name; non-zero exit aborts the release. It also catches a silent build failure that produced no binary. Asserting the name, not just the count, is what gates the lowercase command name on the case-insensitive Windows runners, where the archiver resolves a differently-cased binary and would otherwise ship it under that name. The Windows archives are listed here, and extracted by the smoke test, with the same `7z` that creates them. `unzip` is not used because the Windows runner images do not reliably carry it.

`<DebugType>embedded</DebugType>` in both `NetPace.Console.csproj` and `NetPace.Core.csproj` is still set as belt-and-braces — it embeds portable PDBs inside the assembly so the publish directory has no managed `.pdb` side files even for local `dotnet publish` invocations.

End-user CLI binaries don't ship symbols — maintainers reproduce locally with their own debug build. If customer crash-dump symbolication is ever needed, push symbols to a workflow artefact rather than into the user-facing archive.

## Size-assertion contract

The `attach-to-release` job validates one relative size invariant before attaching any archive to the release: for every RID with a self-contained archive, `aot < self-contained`. A failure fails the entire release job; no archives are attached.

`linux-arm` is native-only, so there is no standalone archive to measure it against and it sits outside that invariant. It is not thereby unchecked: a step of its own asserts the `linux-arm` AOT archive is present, and fails the release if it is not, so a build that quietly produced nothing cannot publish a release missing the 32-bit ARM download. A separate step rather than the loop's own missing-artifact branch, because what is being checked is different: the archive is named exactly and held to a size floor, there being no standalone archive to compare it against.

## winget package

NetPace is published to the Windows Package Manager community repository ([`microsoft/winget-pkgs`](https://github.com/microsoft/winget-pkgs)) as `FrankRay78.NetPace`, with the moniker `netpace` so that `winget install netpace` resolves. The identifier and the moniker are what users type, so both are contracts — changing either breaks every script that installs NetPace.

The package is a **zip manifest with a portable nested installer**: it wraps the existing `netpace-{ver}-win-{x64|arm64}-aot.zip` release archives, one installer node per architecture, with `NestedInstallerType: portable`, `RelativeFilePath: netpace.exe` and `PortableCommandAlias: netpace`. That alias is what puts `netpace` on the user's path without an installer and takes it off again on uninstall. There is no MSI or EXE setup program, and the self-contained Windows builds are not offered through winget — the native AOT archive only.

**The submission is automated.** `.github/workflows/winget-submit.yml` runs `wingetcreate update` against the published release and opens a pull request on `microsoft/winget-pkgs`. Acceptance into that repository is reviewed by Microsoft's moderators and is outside this project's control; everything up to the pull request is hands-off.

| Decision | Why |
|----------|-----|
| Its own workflow, not a job in `release-binaries.yml` | Submitting to someone else's repository under the maintainer's personal credentials is a different function from building binaries, and must not be able to fail a release that built and published correctly. |
| Triggered by `release-binaries.yml` completing, not by the tag push | The submission reads installer URLs off the published release, and the archives do not exist until that workflow has attached them. The trigger matches that workflow's `name:` verbatim, so renaming it silently disables winget submission — no run, nothing red, and no issue raised. Change the two together. |
| Not triggered by `release: published` | The GitHub Release is created first and the archives arrive afterwards, so that event fires before there is anything to read. |
| `windows-latest` runner | `wingetcreate` is a Windows executable and hashes each archive it is given. |
| `wingetcreate` taken at `latest`, not pinned | It tracks the manifest schema the community repository currently accepts; a pinned older build starts being rejected the next time that schema moves. |

**Installer URLs come off the release, never from string concatenation.** `scripts/winget-release-assets.sh` reads the release's own asset list and emits one `<url>|<architecture>` argument per installer, failing if either Windows AOT archive is absent and printing nothing at all when it does. An archive GitHub never finished receiving counts as absent, so a stranded upload cannot become a URL that 404s either. A release missing an archive therefore stops before the submission, rather than producing a manifest whose download URL 404s for every user who installs it.

**Only a `MAJOR.MINOR.PATCH` tag is submitted**, because `release-binaries.yml` builds on every `X.Y.Z` and `X.Y.Z-suffix` tag and creates the GitHub Release itself — so a release candidate reaches the submission behind a perfectly green release run. The workflow skips any other tag cleanly, with a notice and no issue raised, since it is not a release and a failure report would be a false alarm. The resolver refuses one too, as a second line of defence and for a version given by hand: a `refs/tags/` prefix, a `v` prefix and a prerelease suffix are all rejected by name, and fail the run. That matters because submitting one publishes it to every `winget upgrade` as the current NetPace, and only a moderated pull request upstream can take it back. Its behaviour is gated by `scripts/winget-release-assets.tests.sh`, which `shell-tests.yml` discovers and runs on every pull request.

Each URL carries its architecture explicitly, so the submission never depends on `wingetcreate` inferring `x64` from `arm64` by pattern-matching the archive name.

**The manifest's `PrivacyUrl` is `https://github.com/FrankRay78/NetPace/blob/main/PRIVACY.md`.** The community repository's policy 1.5.1 requires a privacy policy of any package that reads personal information, and NetPace reads the hostname and local IP address for CSV and JSON output. `wingetcreate update` carries the field forward from the merged manifest, so it is set once, by hand, in the first submission. That makes the file's path a contract: moving or renaming `PRIVACY.md` breaks the published manifest's link and nothing here would notice, so change the two together.

### One-off setup

Two things must exist before the automation can run. Both are one-time; neither repeats per release. There is no fork to create — `wingetcreate` forks `microsoft/winget-pkgs` to the token owner's account itself on first submission, and pushes its branch there.

1. **A secret `WINGET_PKGS_TOKEN` of the `release-credentials` environment** (*Release credentials*), not a repository secret, holding a GitHub personal access token with the `public_repo` and `workflow` scopes, owned by the maintainer and set to expire in one year. To renew it, generate a replacement with the same scopes, replace the environment secret and revoke the old token. `workflow` is there because `wingetcreate` syncs the fork with `microsoft/winget-pkgs` before it submits, and GitHub refuses a token without that scope when the sync brings in changes to upstream's own workflow files. It must be a **classic** token; `wingetcreate` does not support fine-grained tokens, which is not something the workflow can detect — the secret is present, so the run proceeds and fails later at the submit step. It cannot be `GITHUB_TOKEN`, which has no access to another repository. The workflow fails on the missing secret before downloading or submitting anything, rather than skipping — a skip would report a release as published to winget when nothing was sent. A token that has expired is not missing, so the run proceeds and fails at the submit step.
2. **The first manifest, submitted by hand.** `wingetcreate update` can only move an existing manifest forward; it cannot create one. Run `wingetcreate new` interactively on a Windows machine against both Windows AOT archive URLs of a published release and answer the nested-installer prompts with the values in *winget package* above. When asked whether to modify the optional default-locale fields, answer yes and set `Moniker: netpace` and `PrivacyUrl` (*winget package* above) — neither is among the installer prompts, and a manifest submitted without them carries neither into every later release. Then submit. Once that pull request is merged, every subsequent release is automated.

### If a submission fails or is rejected

A failed submission **raises a GitHub issue** titled `winget submission failed for <version>`, linking the run. This exists because a `workflow_run`-triggered failure emails nobody: the run goes red in the Actions tab and otherwise passes silently. Treat the issue as the signal that `winget upgrade` will not reach that release.

To retry, run the **Submit winget Package** workflow manually from the Actions tab and give it the version to submit. It takes the same path as the automatic run, so a transient failure usually clears on a second attempt.

One failure does not clear by retrying: `The forked repository could not be synced with the upstream commits`. Check that the token has the `workflow` scope (*One-off setup* above), which can be added to a classic token without changing its value. Then sync the fork by hand, from a `gh` login that has the scope too, and retry:

```bash
gh repo sync <token-owner>/winget-pkgs --source microsoft/winget-pkgs --branch master
```

A rejection is different from a failure: the pull request was opened and the moderators declined it, so no issue is raised here and the feedback is on the pull request in `microsoft/winget-pkgs`. Address it there — amend the pull request rather than re-running the workflow, since a fresh submission for the same version collides with the open one. The exception is a manifest-schema change, which amending cannot fix: close the rejected pull request first, then re-run the workflow, which picks up a newer `wingetcreate`. The other common cause is a validation failure against the installer itself; NetPace's Windows binaries are not code-signed, which is accepted by the community repository but can surface as a SmartScreen warning for users.

The GitHub Release and its archives are unaffected by any of this. A winget submission that never lands costs Windows users the one-line install for that version; it does not hold back the release.

## Homebrew tap

NetPace is published to a project-owned Homebrew tap, the repository [`FrankRay78/homebrew-tap`](https://github.com/FrankRay78/homebrew-tap), as a formula named `netpace`. Homebrew strips the `homebrew-` prefix from a tap's repository name, so users install with `brew install FrankRay78/tap/netpace`. The tap name and the formula name are both what users type, so both are contracts — renaming either breaks every script that installs NetPace this way.

It is a **tap rather than homebrew-core** because Homebrew's main repository requires formulae to build from source ([Acceptable Formulae](https://docs.brew.sh/Acceptable-Formulae)), and NetPace ships prebuilt binaries. It is a **formula rather than a cask** because a cask applies macOS's download quarantine flag and a formula does not, so the formula is what lets an unsigned macOS binary start without the user clearing a Gatekeeper warning.

The formula covers **four platforms — macOS and Linux, each on x64 and ARM64 — and offers the Native AOT archive on all of them**: `netpace-{ver}-{osx|linux}-{x64|arm64}-aot.tar.gz`. The standalone builds are not offered through Homebrew. Each archive holds exactly one entry (*Archive-contents contract*), so the formula's install step is `bin.install "netpace"` and nothing else. Offering AOT on macOS departs from the acceptance criteria that asked for the standalone build there, which were written before macOS had an AOT archive — see [`docs/change-intent-records/2026-10-21-homebrew-tap-ships-the-aot-archives.md`](change-intent-records/2026-10-21-homebrew-tap-ships-the-aot-archives.md).

**The formula is generated, never hand-edited.** `scripts/homebrew-formula.sh <version>` renders `Formula/netpace.rb` from the published release: it reads each archive's URL off the release's own asset list, and takes each `sha256` over the bytes that URL actually serves. Nothing is printed unless all four platforms resolve and all four checksums compute, so a release missing an archive stops before the tap changes rather than producing a formula that installs on some platforms and fails on the rest. A stranded upload counts as absent, so an archive GitHub never finished receiving cannot become a URL that 404s. Its behaviour is gated by `scripts/homebrew-formula.tests.sh`, which `shell-tests.yml` discovers and runs on every pull request. The file it writes carries a do-not-edit header, because every release overwrites it.

**The push is automated.** `.github/workflows/homebrew-publish.yml` renders the formula, installs it on a runner for three of the four platforms it covers (*Linux checked on x64 only*, below), and only then pushes it to the tap.

| Decision | Why |
|----------|-----|
| Its own workflow, not a job in `release-binaries.yml` | Pushing to another repository under a token the maintainer holds is a different function from building binaries, and must not be able to fail a release that built and published correctly. A tap failure shows as its own red run. |
| Triggered by `release-binaries.yml` completing, not by the tag push | The formula is rendered from the archives on the published release, and they do not exist until that workflow has attached them. The trigger matches that workflow's `name:` verbatim, so renaming it silently disables the tap update — no run, nothing red, and no issue raised. Change the two together. |
| Not triggered by `release: published` | The GitHub Release is created first and the archives arrive afterwards, so that event fires before there is anything to read. |
| Install-before-push | Nothing downstream of the push would catch a bad formula: the tap has no CI of its own, and the first report would be a user's failed `brew install`. The URLs and checksums in the pushed formula are therefore ones that have actually been installed from, on three of its four platforms (`linux-arm64` is not, below). The two macOS RIDs get a runner each for the same reason `release-binaries.yml` splits them (*Runner per RID*) — an Apple silicon runner would leave the `osx-x64` entry unverified. The formula is installed through a throwaway local tap (`brew tap-new --no-git local/verify`), not from its file path: from Homebrew 5.0.0 `brew install ./netpace.rb` is refused unless `HOMEBREW_DEVELOPER` is set, which changes other behaviour too. |
| Linux checked on x64 only | Homebrew is pre-installed on GitHub's x64 Ubuntu images but not dependably on the ARM64 ones, so adding that runner would turn every release's tap update red for want of `brew` rather than for anything wrong with the formula. The `linux-arm64` entry is structurally identical to the `linux-x64` one that is checked, and its URL and checksum come off the release and the bytes it serves either way. Revisit if GitHub's ARM64 Linux images gain Homebrew. |
| `netpace --version` asserted against the tag | A formula that installed another version's archive would otherwise reach users as a successful upgrade that changed nothing. |
| `brew uninstall` checked on the same install | Taking the command back off the path is part of what the tap promises, and it costs one step on an install that already exists. |
| Commits nothing when the formula is unchanged | Keeps a manual retry of an already-published version a no-op. `git commit` fails on an empty commit, which would raise a failure issue for a tap that is in fact correct. |
| Never pushes an older version over a newer one | A retry of a superseded release, or a re-run of an old tag's `release-binaries.yml` run, would otherwise hand every `brew install` the older NetPace with nothing red. The push step reads the `version` the tap already carries and skips with a warning when the rendered one sorts lower — a skip, not a failure, because the tap is already ahead and correct. The push job runs in one `concurrency` group, so two releases close together queue rather than race their pushes; the group is on the job, not the workflow, so prereleases and failed builds never queue. A release run that turns out to have nothing to push — a retry of a version the tap already carries, or a superseded one — can still displace a waiting push; the displaced push raises an issue rather than vanishing. |

**Only a `MAJOR.MINOR.PATCH` tag is published**, because `release-binaries.yml` also builds on release-candidate tags — so a candidate reaches the tap behind a perfectly green release run. The workflow skips a prerelease tag cleanly, with a notice and no issue raised, since it is not a release and a failure report would be a false alarm. A ref of neither shape fails the run instead of skipping: `release-binaries.yml` triggers only on `[0-9]+.[0-9]+.[0-9]+` and `[0-9]+.[0-9]+.[0-9]+-*`, so anything else means the tag was not where the workflow reads it, and skipping would leave the tap silently a version behind with nothing red and no issue. The generator refuses a bad version too, as a second line of defence and for a version given by hand: a `refs/tags/` prefix, a `v` prefix and a prerelease suffix are all rejected by name, and fail the run. That matters because pushing one publishes it to every `brew upgrade` as the current NetPace.

### One-off tap setup

Three things must exist before the automation can run. All are one-time; none repeats per release.

1. **The tap repository `FrankRay78/homebrew-tap`**, public. The name must carry the `homebrew-` prefix, which is what makes `brew install FrankRay78/tap/netpace` resolve. No `Formula/` directory is needed — the workflow creates it and writes `Formula/netpace.rb` on the first automated release. The repository does need at least one commit, so create it with a README rather than leaving it bare: a repository with no commits has no default branch for the workflow to check out, and the first tap update would fail and raise an issue for a release that was otherwise fine.
2. **A secret `HOMEBREW_TAP_TOKEN` of the `release-credentials` environment** (*Release credentials*), not a repository secret, holding a fine-grained GitHub personal access token owned by the maintainer, with access to `FrankRay78/homebrew-tap` only, the `Contents` repository permission set to read and write, and a one-year expiry. To renew it, generate a replacement the same way, replace the environment secret and revoke the old token. It cannot be `GITHUB_TOKEN`, which has no access to another repository. The workflow fails on the missing secret before rendering or pushing anything, rather than skipping — a skip would report a release as published to the tap when nothing was pushed.
3. **A hand-check of the macOS binaries on real hardware.** Before the tap is announced, install it on one Intel and one Apple silicon Mac and run `netpace`. The runners prove the formula installs and the binary starts, but they are not a user's machine. If either Mac refuses to run it, stop and raise a signing issue — NetPace's macOS binaries are not signed or notarised (*macOS code signing*).

Seeding the tap by hand is not necessary: unlike the winget manifest, a formula has no upstream review and the generator creates the file as readily as it updates it. To do it anyway, run `bash scripts/homebrew-formula.sh <version> > netpace.rb` against a published release and commit the result to the tap as `Formula/netpace.rb`.

### If a tap update fails

A failed update **raises a GitHub issue** titled `Homebrew tap update failed for <version>`, linking the run. This exists because a `workflow_run`-triggered failure emails nobody: the run goes red in the Actions tab and otherwise passes silently. Treat the issue as the signal that `brew upgrade` will not reach that release.

To retry, run the **Publish Homebrew Tap** workflow manually from the Actions tab and give it the version to publish. It takes the same path as the automatic run, including the install check, so a transient failure usually clears on a second attempt and an already-published version is a no-op. Do not retry a version a newer release has already superseded — close its issue instead: the tap already carries the newer formula, and the workflow skips the older one rather than push it.

A failure in the install check is different from a transient one: the formula was rendered but did not install or did not report the right version on at least one architecture, and re-running will fail the same way. Read the failing matrix job — the release's archive for that platform is the likely cause, and a release missing an archive stops the generator with the archive named.

The GitHub Release and its archives are unaffected by any of this. A tap update that never lands costs macOS and Linux users the one-line install for that version; it does not hold back the release.

## Build-time AOT gating

- `<IsAotCompatible>true</IsAotCompatible>` is declared in both `src/NetPace.Core/NetPace.Core.csproj` and `src/NetPace.Console/NetPace.Console.csproj`. This activates the AOT/trim analyzers continuously during `dotnet build` and surfaces `IL2026`/`IL2090`/`IL3050`/`IL3056` warnings at compile time, not just at publish time.
- AOT publishes set `PublishAot=true`, which activates a conditional `<WarningsAsErrors>IL2026;IL2090;IL3050;IL3056</WarningsAsErrors>` block in `NetPace.Console.csproj`. The workflow also passes `-p:InvariantGlobalization=true`, which the Linux self-contained publishes take too (*Smoke-test contract*). `-p:PublishSingleFile=true` is **not** passed for AOT — native AOT already produces a single executable.
- `<PublishAot>` is **never** set as a static property in any csproj. AOT is opt-in via the workflow's `-p:PublishAot=true` flag; dev-machine builds remain non-AOT.
- The `linux-arm` entry additionally passes `-p:SysRoot=`, `-p:LinkerFlavor=lld` and `-p:ObjCopyName=arm-linux-gnueabihf-objcopy`, the three properties its cross-compile needs. They are appended only when the matrix RID is `linux-arm`. The RID is the condition; the `NETPACE_SYSROOT` variable the sysroot step exports is only asserted, with `${NETPACE_SYSROOT:?…}`, never used as the condition. Keyed on the variable instead, a sysroot step that stopped running would silently publish a host-targeted build rather than fail. See *32-bit ARM Linux cross-compilation* for what each one buys.

## NuGet metadata

The `IsAotCompatible=true` property on `NetPace.Core.csproj` causes `dotnet pack` to emit `[assembly: AssemblyMetadata("IsTrimmable", "True")]` into the packaged DLL — the standard .NET marker NuGet uses to surface AOT compatibility to consumers. The `publish-nuget.yml` workflow is unaffected by this property and consumes it transparently.

## NuGet package version

`publish-nuget.yml` takes the version from the tag and passes it to both steps that need it. The Build step receives `Version`, `AssemblyVersion`, `FileVersion` and `InformationalVersion`, because the compiler stamps those into `NetPace.Core.dll`. The Pack step runs with `--no-build`, so it can set only the package's own version.

**Version check**: before pushing, the `Verify packed library version` step unpacks the `.nupkg` and fails the job unless every `NetPace.Core.dll` inside reports the tag as its informational version and the tag's numeric part as its assembly and file versions (the same thing for a plain `X.Y.Z` tag — see *Prerelease tags*). Nothing is pushed to nuget.org when it fails.

**Why**: with the version passed only to Pack, the package carried the tag while the library inside kept the placeholder from `src/Directory.Build.props`, and nothing checked it.

## NetPace.Core publishes on every release

Every release tag whose binary release succeeds packs and pushes `NetPace.Core` at the tag's version, whether or not the library changed since the previous tag. Most releases change only the CLI, so most library versions are identical in content to the one before.

**Why**: the workflow used to publish only when `src/NetPace.Core/**` differed from the nearest earlier tag. That tag could be a release candidate, so a stable release tagged after an rc that carried the library's last change found no difference and never published the stable library. The diff also never saw `src/Directory.Build.props` or `src/Directory.Packages.props`, which shape the library too. Before 1.0 a version number makes no compatibility promise (`CONVENTIONS.md` → *Public API and breaking changes*), so the skip protected nothing worth the risk of a release with no library.

The GitHub Release / binary-attachment flow via `release-binaries.yml` ships every release tag too.

## .NET tool package

Every semver tag whose binary release succeeds publishes the `NetPace` .NET tool package to NuGet from `publish-tool.yml`, so `dotnet tool install -g netpace` installs that release and `dotnet tool update -g netpace` moves to it. NuGet package IDs are case-insensitive: the package is `NetPace` on nuget.org, the product name, while the docs give the lowercase form users type, matching the `netpace` command. The package set is seven packages per tag, all at the tag's version:

| Package | Contents | Packed by |
|---------|----------|-----------|
| `NetPace` | No binary — the wrapper package, carrying the command name and the list of RID packages the installer picks from | `publish` job |
| `NetPace.win-x64` | Native AOT binary | `pack-native` matrix, `win-x64` entry |
| `NetPace.win-arm64` | Native AOT binary | `pack-native` matrix, `win-arm64` entry |
| `NetPace.linux-x64` | Native AOT binary | `pack-native` matrix, `linux-x64` entry |
| `NetPace.linux-arm64` | Native AOT binary | `pack-native` matrix, `linux-arm64` entry |
| `NetPace.osx-x64` | Native AOT binary | `pack-native` matrix, `osx-x64` entry |
| `NetPace.osx-arm64` | Native AOT binary | `pack-native` matrix, `osx-arm64` entry |

**Why the packing is split.** A RID-specific tool package carrying a Native AOT binary can only be built on a runner matching that RID — the same constraint as the AOT archives (*Runner per RID*). So each `pack-native` matrix entry packs its own RID package on its native runner — the same runner the matching AOT archive is built on — and uploads it as a `tool-package-<rid>` artifact. The `publish` job then adds the wrapper, which carries no binary and so packs anywhere, and pushes the set.

**Platform coverage.** The wrapper lists exactly those six RIDs, and the installer resolves the one matching the user's machine. A platform outside the list — Alpine-style Linux, for instance — cannot install the tool package at all: the wrapper carries no RID-agnostic fallback implementation, because packing one would mean a seventh, framework-dependent copy of NetPace in the package the installer reaches for *first*, on every platform. No release archive targets those platforms either — the release matrix carries no `linux-musl-*` RID — so those users build from source (INSTALLATION.md says so).

**Release gates.** The binary release must have succeeded first (*Release gating*). Then five more, all before `dotnet nuget push`:

1. `publish` needs `pack-native`, so a failed native pack stops the push.
2. Each `pack-native` entry uploads its package by exact filename with `if-no-files-found: error`, so a pack that stopped producing one fails on the runner that packed it rather than a job later.
3. The packed set is installed from a local feed and asked its version: `dotnet tool install netpace --version <tag> --source ./tool-feed --tool-path ./tool-check` then `./tool-check/netpace --version`, which must equal the tag. This exercises the chain end to end — the wrapper resolves a RID package, that package carries a runnable binary, and the binary reports the tag rather than the `0.0.0` source-build placeholder (see *Source-build version*). It installs by the lowercase ID the docs give users, so the documented command is the one that is checked. It covers `linux-x64` only, because that is the runner it runs on; gate 4 runs the two macOS packages and gate 5 checks the shape of all six.
4. Each macOS entry of `pack-native` runs that same install-and-run check for itself, against a wrapper packed beside the RID package it has just built, on the same pass condition — the reported version must equal the tag. Its install also reads nuget.org, because on the Apple silicon runner the installer was seen to request a .NET host package (`microsoft.netcore.app.host.osx-x64`) that only nuget.org holds. Source mapping restricts every `NetPace` package to the local feed, so a copy already pushed by an earlier run of the same tag cannot stand in for the one just built. The `publish` job's check runs on Linux, so `win-x64`, `win-arm64` and `linux-arm64` still have that same unexecuted gap.
5. Last, immediately before the push, every one of the six RID packages in the feed is opened and its `tools/` entries read — so it judges exactly what is pushed, not what was downloaded, and nothing packed later in the job (the wrapper pack writes to the same feed) can replace an AOT package unseen. A Native AOT pack puts the single native binary under `tools/any/<rid>/`; a framework-dependent pack puts `netpace.dll` and its dependencies under `tools/net10.0/<rid>/`. Both set `Runner="executable"` and both run fine on a runner that has the .NET runtime, so the install checks above cannot tell them apart — without this gate, six framework-dependent packages would pass every check and ship to users promised a binary that needs no runtime. The entry count must be exactly two (the binary and its settings file), which also catches native symbols riding along — including the macOS `netpace.dSYM` folder (*Archive-contents contract*).

**Push order.** The six RID packages are pushed first and the wrapper last. The wrapper carries no nuspec dependencies — it resolves its RID package at install time — so nuget.org will accept a wrapper pointing at packages that were never published. Pushing it last means a push that dies part-way leaves the version simply not installable, which re-running the failed `publish-tool.yml` run fixes (`--skip-duplicate` makes that safe; see *If a NuGet publish fails*), rather than installable-and-broken for every user on the platform that did not make it.

**The tool package cannot withhold the archives, but the archives withhold the package.** A failed native pack or tool-package gate leaves the GitHub Release created with every binary attached and only the tool package missing from NuGet. A failed binary release publishes nothing. Each native RID is compiled once by each workflow — no more than packing inside the archive matrix cost, because a tool package is packed from the project rather than from the archive's binary — and the six native runners are listed in both files, which must change together.

**Authentication.** The push uses trusted publishing, like the library's — see *Trusted publishing*.

**Every release publishes.** Like `NetPace.Core` (*NetPace.Core publishes on every release*), the tool package publishes on every release tag whose binary release succeeds, because a user installing by version needs the release they asked for to exist.

**Local verification.** `scripts/tool-package.tests.sh` packs the console project at two versions, installs the result from a sandbox feed and runs it, then updates from the older version to the newer — covering `dotnet tool install`, `dotnet tool update` and `dnx`, the install-nothing path. It also opens all six RID packages and checks each carries the command for its platform, and that the wrapper advertises exactly the six the release publishes. It packs the framework-dependent form, because one machine cannot produce the six native binaries; the AOT pack and its shape are gated by `publish-tool.yml` alone. The matrix runs on every pull request via `shell-tests.yml`.

## Trusted publishing

Both NuGet publishes — `publish-nuget.yml` for `NetPace.Core` and `publish-tool.yml` for the tool package — authenticate by trusted publishing, so no long-lived API key is stored in the repository. Immediately before its push, each publish job runs `NuGet/login`, which exchanges the job's GitHub OIDC token for an API key that expires within the hour; the push uses that key and nothing else.

nuget.org issues the key only to a workflow it has a policy for. A policy names the repository owner, the repository and **one workflow file**, so there are two, one per publishing workflow:

| nuget.org trusted publishing policy | Repository | Workflow file | Environment | Pushes |
|-------------------------------------|------------|---------------|-------------|--------|
| Publish NetPace Core | `FrankRay78/NetPace` | `publish-nuget.yml` | `nuget-publish` | `NetPace.Core` |
| Publish NetPace tool | `FrankRay78/NetPace` | `publish-tool.yml` | `nuget-publish` | `NetPace` and the six `NetPace.<rid>` packages |

**What the repository holds.** One secret, `NUGET_USER`: the nuget.org profile name (not the email address) that owns the policies, which `NuGet/login` sends with the exchange. It names an account and grants nothing, so it stays a repository secret. Each publish job declares `id-token: write`, without which GitHub issues no OIDC token, `contents: read` for the checkout, and `environment: nuget-publish` (*Release credentials*).

**Both policies require the `nuget-publish` environment** (*Release credentials*), so nuget.org issues a key only to a job that runs in it. A policy that requires an environment rejects a job that names none, so set it on a policy only after the workflow naming the environment is on `main`.

**Renaming a publishing workflow breaks its publish.** The policy matches the workflow file by name, so a rename or move makes the next push fail at the login step until the policy is edited to match. The failure is before anything is pushed.

### If a NuGet publish fails

A failed publish **raises a GitHub issue** titled `NuGet library publish failed for <version>` or `NuGet tool publish failed for <version>`, linking the run, because a `workflow_run`-triggered failure emails nobody.

To retry, re-run the failed publish run; `--skip-duplicate` makes that safe. A re-run uses the workflow as it was when that run started, so a fault in the publish workflow itself is fixed on `main` and proven by the next tag.

If the binary release failed there is no publish to retry and no issue: fix the release, and the publishes start when its run succeeds.

## Release credentials

Every credential a release uses sits where only a job running on `main` can read it. A workflow on any other branch can carry a job that asks for one, and GitHub or nuget.org refuses it.

| Credential | Where it lives | Read by | Which ref may use it |
|------------|----------------|---------|----------------------|
| `HOMEBREW_TAP_TOKEN` | Secret of the `release-credentials` environment | `formula` and `publish` in `homebrew-publish.yml` | `main` only |
| `WINGET_PKGS_TOKEN` | Secret of the `release-credentials` environment | `submit` in `winget-submit.yml` | `main` only |
| A NuGet publishing key | Issued by nuget.org to a job that runs in the `nuget-publish` environment | `publish` in `publish-nuget.yml` and `publish-tool.yml` | `main` only |

Both environments have a deployment branch policy of `main` only (Settings → Environments), and neither token is also a repository secret, which any job could read. A job on another branch that names either environment is refused by GitHub before it starts. `nuget-publish` is limited to `main` and not to release tags, because the NuGet publishes start through `workflow_run`, which runs on `main`; an environment limited to tags would refuse every publish. The manual retry of the Homebrew or winget workflow runs from `main` too, so it can read its token.

**What stops a branch from misusing a publish its own run sets off.** The environment stops a branch workflow that asks for a credential itself. It does not stop a branch from carrying a workflow named like `release-binaries.yml`, whose completion starts the real publish jobs on `main`, inside the environment. Those jobs run `main`'s own code and read the triggering ref through `env:`, and they publish only a real release tag. The NuGet publishes check out `refs/tags/<head_branch>` only and stop unless the tag is the commit the release tested (*Release gating*). The Homebrew and winget jobs reject a ref that is not version-shaped and read the archives off the published GitHub Release of that version, which only a pushed tag creates, and only the maintainer can push a tag (`CONVENTIONS.md` → *Pull requests*). That does not protect the archives themselves: immutable releases are off, so a branch workflow granted `contents: write` can replace the archives of a release already published, and a Homebrew or winget run set off for that version would publish a formula or manifest hashed over them. This route is open.

**Accepted risk.** `CLAUDE_CODE_OAUTH_TOKEN` and `GAFFER_STATS_APP_KEY` stay repository secrets, because the review and close-record workflows use them on pull request branches. A leak of either spends the maintainer's Claude subscription or writes to the stats repository. It ships no release.

**Setting up or moving a credential, in this order, so a release is never broken part-way.** An environment secret wins over a repository secret of the same name.

1. Create both environments with a deployment branch policy of `main` only, and add the regenerated tokens to `release-credentials` (*One-off setup* and *One-off tap setup*).
2. Merge the workflow change that names the environments.
3. Require `nuget-publish` on both nuget.org policies (*Trusted publishing*).
4. Delete any repository secret of the same name as a token, then revoke the old tokens.

## Source-build version

`src/Directory.Build.props` pins all four version properties — `Version`, `FileVersion`, `AssemblyVersion`, `InformationalVersion` — to `0.0.0`, so `netpace --version` from a local `dotnet build` or `dotnet run` reports `0.0.0`.

**Why**: `0.0.0` is below every release tag and matches none of them, so a build from source cannot be mistaken for a release.

**Released executables report their tag.** `release-binaries.yml` passes all four properties from the tag to each `dotnet publish`, overriding the placeholder. `netpace --version` reports the informational version, without the `+<commit>` suffix the SDK appends, so a prerelease build reports its suffix too.

**The `NetPace.Core` package reports its tag too.** `publish-nuget.yml` passes the same four properties to its Build step, and the `Verify packed library version` step fails the job if the packed library does not report the tag (see *NuGet package version*).

## Release tags

A release starts from a semver-shaped tag only: `X.Y.Z` or `X.Y.Z-suffix`. `release-binaries.yml` triggers on the tag, and `publish-tool.yml` and `publish-nuget.yml` follow it (*Release gating*). A tag of any other shape starts nothing. There is no test-tag form, because every tag is a release: the SDK and NuGet reject a non-semver version before anything compiles.

**Proving a release-pipeline change.** Merge it, then tag a release candidate (`X.Y.Z-rcN`). It runs every workflow and gate and publishes as a prerelease, which `dotnet tool install` and `dotnet tool update` skip by default. If a gate fails, fix it and tag the next rc. Some changes, such as a new macOS or Windows Native AOT entry, cannot be built locally at all, so the rc is their only proof.

## Prerelease tags

A tag of the form `X.Y.Z-suffix` (`0.27.0-rc1`, `0.27.0-rc.1`) is a prerelease. It runs all three release workflows like any other tag: the archives are built and attached to the GitHub Release, and the tool package and `NetPace.Core` are published — every one of them at the prerelease version. It is not submitted to winget: the winget workflow runs after the release and skips it (*winget package*).

**How the version is split.** `AssemblyVersion` and `FileVersion` accept numbers alone, so each workflow's `Extract version from tag` step also outputs the tag's numeric part (`0.27.0` for `0.27.0-rc1`), and only those two properties take it. `Version`, `InformationalVersion` and `PackageVersion` take the whole tag. For a plain `X.Y.Z` tag the two are identical. Passing the whole prerelease tag to `AssemblyVersion` or `FileVersion` fails the compile (CS7034), which is how a prerelease tag failed before the split existed.

**What users see.** `netpace --version` reports the whole tag, suffix included, from both an archive download and the installed tool. NuGet treats the packages as prereleases: `dotnet tool install -g netpace` and `dotnet tool update -g netpace` skip them, and installing one takes `--prerelease` or an explicit `--version 0.27.0-rc1`.

**A prerelease publishes for real.** Its packages reach nuget.org and stay there (they can be unlisted, not deleted). That is what makes it the proof for a release-pipeline change (*Release tags*).

## SDK version pinning

The .NET SDK version is encoded in two places, both targeting **.NET 10 (LTS)**:

- **`global.json`** (repo root) pins `"version": "10.0.0"` with `"rollForward": "latestFeature"`, so local and CI builds resolve to the latest installed 10.0.x feature band — reproducible without hard-pinning a patch that may not be on every runner.
- **Each workflow** (`dotnet.yml`, `publish-nuget.yml`, `publish-tool.yml`, `release-binaries.yml`, `shell-tests.yml`, `refresh-pr.yml`, `self-hosted-servers.yml`) sets `dotnet-version: 10.0.x` on `actions/setup-dotnet`, which installs a 10.0 SDK that `global.json` then honours.

When bumping the SDK major, update both places in lockstep.

## Release notes

Per-release "what changed" notes are **GitHub-auto-generated from the PRs merged since the last tag** — there is no `CHANGELOG.md` to maintain. The `<PackageReleaseNotes>` property in both `NetPace.Core.csproj` and `NetPace.Console.csproj` already points NuGet consumers to <https://github.com/FrankRay78/NetPace/releases>, so the auto-generated notes are the single source of truth for both CLI and library audiences. Edit the GitHub Release body manually only when a particular change deserves prose framing the auto-generated PR list can't supply.
