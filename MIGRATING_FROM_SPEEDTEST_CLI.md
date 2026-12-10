# Migrating from speedtest-cli to NetPace

[speedtest-cli](https://github.com/sivel/speedtest-cli) was archived in April 2026, and Homebrew disables its formula on 18 January 2027. NetPace is a cross-platform replacement that tests against the same Ookla Speedtest servers. This guide maps speedtest-cli 2.1.3's switches and output to NetPace, so you can port a script or a cron line.

[Install NetPace](INSTALLATION.md), then run `netpace`.

## Switches

| speedtest-cli | NetPace |
| --- | --- |
| `-h`, `--help` | `netpace --help` |
| `--version` | `netpace --version` |
| `--simple` | `netpace --simple`. The text differs, see [`--simple`](#--simple). |
| `--csv` | `netpace --csv`. The [columns](#csv-columns) differ. |
| `--csv-header` | No equivalent. `netpace --csv` writes the header itself, and `netpace --csv --no-csv-header` leaves it out. |
| `--csv-delimiter` | No equivalent, the separator is always a comma. Convert with a CSV-aware tool. |
| `--json` | `netpace --json`. The [fields](#json-fields) differ. |
| `--bytes` | `netpace --unit bytes`. As before, CSV and JSON stay in bits. |
| `--list` | `netpace servers`, a table of nearby servers without distances. It is for reading, not parsing. |
| `--server 1234` | `netpace --server-id 1234`. [One ID](USER_GUIDE.md#testing-against-one-server-by-its-id) per run. To choose among several, [list them in a file](USER_GUIDE.md#testing-against-your-own-list-of-servers) and run `netpace --server-file servers.json`. |
| `--exclude 1234` | No equivalent. List the servers you do want, and run `netpace --server-file servers.json`. |
| `--mini URL` | Speedtest Mini is not supported. [Run your own server](USER_GUIDE.md#running-your-own-test-server), then `netpace --provider librespeed --server-url http://pi.local:8081/`. |
| `--source 192.168.1.20` | `netpace --local-ipaddress 192.168.1.20` ([details](USER_GUIDE.md#testing-over-a-chosen-connection)) |
| `--single` | `netpace --connections 1` |
| `--no-download` | `netpace --no-download` |
| `--no-upload` | `netpace --no-upload` |
| `--timeout 10` | No per-request equivalent. `netpace --time-limit 2m` bounds the [whole run](USER_GUIDE.md#how-long-a-run-may-take). |
| `--secure` | No equivalent. The nearby server list is fetched over HTTP. A server you name is tested over HTTPS if its address says so: `netpace --server-url https://speedtest.example.com:8080/speedtest/upload.php` |
| `--share` | No equivalent. Send the result of `netpace --minimal` in your own notification. |
| `--no-pre-allocate` | No equivalent. Drop it. |
| `--debug` | `netpace --diagnostics` |

## Output

### `--simple`

speedtest-cli writes:

```text
Ping: 12.345 ms
Download: 93.12 Mbit/s
Upload: 18.40 Mbit/s
```

NetPace writes:

```text
Ping: 12 ms
Download: 93.1 Mbps
Upload: 18.4 Mbps
```

The labels match, so `grep Download | awk '{print $2}'` still finds the number. The unit does not stay put: NetPace picks Kbps, Mbps or Gbps to suit the speed. Pin it with `netpace --simple --unit-scale mega`, or `netpace --simple --unit bytes --unit-scale mega` where you used `--bytes`. The unit then reads `Mbps` or `MBps`, ping is in whole milliseconds, and speeds can carry fewer decimals. See [Simple output](USER_GUIDE.md#simple-output).

### CSV columns

NetPace's columns have different names and a different order, so a script reading by position or by heading needs changing. Do not append NetPace rows to a speedtest-cli log: start a new one.

| speedtest-cli | NetPace | Difference |
| --- | --- | --- |
| `Server ID` | `ServerId` | Empty for a server named by URL. |
| `Sponsor` | `ServerSponsor` | |
| `Server Name` | `ServerLocation` | |
| `Timestamp` | `Timestamp` | speedtest-cli writes UTC with microseconds, `2026-10-16T07:21:17.123456Z`. NetPace writes local time to the second with its offset, `2026-10-16T08:21:17+01:00`. |
| `Distance` | none | |
| `Ping` | `LatencyMilliseconds` | Whole milliseconds. The two tools measure it differently, so expect different figures. |
| `Download` | `DownloadSpeedBitsPerSecond` | Bits per second in both, a whole number in NetPace. |
| `Upload` | `UploadSpeedBitsPerSecond` | As for download. |
| `Share` | none | |
| `IP Address` | none | This was your **public** address. `LocalIPAddress` is not it: it is the machine's local address. NetPace reports no public address. |

NetPace adds columns for jitter, latency under load, request counts, bytes transferred, `LocalIPAddress`, `Hostname`, `ServerUrl` and `DeviceId`. [The fields CSV and JSON carry](USER_GUIDE.md#the-fields-csv-and-json-carry) describes them.

### JSON fields

speedtest-cli nests `server` and `client` objects. NetPace's object is flat.

| speedtest-cli | NetPace |
| --- | --- |
| `download` | `DownloadSpeedBitsPerSecond` |
| `upload` | `UploadSpeedBitsPerSecond` |
| `ping`, `server.latency` | `LatencyMilliseconds` |
| `timestamp` | `Timestamp`, local time with its offset instead of UTC |
| `bytes_received` | `DownloadBytesProcessed`, counted by NetPace's own rules |
| `bytes_sent` | `UploadBytesProcessed`, counted by NetPace's own rules |
| `server.id` | `ServerId`, a number instead of a string |
| `server.sponsor` | `ServerSponsor` |
| `server.name` | `ServerLocation` |
| `server.url` | `ServerUrl` |
| `server.host` | none. `Hostname` is **your machine's** name, not the server's. |
| `server.country`, `server.cc`, `server.lat`, `server.lon`, `server.d` | none |
| `share` | none |
| `client.ip` | none. `LocalIPAddress` is the local address, not the public one. |
| `client.isp`, `client.country`, `client.lat`, `client.lon` | none |
| `client.isprating`, `client.rating`, `client.ispdlavg`, `client.ispulavg`, `client.loggedin` | none |

A figure NetPace did not measure is left out of the object, so read fields with a default.

## Traps

These look familiar and behave differently:

- **`--simple` units auto-scale.** speedtest-cli always wrote Mbit/s (Mbyte/s with `--bytes`). Add `--unit-scale mega`, as in `netpace --simple --unit-scale mega`.
- **A skipped test disappears.** speedtest-cli reported zero for the test `--no-download` or `--no-upload` skipped. NetPace leaves the line or JSON field out, and the CSV cell empty.
- **The default output is not the thing to parse.** Piped or redirected, `netpace` writes the `--simple` lines and no progress text. Name `--simple` in a script anyway.
- **The CSV header comes by default.** It is decided by where the output goes, not printed on request. `--file` writes it only into a new or empty file. A shell `>>` redirect gets it on **every** run, so use `--file`, or add `--no-csv-header`.
- **`--timeout` is not `--time-limit`.** speedtest-cli's limited each request. NetPace's limits the whole run, and takes a unit: `30s`, `5m`.
- **An outage exits `0`.** See [exit codes](#exit-codes) before you rely on `||` or `set -e`.
- **`IP Address` was public, `LocalIPAddress` is local.**
- **`server.host` is not `Hostname`.**

## Behaviour

### How a server is chosen

speedtest-cli took the five servers closest to you and picked the quickest to answer. NetPace tries every server in Ookla's nearby list and picks the quickest. The two can choose different servers, so pin one with `--server-id` before comparing results. NetPace's list may not hold an ID you used before: check with `netpace servers`.

### Exit codes

speedtest-cli exited `1` when it could not fetch its configuration or server list. NetPace treats a network failure as a result and exits `0`, unless you ask otherwise.

| What happened | speedtest-cli | NetPace |
| --- | --- | --- |
| The test ran | `0` | `0` |
| The server list could not be fetched | `1` | `0`, or `4` with `--fail-on total` |
| The server ID is not in the list | `1` | `1` |
| Every request of a download or upload failed | `0` | `0`, or `4` with `--fail-on total` |
| A speed or latency target was missed | no targets | `3` |

To have an outage fail the run, add `--fail-on total`, as in `netpace --simple --fail-on total`. It also fails a run in which every request of a download or upload failed. [Exit codes](USER_GUIDE.md#exit-codes) has the full list.

### A run that cannot finish

Every NetPace run ends within ten minutes, or within `--time-limit`. A run cut short reports what it measured up to then and is [not counted as a failure](USER_GUIDE.md#how-long-a-run-may-take). The exceptions: a limit reached before a server is chosen exits `4` under `--fail-on`, and a target for a figure the run never measured counts as missed.

## A ported cron line

Both lines test one server every half hour and add a CSV row to a log:

```bash
*/30 * * * * speedtest-cli --server 1234 --csv >> $HOME/speedtest.csv
*/30 * * * * netpace --server-id 1234 --csv --file $HOME/netpace.csv --quiet --time-limit 5m --fail-on total --min-download 50Mbps --min-upload 10Mbps
```

What the NetPace line adds:

- `--file` appends to the log and [writes the header once](USER_GUIDE.md#collecting-csv-in-a-log).
- `--quiet` keeps the result off standard output, so cron has nothing to mail after a good run.
- `--time-limit` ends a stuck run well before the next one starts ([how long a run may take](USER_GUIDE.md#how-long-a-run-may-take)).
- `--fail-on total` exits `4` when no server can be reached, or when every request of a download or upload fails.
- `--min-download` and `--min-upload` say on standard error, which cron mails, when a speed is [below your target](USER_GUIDE.md#checking-the-line-against-a-target). The run exits `3`, or `4` if `--fail-on` also applies. Set them to suit your line.

Cron's `PATH` is short. If it cannot find `netpace`, use the full path that `command -v netpace` prints. [Exit codes](USER_GUIDE.md#exit-codes) says what a wrapper script can act on.

## If you used the Python module

NetPace has no Python module. From Python, run NetPace and read its JSON:

```python
import json
import subprocess

run = subprocess.run(["netpace", "--json", "--fail-on", "total"], capture_output=True, text=True, check=True)
result = json.loads(run.stdout)
print(result.get("DownloadSpeedBitsPerSecond"), result.get("UploadSpeedBitsPerSecond"))
```

`check=True` raises when NetPace exits with anything but `0`, and what NetPace wrote is in the exception's `stdout` and `stderr`. The [JSON fields](#json-fields) table maps what `results.dict()` returned.

From .NET, use the [`NetPace.Core` library](README.md#developer-use) instead. It lists servers, picks the quickest and measures download and upload speed, much as `get_best_server()`, `download()` and `upload()` did.
