# Installing NetPace

Every packaged route below — winget, Homebrew, the .NET tool and the release binaries — installs the same `netpace` command, which takes the same options and produces the same output whichever way you got it. `netpace --version` reports the release it came from.

## Windows: winget

```powershell
winget install netpace
```

- The package identifier is `FrankRay78.NetPace` (moniker `netpace`). Scripts should name the identifier exactly rather than rely on the moniker.
- You get the Native AOT build for your machine's architecture, x64 or ARM64. `netpace` is on your path from the next terminal you open.
- winget carries stable releases only, from the package's first acceptance onward, so not every version on the releases page is available to pin.
- NetPace's Windows binaries are not code-signed, so Windows SmartScreen may warn the first time it runs.

Upgrading, uninstalling and unattended installs work as for any winget package — see the [winget documentation](https://learn.microsoft.com/windows/package-manager/winget/).

## macOS and Linux: Homebrew

```bash
brew install FrankRay78/tap/netpace
```

- NetPace is served from its own tap, `FrankRay78/tap`, rather than homebrew-core; the command above adds the tap and installs the `netpace` formula in one step.
- You get the Native AOT build for your platform and architecture (macOS or Linux, Intel/x64 or ARM64), which needs no .NET runtime. `netpace` is on your path straight away.
- On macOS it runs without a Gatekeeper warning, even though NetPace's macOS binaries are not signed or notarised: Homebrew formula downloads do not carry the quarantine flag that a browser download does.
- The tap carries only the latest stable release, so no older version can be pinned through Homebrew. To pin one, use the [.NET tool](#any-platform-with-the-net-sdk-net-tool) or a [release binary](#any-platform-release-binaries).

Upgrading and uninstalling work as for any formula — see the [Homebrew documentation](https://docs.brew.sh/).

## Any platform with the .NET SDK: .NET tool

With the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) installed:

```bash
dotnet tool install -g netpace
```

- `netpace` is on your path provided the .NET global tools directory (`~/.dotnet/tools`, or `%USERPROFILE%\.dotnet\tools` on Windows) is; `dotnet tool install` tells you if it is not.
- `dotnet tool update -g netpace` moves to the latest release, and `dotnet tool install -g netpace --version <release>` pins any release from 0.27.0 onward, the first to publish the tool package.
- `dnx netpace` runs NetPace once without installing it. The first run asks you to confirm the download, so pass `--yes` where nothing can answer, such as a CI job: `dnx --yes netpace -- --json`.
- **Platforms covered:** Windows, Linux and macOS, each on x64 and ARM64. All six get the Native AOT build, which needs no .NET runtime (on macOS, from 0.28.0). Nothing else is covered here. 32-bit ARM Linux has a release binary instead, described below; for anything further (Alpine-style Linux among it), [build from source](#building-from-source).

## Any platform: release binaries

Every [release](https://github.com/FrankRay78/NetPace/releases) carries archives for Windows, Linux and macOS, on x64 and ARM64: download, unzip and run. Every archive is run on its own platform before the release is published (the 32-bit ARM one under emulation). Each platform has two variants, and [32-bit ARM Linux](#32-bit-arm-linux-raspberry-pi-os-and-other-armhf-boards) has a single `aot` archive of its own:

| Variant | What it is |
|---|---|
| `aot` | Native AOT build; needs no .NET runtime and starts fastest |
| `standalone` | Bundles the .NET runtime; a large download that needs no .NET installed |

On Linux, both variants use the system's OpenSSL and CA certificates for HTTPS. A desktop or server install normally has them; a bare container image may not.

On macOS, a browser download carries the quarantine flag, so the `aot` and `standalone` binaries raise a Gatekeeper warning the first time they run; NetPace's macOS binaries are not signed or notarised. Homebrew and the .NET tool avoid the warning.

### 32-bit ARM Linux (Raspberry Pi OS and other armhf boards)

If your board runs a 32-bit ARM operating system, download `netpace-{version}-linux-arm-aot.tar.gz`. It holds a single `netpace` binary that needs no .NET runtime, which suits a small board and a cron job:

```bash
tar -xzf netpace-{version}-linux-arm-aot.tar.gz
./netpace
```

Run `dpkg --print-architecture` if you are unsure which archive you need. `armhf` means a 32-bit system, so this is the archive, unless the board is one of the ARMv6 models named below; `arm64` means a 64-bit one, so take `linux-arm64` instead. Use that command rather than `uname -m`, which reports the kernel and not the system running on top of it: 32-bit Raspberry Pi OS boots a 64-bit kernel on a Pi 4 or newer, where `uname -m` reports `aarch64` even though only this archive will run. A board genuinely running a 64-bit image should take `linux-arm64` for the better performance.

Two limits to know about:

- **Debian 12 (Bookworm) or newer, or any armhf system with glibc 2.36 or newer.** The binary is built against Bookworm's system libraries, the version Raspberry Pi OS has shipped since late 2023, so an older image such as Bullseye will refuse to start it. Upgrade the image, or [build from source](#building-from-source) on the board.
- **ARMv7 with hardware floating point, on glibc.** ARMv6 boards (the original Raspberry Pi 1, Pi Zero and Pi Zero W, but not the Zero 2 W) are not supported, because .NET does not support ARMv6 at all. Musl-based systems such as Alpine on ARMv7 are not supported either: no release carries a musl archive on any architecture, so a musl board needs a source build targeting it.

There is no `standalone` archive for 32-bit ARM, and no winget, Homebrew or `dotnet tool` route: the native archive above is the whole offering.

## Building from source

Clone the repository and build it with the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0):

```bash
git clone https://github.com/FrankRay78/NetPace.git
cd NetPace
dotnet build src
```

A source build reports version `0.0.0`, so it cannot be mistaken for a release.
