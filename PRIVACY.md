# Privacy Policy

This policy covers the `netpace` command-line tool and the `NetPace.Core` library, in every way they are distributed: GitHub release archives, winget, Homebrew, the `dotnet tool` package and NuGet.

**In short: NetPace has no telemetry, no accounts and no servers of its own. It collects nothing about you, sends nothing about you to anyone, and keeps nothing after it exits, except in files you ask it to write.**

## What NetPace reads on your device

- **Your hostname and local IP address.** These are read only to fill the `Hostname` and `LocalIPAddress` fields of CSV and JSON output (`--csv`, `--json`, `--json-pretty`). They are written to your terminal, or to a file you name, and are never sent over the network. The local IP address is the one your router assigns on your own network (such as `192.168.1.20`), not your public address. If you choose one with `--local-ipaddress`, NetPace also checks that this machine has that address before connecting from it.
- **Your operating system, its version, the processor architecture, the .NET runtime version and the command line you typed.** These are read only when you ask for diagnostics (`--diagnostics` or `--diagnostics-file`), so that a diagnostics record says where it came from. Like the output, they go to your terminal or to a file you name, and are never sent over the network.
- **Labels you supply.** Values you give with `--device-id` and `--custom-field` are copied into CSV and JSON output as given. A server list you give with `--server-file` is read from that file.
- **Display settings.** Environment variables such as `NO_COLOR` are read to decide how output is coloured.

## What NetPace sends over the network

A speed test works by exchanging data with a test server. Your public IP address is visible to every server NetPace connects to, as it is for any internet connection. NetPace adds nothing that identifies you or your device: no hostname, no local IP address, no device label, no account and no identifier of its own. Every request carries the same generic web-browser `User-Agent` string for every user.

- **With the default Ookla provider**, NetPace downloads the public list of Speedtest servers from `www.speedtest.net`, then measures against one or more servers from that list. Those servers are run by Ookla's partners, typically internet service providers and hosting companies. NetPace downloads test files from them and uploads randomly generated data to them. Ookla's handling of the connection is covered by the [Ookla Privacy Policy](https://www.speedtest.net/about/privacy), and each server's operator is responsible for its own server.
- **With the LibreSpeed provider** (`--provider librespeed`), NetPace connects only to the servers you name (`--server-url` or `--server-file`), and each server's operator is responsible for it.

The Ookla server list is fetched over plain HTTP. A speed test uses the scheme in the address of the server it measures: HTTP for the servers that list names, and HTTPS when you give a server with an `https` address. Neither carries any personal information beyond the public IP address the connection itself reveals.

## What NetPace keeps

Nothing. NetPace has no configuration file, cache, history or log of its own. It writes to disk only when you name a file:

- `--file` writes the test result to the file you name.
- `--diagnostics-file` writes diagnostics records to the file you name.

Those files stay on your device, under your control, for as long as you keep them. To delete what NetPace has written, delete those files. Uninstalling NetPace removes the program, not files you asked it to write.

## The NetPace.Core library

The `NetPace.Core` library makes the same network requests as the command-line tool. It does not read your hostname or local IP address for output; only the command-line tool does that. The one thing it reads about your device is the list of this machine's IP addresses, and only when a caller chooses a local address to connect from, to check the machine has it. An application built on the library is responsible for what it does with the results.

## Where you got NetPace

Downloading NetPace from GitHub, NuGet, winget or Homebrew is covered by those services' own privacy policies. NetPace's maintainer receives no information about who installs it, beyond the public download counts those services display.

## Changes to this policy

This policy describes the current version of NetPace and changes alongside the code, whenever what NetPace reads, sends or keeps changes. Its full history is the [history of this file](https://github.com/FrankRay78/NetPace/commits/main/PRIVACY.md).

## Contact

Questions about this policy can be raised as an [issue on the NetPace repository](https://github.com/FrankRay78/NetPace/issues).
