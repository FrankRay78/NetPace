# NetPace User Guide

Moving a script or cron line from speedtest-cli? See [Migrating from speedtest-cli](MIGRATING_FROM_SPEEDTEST_CLI.md).

Setting up a speed test to run on a schedule? See [Running NetPace unattended](RUNNING_UNATTENDED.md).

Run a simple speed test using the nearest available server:  
```bash
netpace
```

Write test results to a file, while also displaying them in the console:
```bash
netpace --file results.txt
```

Produce CSV output, with every speed and latency a plain number, suitable for parsing:
```bash
netpace --csv
```

Report the result as one named line per figure:
```bash
netpace --simple
```

Run download test only:  
```bash
netpace --no-upload
```

Run upload test only:  
```bash
netpace --no-download
```

Run speed tests continuously, with a 15 minute delay between each:
```bash
netpace --loop --delay 15m
```

Run 3 tests in a row, with 30 seconds delay between each:  
```bash
netpace --count 3 --delay 30s
```

`--count` takes a whole number of 1 or more. Anything else is refused before any test runs, and NetPace exits `2`.

Bound a run to two minutes instead of the default ten:
```bash
netpace --time-limit 2m
```

List the nearest speed test servers, with the ID, location, sponsor and URL of each:  
```bash
netpace servers
```

Test against one of them by its ID:  
```bash
netpace --server-id 1234
```

Use a specific server URL for testing:  
```bash
netpace --server-url https://speedtest.example.com/
```

Test against a LibreSpeed server on your own network ([how to run one](#running-your-own-test-server)):  
```bash
netpace --provider librespeed --server-url http://pi.local:8081/
```

Always choose from your own list of servers, rather than from Ookla's nearby list:  
```bash
netpace --server-file servers.json
```

Test against one entry of that list by the `id` you gave it:  
```bash
netpace --server-file servers.json --server-id 2
```

Test over one uplink of several, by giving that connection's local address ([how this works](#testing-over-a-chosen-connection)):  
```bash
netpace --local-ipaddress 192.168.1.20
```

Show speeds in bytes/sec, using IEC units (KiB, MiB, GiB):  
```bash
netpace --unit bytes --unit-system IEC
```

Watch one dated line per run scroll past, the way `ping` is read:  
```bash
netpace --minimal --loop
```

The timestamp has one fixed format per output mode, with no option to change it — see [Timestamps and regional settings](#timestamps-and-regional-settings).

Limit download to 50 MiB and upload to 20 MiB (for low bandwidth connections):  
```bash
netpace --download-size 50 --upload-size 20
```

Run the test over a single connection, the way an ordinary file transfer behaves:  
```bash
netpace --connections 1
```

---

## Choosing an output format

With no format switch, NetPace renders the rich terminal output: the server as soon as it is known, then a live table that fills in as each test finishes. That is the right default at a terminal, and it is what you get if you pass nothing.

```txt
Hey! Broadband
http://speedtest.heybroadband.example/speedtest/upload.php

    Test          Done       Speed   Latency   Jitter
✓   Pinging       100%                  3 ms     1 ms
✓   Downloading   100%   93.1 Mbps     60 ms     4 ms
⠹   Uploading      30%   17.9 Mbps     38 ms     3 ms
```

Idle latency is the `Pinging` row; the latency and jitter beside a transfer are the line's latency *while that transfer was running*, so you can read one against the other straight down the column. That comparison is what shows bufferbloat — a link whose latency climbs under load. The figures are live: each one appears as soon as there is something to report and ends on the figure the measurement finally reports. A cell stays blank where nothing was measured, never zero.

Speeds follow `--unit`, `--unit-system` and `--unit-scale`, and auto-scaled speeds read to three significant figures: `8.00 Kbps`, `18.7 Kbps`, `245 Mbps`, `1.23 Gbps`. That is as much precision as a speed test supports, and it keeps every auto-scaled reading within four characters, so the table holds its layout while you watch it. Each column opens wide enough for the figures it expects and never narrows during a run: a value too wide for it (a latency of thousands of milliseconds, or a speed pinned to a small unit with `--unit-scale`) widens its column, which then stays at its widest for the rest of the run. A window too narrow for the whole table wraps it rather than dropping a column, down to a width of about 25 characters.

The default layout is for a person watching a terminal. It is not a format to scrape, and it may change in any release. A script reads `--minimal`, `--simple`, `--csv` or `--json`, all four of which are stable. Wherever default output cannot redraw (a pipe, a redirect, a `--file` target, or a terminal that cannot animate, such as one without ANSI support), it writes the `--simple` lines instead, and nothing else: no table, no server, and no control codes. Each destination is judged on its own, so `netpace --file results.txt` at a terminal shows the table on screen and writes the simple lines to the file.

Four alternative formats are available instead:

| Switch | Output |
| --- | --- |
| `--minimal` | One line per run, opening with the time it was taken. No live table, and no under-load latency probes. |
| `--simple` | One named line per figure — `Ping`, `Download`, `Upload`. No live table, and no under-load latency probes. |
| `--csv` | A single CSV row, always including a timestamp. `--no-csv-header` leaves the header row out — see [Collecting CSV in a log](#collecting-csv-in-a-log). |
| `--json` | A JSON object. `--json-pretty` selects the same format and indents it for reading. |

`--minimal`, `--simple`, `--csv` and `--json` are peers, and exactly one format may be selected. Passing two together is an error naming the conflict, so a stray or mistyped flag in a script fails loudly instead of quietly producing the wrong format. `--json-pretty` counts as selecting JSON, so `--json --json-pretty` is the one combination allowed — they are the same format, indented — while `--csv --json-pretty` and `--json-pretty --simple` are conflicts like any other pair.

`--minimal`, `--simple`, `--csv` and `--json` are written for a program to read, so they carry no line breaks beyond the ones their own format defines: one `--minimal` line per run, one `--simple` figure per line, one CSV record per line, and the indentation `--json-pretty` asks for. That holds however narrow the destination is: a pipe, a redirect, or a terminal window narrower than the line. It holds for default output too, which writes those very lines wherever it cannot redraw. Only the live table wraps to fit the screen.

Every format composes with skipping individual tests (`--no-latency`, `--no-download`, `--no-upload`). `--no-latency` means no latency anywhere: no idle measurement, no latency or jitter in any format, and no probes sent while a transfer runs. `--unit`, `--unit-scale` and `--unit-system` are narrower: they shape the default, minimal and simple output only. `--device-id` and `--custom-field` are narrower the other way: they add fields to CSV and JSON only, and are described under [The fields CSV and JSON carry](#the-fields-csv-and-json-carry). CSV and JSON always carry a timestamp, and report their measurements as plain numbers in fixed units, so the unit options are accepted alongside `--csv`, `--json` and `--json-pretty` without an error and change nothing in the output — see [Numeric values in CSV](#numeric-values-in-csv) and [Numeric values in JSON](#numeric-values-in-json).

Two further options decide whether and where the result appears, and both work with any format: `--quiet` suppresses the result entirely, and `--file` writes it to disk.

`--diagnostics` is not another format — it adds a second stream alongside whichever format you picked, leaving the result untouched. See [Diagnosing a failure with `--diagnostics`](#diagnosing-a-failure-with---diagnostics).

### Minimal output

`--minimal` writes one line per run, opening with the time the run was taken:

```txt
2026-10-16 08:21:17, Latency: 12 ms, Download: 93.1 Mbps, Upload: 18.4 Mbps
```

That is the format to leave running: `netpace --minimal --loop` scrolls one dated line past per run, and a column of them is read down the page for a slow period, the way `ping` is. The time is always there, in local time as `yyyy-MM-dd HH:mm:ss`, because a line in a running log says little without it; there is no switch to add or remove it. Speeds follow `--unit`, `--unit-scale` and `--unit-system` and read exactly as `--simple` and the default output show them for the same run. A test skipped with `--no-latency` / `--no-download` / `--no-upload` contributes no field at all, failed requests are noted on their own figure, and `--count`, `--loop` and `--file` each write one line per run.

A run that faults writes no minimal line at all. It writes a bare `Error: <message>` line to standard error instead, with no time in front of it: this format is a quick shorthand for someone watching a terminal, not a detailed log. See [Where errors are written](#where-errors-are-written). Reach for `--csv` or `--json` where a run has to be recorded in full, and for `--simple` where a script reads one figure at a time.

### Simple output

`--simple` writes one line per figure, each labelled, in the order the tests ran:

```txt
Ping: 12 ms
Download: 93.1 Mbps
Upload: 18.4 Mbps
```

A script reads any of them the same way — `netpace --simple | grep '^Download:' | awk '{print $2}'` gives the download speed's number. A run that faults writes its `Error:` message to standard error, so the stream the script reads carries these lines and nothing else ([Where errors are written](#where-errors-are-written)). Speeds are auto-scaled and follow `--unit`, `--unit-scale` and `--unit-system`, so a figure can read `1.23 Gbps` on a fast line; pin the unit with `--unit-scale Mega` where a script compares numbers across runs. Every auto-scaled speed here is written to three significant figures, the same as the default output shows, so `513 Mbps` is as precise as auto-scaling gets. A pinned `--unit-scale` uses the same decimal places but never rounds away a digit before the point, so a speed can read `512600 Kbps` on a scale too small or `0.05 Gbps` on one too large. A script needing the full figure reads `--csv` or `--json`, which carry the measurement in bits per second and are untouched by this rounding. These three lines are the whole output and carry no time, matching what `speedtest-cli --simple` writes; `--minimal` is the format with a timestamp on every line. A test skipped with `--no-latency` / `--no-download` / `--no-upload` contributes no line at all, and runs under `--count` and `--loop` follow one another with no separator. Failed requests are noted on their own test's line. The format shows no jitter, server or under-load figure, and sends no under-load latency probes; scripts wanting more use CSV or JSON.

These are also the lines default output writes wherever it cannot redraw, so `netpace > results.txt` and `netpace --simple > results.txt` leave the same file. The one difference is the probes: default output sends the under-load latency probes whichever destination it ends up writing to, so a redirected run carries traffic that only `--diagnostics` reports, while `--simple` sends none.

### What `--file` writes

A file never gets the live table: a `--file` target cannot redraw, so default output writes it the `--simple` lines — which is what keeps control codes out of a log. At a terminal the two happen together, the table on screen and the lines in the file.

`--file` writes **UTF-8 text with no byte-order mark**, in every format and in both `--file-mode` settings. Nothing is written in front of the content, so a `--json` file starts at its opening brace and a `--csv` file starts at its first column name: a single run's JSON file is read as it stands by a strict parser, and `cut`, `awk` and `head` see that first column name as the first field of the first line.

A log an earlier version of NetPace started keeps the byte-order mark it already has, because appending does not rewrite the start of a file. Start a new log if you want one without it.

**Opening a CSV result in a spreadsheet:** import it rather than double-clicking it. In Excel, use *Data → From Text/CSV* and choose **UTF-8** as the file origin. Without a byte-order mark to tip it off, a double-clicked file may be read as a legacy code page instead, which garbles non-ASCII text such as an accented server sponsor or location name. LibreOffice Calc asks for the character set on open, where UTF-8 is the default.

**Reading a result in Windows PowerShell 5.1:** read the file with `Get-Content -Encoding UTF8`, or use `Import-Csv`, which assumes UTF-8. Without a byte-order mark, a plain `Get-Content` reads it in the system's legacy code page and garbles the same non-ASCII text. PowerShell 7 needs neither.

### The fields CSV and JSON carry

**CSV and JSON carry the same fields under the same names.** A field one of them records, the other records too, spelled identically, so a log in either format reads the same way and neither has to be interpreted against the other. Only the shape for something missing differs: CSV always has every built-in column and leaves the cell empty, while JSON leaves the field out.

Every result in both formats says which server it was measured against — `ServerId`, `ServerLocation`, `ServerSponsor` and `ServerUrl` — so a drop in speed part-way through a long log can be told apart from a change of server.

`ServerId` is the number identifying the server: Ookla's ID for a server taken from the nearby list, or the `id` your `--server-file` entry gave it, under either provider. A server named with `--server-url` and a file entry with no `id` have none, so the CSV cell is empty and the JSON field is left out.

`LocalIPAddress` is this machine's local address, not its public one: typically something like `192.168.1.20` on a home network. It is never a loopback address, and is empty where the machine has no other address, or `ERROR` where the addresses could not be read. The local and public addresses are the same only where a network interface holds the public address itself, as on some servers.

#### A label for the machine: `--device-id`

Collecting logs from several machines into one place needs every row to say which machine it came from, in a label you chose rather than a hostname or IP address that may change under you:

```bash
netpace --csv --device-id kitchen-pi
```

`DeviceId` then carries the label exactly as given. The CSV column is always there and holds an empty cell when you gave no label; the JSON field appears only when you did.

#### Anything else worth recording: `--custom-field`

`--custom-field key=value` records a pair of your own on every result — an ISP plan, a site name, a connection type — and may be given as many times as you like:

```bash
netpace --csv --custom-field site=home --custom-field plan=500M
```

In CSV each pair becomes one more column after every built-in column, in the order you gave them: the key names the column and the value fills the cell. In JSON the pairs are grouped in one `CustomFields` object, so a custom key can never replace a built-in field:

```json
{ "...": "...", "CustomFields": { "site": "home", "plan": "500M" } }
```

The value is everything after the first `=`, so it may contain `=` itself and may be empty. An argument with no `=`, or with nothing before the first one, is refused with a message naming the expected form, and nothing is measured.

NetPace does not police the keys. A key spelled like a built-in field, or one you give twice, is recorded as given, and each format resolves that in its own shape: CSV writes a second column of that name, while JSON — which cannot hold one key twice — keeps the last value given. A repeated key therefore reads back differently from the two formats, so it is worth avoiding.

Neither option reaches the default or simple output. Both describe the run for a log rather than the measurement, and the default output at a terminal already names the server; passing either alongside those formats is accepted without an error and changes nothing in what you see. A malformed `--custom-field` is still refused in every mode.

#### When the columns change, start a new log

`--file` appends by default, and NetPace writes the header only into a log that is still empty (see [Collecting CSV in a log](#collecting-csv-in-a-log)), so an appended log keeps the header its first run wrote. Changing the set of `--custom-field` pairs therefore leaves later rows sitting under a header that no longer describes them, with nothing in the file to mark where the columns changed. Upgrading to a release that adds columns does the same. Changing `--device-id` alone changes a cell, not a column. **Start a new log whenever the columns change** — nothing stops you doing otherwise, and the result is a file no CSV reader can make sense of as a whole.

### Numeric values in CSV

CSV is read by spreadsheets, importers and logs, so every measurement is a plain number in a fixed unit, and the column name says which unit. Nothing in a cell has to be stripped or converted before it can be summed, charted or compared.

| Column | What it holds |
| --- | --- |
| `LatencyMilliseconds` | Latency measured on an idle line, as a whole number of milliseconds. |
| `JitterMilliseconds` | Idle jitter in milliseconds: how uneven those round trips were. Empty whenever `LatencyMilliseconds` is. |
| `DownloadSpeedBitsPerSecond` | Download speed in bits per second, rounded to the nearest whole number. |
| `DownloadBytesProcessed` | Bytes the download received: every byte its own requests moved, including those of a request that then failed or was cut off. The count the speed above is built from. |
| `DownloadLatencyMilliseconds` | Average latency measured *while the download ran* — latency under load — in milliseconds. Directly comparable with `LatencyMilliseconds`, which is the same line idle. |
| `DownloadLowestLatencyMilliseconds` | The quickest of the probes behind that average, in milliseconds. |
| `DownloadHighestLatencyMilliseconds` | The slowest of them, in milliseconds — the figure a stuttering line shows up in. |
| `DownloadJitterMilliseconds` | Jitter of those probes, in milliseconds. |
| `UploadSpeedBitsPerSecond` | Upload speed in bits per second, rounded to the nearest whole number. |
| `UploadBytesProcessed` | Bytes the upload sent, counted the same way. A ceiling rather than an exact figure: whatever a closed connection's send buffer still held counts as sent. |
| `UploadLatencyMilliseconds`, `UploadLowestLatencyMilliseconds`, `UploadHighestLatencyMilliseconds`, `UploadJitterMilliseconds` | The same four figures, measured while the upload ran. |

```bash
netpace --csv
```
```
Timestamp,LatencyMilliseconds,JitterMilliseconds,DownloadSpeedBitsPerSecond,DownloadSuccessCount,DownloadFailureCount,DownloadBytesProcessed,DownloadLatencyMilliseconds,DownloadLowestLatencyMilliseconds,DownloadHighestLatencyMilliseconds,DownloadJitterMilliseconds,UploadSpeedBitsPerSecond,UploadSuccessCount,UploadFailureCount,UploadBytesProcessed,UploadLatencyMilliseconds,UploadLowestLatencyMilliseconds,UploadHighestLatencyMilliseconds,UploadJitterMilliseconds,LocalIPAddress,Hostname,ServerId,ServerLocation,ServerSponsor,ServerUrl,DeviceId
1980-01-01T10:05:00+01:00,12,3,512600000,150,0,106430464,48,31,96,9,48200000,32,0,26869760,52,33,104,11,192.168.1.1,test-host,1234,London,Foo Telecom,http://speedtest.foo.example:8080/speedtest/upload.php,
```

**The two byte figures count the test transfers only.** Each is every byte that direction's own requests moved, the bytes of a request that then failed or was cut off included, so it is the same count the speed beside it is built from. Server discovery, server screening, the latency measurements and protocol overhead such as HTTP headers are not in it. Totalling the two tells you roughly what a scheduled run costs on a capped or metered line, give or take that overhead and the upload's ceiling.

**Latency under load is where bufferbloat shows.** A line whose idle latency is 12 ms and whose download latency is 48 ms is filling a buffer somewhere between you and the server; the highest figure is what a video call hears. Each direction's four figures sit beside that direction's speed, so one row holds the whole picture of one run.

**An unmeasured latency figure is an empty cell, never `0`.** A direction's four cells are empty where the transfer measured nothing under load — the transfer ended before the first probe was due, no probe answered, or every one of the transfer's own requests failed — as well as where the test did not run at all. The lowest and highest are also empty where no run of probe times was kept. Nothing charting these columns can mistake a line that was not measured for a perfect one.

**`--no-latency` empties only `LatencyMilliseconds` and `JitterMilliseconds`.** It skips the idle measurement, not the probes taken while a transfer runs, so each direction's four under-load figures are still reported; only `--no-download` or `--no-upload` empties them.

**`--unit`, `--unit-scale` and `--unit-system` do not change CSV output at all.** They shape the default, minimal and simple output only. That is what makes a CSV log safe to append to: under the default automatic scale a formatted speed can be `Kbps` on one run and `Mbps` on the next, so a file collecting rows over weeks would mix units in one column. The numbers never shift, so `--csv` works with `--count` and `--loop` whatever the unit options say, and the numbers match [the numeric fields in JSON](#numeric-values-in-json) for the same run.

The built-in columns are the same columns in the same order on every run, whichever tests ran, with one column per `--custom-field` pair after them — so two runs given different custom fields do not share a header. A test you skipped with `--no-latency`, `--no-download` or `--no-upload` leaves its cells empty rather than dropping its columns, so a script reading by position is not moved along by a skipped test:

```bash
netpace --csv --no-upload
```
```
Timestamp,LatencyMilliseconds,JitterMilliseconds,DownloadSpeedBitsPerSecond,DownloadSuccessCount,DownloadFailureCount,DownloadBytesProcessed,DownloadLatencyMilliseconds,DownloadLowestLatencyMilliseconds,DownloadHighestLatencyMilliseconds,DownloadJitterMilliseconds,UploadSpeedBitsPerSecond,UploadSuccessCount,UploadFailureCount,UploadBytesProcessed,UploadLatencyMilliseconds,UploadLowestLatencyMilliseconds,UploadHighestLatencyMilliseconds,UploadJitterMilliseconds,LocalIPAddress,Hostname,ServerId,ServerLocation,ServerSponsor,ServerUrl,DeviceId
1980-01-01T10:05:00+01:00,12,3,512600000,150,0,106430464,48,31,96,9,,,,,,,,,192.168.1.1,test-host,1234,London,Foo Telecom,http://speedtest.foo.example:8080/speedtest/upload.php,
```

**The built-in columns keep their names and positions until a new major version.** A script can read them by name or by position, including from output written with `--no-csv-header`. A minor release may add a built-in column, always after the last built-in one and before any `--custom-field` columns. That moves the custom columns along, so read those by name, or count them from the end of the row. A log you append to keeps its old header through an upgrade, so [start a new log](#when-the-columns-change-start-a-new-log) when you upgrade to a release that adds a column.

A download or upload test that ran but failed entirely reports the speed of whatever its requests moved before they failed, which is `0` only where nothing arrived, with its request counts and the bytes it moved beside it. See [Detecting failed measurements](#detecting-failed-measurements).

CSV output is always comma-separated — there is no option to choose another separator, so every log NetPace writes has one shape. A value that would otherwise disturb the row is written as CSV requires: any field containing a comma or a double quote — most often a server's sponsor or location name, a `--device-id` label or a `--custom-field` value — is wrapped in double quotes, with any double quote of its own written twice, so a standard CSV reader hands back the original text and the row still has one field per column. A line break inside any field is written as a space, so every record stays on one line.

### Collecting CSV in a log

A run on a schedule that appends every result to one file should leave that file with a single header line at the top and a data row for each run. `--file` does that with no extra option: it appends by default, and NetPace writes the header only when the target does not exist yet or is empty.

```bash
# From cron, every fifteen minutes
netpace --csv --file /var/log/netpace.csv
```

After two runs, `/var/log/netpace.csv` holds:

```
Timestamp,LatencyMilliseconds,JitterMilliseconds,DownloadSpeedBitsPerSecond,DownloadSuccessCount,DownloadFailureCount,DownloadBytesProcessed,DownloadLatencyMilliseconds,DownloadLowestLatencyMilliseconds,DownloadHighestLatencyMilliseconds,DownloadJitterMilliseconds,UploadSpeedBitsPerSecond,UploadSuccessCount,UploadFailureCount,UploadBytesProcessed,UploadLatencyMilliseconds,UploadLowestLatencyMilliseconds,UploadHighestLatencyMilliseconds,UploadJitterMilliseconds,LocalIPAddress,Hostname,ServerId,ServerLocation,ServerSponsor,ServerUrl,DeviceId
1980-01-01T10:05:00+01:00,12,3,512600000,150,0,106430464,48,31,96,9,48200000,32,0,26869760,52,33,104,11,192.168.1.1,test-host,1234,London,Foo Telecom,http://speedtest.foo.example:8080/speedtest/upload.php,
1980-01-01T10:20:00+01:00,14,4,498300000,150,0,105381888,61,34,148,14,47100000,32,0,26476544,58,35,121,12,192.168.1.1,test-host,1234,London,Foo Telecom,http://speedtest.foo.example:8080/speedtest/upload.php,
```

The terminal is a fresh stream on every run, so it still labels its columns even when the file does not: the two destinations differ by exactly that one line. `--file-mode overwrite` replaces the file rather than adding to it, so an overwritten log always starts with the header.

Redirecting with `>>` is different, because the shell opens the file and NetPace never sees it — an empty log and one holding a thousand rows look the same from inside NetPace. Turn the header off with `--no-csv-header` there, and write it yourself once if you want one:

```bash
netpace --csv --no-csv-header >> ~/netpace.csv
```

`--no-csv-header` leaves the header out of everything: the terminal, redirected or piped standard output, and a `--file` target even when it is new or empty, on every iteration of `--loop` and `--count`. It is accepted alongside the other formats and changes nothing there.

Errors go to standard error, never into the file ([Where errors are written](#where-errors-are-written)), so a new log whose first run failed is still empty, and the next run that writes a row gives it the header. Within one `--loop` or `--count` run the header sits directly above the first row the run writes, so an earlier test that failed costs the run no column names.

### Numeric values in JSON

JSON reports each measured speed and latency once, as a plain number in a fixed unit. The field name says which unit, so a saved result explains itself without reference to the command that produced it. Nothing on the command line can change those units, so a script reads the same field the same way every run.

| Field | What it holds |
| --- | --- |
| `LatencyMilliseconds` | Latency measured on an idle line, as a whole number of milliseconds. |
| `JitterMilliseconds` | Idle jitter in milliseconds: how uneven those round trips were. Present exactly when `LatencyMilliseconds` is. |
| `DownloadSpeedBitsPerSecond` | Download speed in bits per second, rounded to the nearest whole number. |
| `DownloadBytesProcessed` | Bytes the download received: every byte its own requests moved, including those of a request that then failed or was cut off. The count the speed above is built from. |
| `DownloadLatencyMilliseconds` | Average latency measured *while the download ran* — latency under load — in milliseconds. Directly comparable with `LatencyMilliseconds`, which is the same line idle. |
| `DownloadLowestLatencyMilliseconds` | The quickest of the probes behind that average, in milliseconds. |
| `DownloadHighestLatencyMilliseconds` | The slowest of them, in milliseconds — the figure a stuttering line shows up in. |
| `DownloadJitterMilliseconds` | Jitter of those probes, in milliseconds. |
| `UploadSpeedBitsPerSecond` | Upload speed in bits per second, rounded to the nearest whole number. |
| `UploadBytesProcessed` | Bytes the upload sent, counted the same way. A ceiling rather than an exact figure: whatever a closed connection's send buffer still held counts as sent. |
| `UploadLatencyMilliseconds`, `UploadLowestLatencyMilliseconds`, `UploadHighestLatencyMilliseconds`, `UploadJitterMilliseconds` | The same four figures, measured while the upload ran. |

```bash
netpace --json-pretty
```
```json
{
  "ServerId": 1234,
  "ServerLocation": "London",
  "ServerSponsor": "Foo Telecom",
  "ServerUrl": "http://speedtest.foo.example:8080/speedtest/upload.php",
  "Timestamp": "1980-01-01T10:05:00+01:00",
  "LatencyMilliseconds": 12,
  "JitterMilliseconds": 3,
  "DownloadSpeedBitsPerSecond": 512600000,
  "DownloadSuccessCount": 150,
  "DownloadFailureCount": 0,
  "DownloadBytesProcessed": 106430464,
  "DownloadLatencyMilliseconds": 48,
  "DownloadLowestLatencyMilliseconds": 31,
  "DownloadHighestLatencyMilliseconds": 96,
  "DownloadJitterMilliseconds": 9,
  "UploadSpeedBitsPerSecond": 48200000,
  "UploadSuccessCount": 32,
  "UploadFailureCount": 0,
  "UploadBytesProcessed": 26869760,
  "UploadLatencyMilliseconds": 52,
  "UploadLowestLatencyMilliseconds": 33,
  "UploadHighestLatencyMilliseconds": 104,
  "UploadJitterMilliseconds": 11,
  "LocalIPAddress": "192.168.1.1",
  "Hostname": "test-host"
}
```

The same figures CSV carries, under the same names and as the same numbers for the same run. **A figure that was not measured is left out rather than reported as `0`**: a direction's four fields are absent where the transfer measured nothing under load or the test did not run, and the lowest and highest are absent where no run of probe times was kept. `JitterMilliseconds` goes whenever `LatencyMilliseconds` does, so `--no-latency` leaves out both — and only those two: each direction's four under-load fields are still reported, and only `--no-download` or `--no-upload` leaves them out.

**`DownloadBytesProcessed` and `UploadBytesProcessed` count the test transfers only**, not the run's server discovery, screening, latency measurements or protocol overhead. They are the counts the two speeds are built from, and they are the same numbers the matching CSV columns carry for the same run.

**`--unit`, `--unit-scale` and `--unit-system` do not change JSON output at all.** They shape the default, minimal and simple output only. Passing one with `--json` or `--json-pretty` is accepted without an error or warning, and the result is byte-for-byte what the same run writes without it. That is what makes a saved JSON result comparable: a script comparing runs, writing to a database or checking a threshold reads the numbers and never has to strip a unit, convert between scales, or know which switches the run was made with.

Need a speed formatted for a person to read — for a notification, say? `--simple` writes exactly that figure on its own line, and `--minimal` writes the whole run as one line; both follow the unit options.

A test you skipped with `--no-latency`, `--no-download` or `--no-upload` omits every field it would have filled. A download or upload test that ran but failed entirely reports the speed of whatever its requests moved before they failed, which is `0` only where nothing arrived, with its request counts and the bytes it moved beside it. See [Detecting failed measurements](#detecting-failed-measurements). A latency measurement that fails ends the run instead, so it reports nothing.

### Timestamps and regional settings

The timestamp has one fixed format per output mode, and whether a format carries one at all is fixed too. There is no option to add or remove it, so a script reading a NetPace result never has to know what a given run was asked for. The default and `--simple` output carry no timestamp: the default is read live, and `--simple` keeps the shape `speedtest-cli --simple` writes.

| Output | Timestamp | Example |
| --- | --- | --- |
| `--minimal` (always present) | Local time, `yyyy-MM-dd HH:mm:ss` | `2026-10-16 08:21:17` |
| `--csv`, `--json` (always present) | ISO 8601 local time to the second with its offset from UTC | `2026-10-16T08:21:17+01:00` |

The offset is what makes the machine-readable timestamp one unambiguous instant, so results logged from machines in different time zones (or from one machine either side of a clock change) sort and compare directly, and any date parser reads them without being told the format. Where the local offset is zero, that is written `+00:00`. The `--minimal` line leaves the offset out: someone watching their own terminal already knows the zone they are sitting in.

**NetPace output does not follow the machine's regional settings.** Every value reads the same way on every machine: speeds use `.` as the decimal separator with no digit grouping, and timestamps use the Gregorian calendar with ASCII digits. A result logged on a machine set to German, Thai or any other locale is byte-for-byte comparable with one logged next to it, and a comma-delimited CSV row can never gain a field from a decimal comma. `NetPace.Core` formats speeds the same way, so a library consumer reads the same text whatever culture its thread carries.

---

## Choosing a server to test against

`--provider` says what kind of server a run tests against. There are two.

| Value | What it tests against |
|---|---|
| `ookla` | Ookla's Speedtest servers, discovered for you, listed in a `--server-file`, or named with `--server-id` or `--server-url`. The default. |
| `librespeed` | A [LibreSpeed](https://github.com/librespeed/speedtest) server, named with `--server-url` or listed in a `--server-file`. |

Leave `--provider` out and a run behaves exactly as it always has: Ookla, with a server chosen for you.

### Testing against one server by its ID

`--server-id` runs the test against the server with that ID. Where the ID is looked for depends on whether the run names a `--server-file`. Without one, it is looked up in Ookla's nearby servers, which `netpace servers` lists with the ID of each:

```bash
netpace servers
netpace --server-id 1234
```

Either way, the server is not screened against any other, and its sponsor and location are reported as they are for a server NetPace chose itself. With `--no-latency` it is still the server tested, and only the latency test is skipped.

With `--server-file`, the ID is looked for among the file's entries instead, by the `id` each gives, under either provider. The first entry with that ID is tested, even where a later one shares it:

```bash
netpace --server-file servers.json --server-id 2
netpace --provider librespeed --server-file my-librespeed-servers.json --server-id 2
```

If no entry carries the ID, no test runs, NetPace says on standard error that the ID is not in that file, and exits `1`.

Without a file, the ID is looked up in the nearby list and nowhere else, so a server the list does not offer cannot be named by ID. If the list holds no server with the ID, no test runs, NetPace says so on standard error and exits `1`. If the list cannot be fetched, or comes back empty, that is a network outcome like any other (see [Exit codes](#exit-codes)). A `--count` or `--loop` run looks the ID up once and reuses the server, and one whose lookup failed on the network tries again at its next test.

`--server-id` takes one whole number from 1 to 2147483647. It cannot be combined with `--server-url`, and with `--provider librespeed` it needs a `--server-file`, since there is no nearby list to look in. A value that is not an ID, or either of those combinations, is refused before any test runs and exits `2`.

### Testing against your own list of servers

`--server-file` names a file listing the servers a run chooses from. NetPace then chooses among those entries exactly as it chooses among the servers it discovers, and asks Ookla for nothing.

```bash
netpace --server-file servers.json
```

The file is a JSON array. Each entry gives the server's `url`, and may give a `name` that NetPace shows wherever it shows a server's sponsor. It may also give an `id`, which CSV and JSON record as `ServerId` and [`--server-id`](#testing-against-one-server-by-its-id) picks the entry by:

```json
[
  { "url": "http://ffm.wsqm.telekom-dienste.de:8080/speedtest/upload.php", "name": "Telekom Frankfurt", "id": 1 },
  { "url": "http://speedtest.example.net:8080/speedtest/upload.php" },
  { "url": "http://pi.local:8080/speedtest/upload.php", "name": "Home Pi" }
]
```

The `id` is a number of your own, from 1 to 2147483647, written without quotes. It need not match Ookla's ID for that server, and nothing is looked up with it outside the file: the `url` is still what is tested. Entries may share an `id`.

Two things it is for. A run on a schedule compares one week's figures with the next only if every run picked from the same servers, and Ookla's nearby list can differ from one call to the next. And a server you host yourself has no sponsor for NetPace to show, so without a name it reads as `[Unknown]`; with one it reads as you called it.

The entries must be servers of the kind `--provider` selects, which defaults to `ookla`. A file of LibreSpeed servers is used with `--provider librespeed`:

```bash
netpace --provider librespeed --server-file my-librespeed-servers.json
```

NetPace reads and checks the whole file before it contacts anything. A file that is missing, unreadable, empty, or not a JSON array of entries fails the run, and so does an entry with no `url`, with any field besides `url`, `name` and `id`, with a field given twice, with a `url` or `name` that is not a quoted string (`"name": null` included), or with an `id` that is not a whole number from 1 to 2147483647 (`0`, `-1` and `"5"` included). The message names the file and, where there is one, the entry at fault, and the run exits `1`: the file is part of what the run met rather than part of the command line (see [Exit codes](#exit-codes)).

What the values say is not checked. An entry whose URL is wrong, unreachable, or a server of the other kind is simply passed over when the run tries it, the way an unreachable discovered server is. If no entry can be reached, the run reports `Error: No servers available`, exactly as a run that discovered no reachable server does. The exceptions are `--server-id` and `--no-latency`, which try nothing first: the entry `--server-id` names, or otherwise the first, is tested as it stands, so a bad one fails the run as that test fails.

`--server-file` and `--server-url` each say which server to test, so a run that gives both is rejected, before the file is opened, and exits `2`. The file is read once, when the run starts, so an edit made part-way through a `--loop` run is not picked up. `netpace servers` lists Ookla's nearby servers and takes no `--server-file`: write the file yourself.

### Testing against a LibreSpeed server

LibreSpeed is the open-source speed test server anyone can host, with one Docker command. Testing against one on your own network tells a problem inside the house from a problem with the line, which no public server can.

```bash
netpace --provider librespeed --server-url http://pi.local:8081/
```

`--server-url` names the address LibreSpeed is **installed at**, not one of its endpoints. A trailing slash is optional, so `http://pi.local:8081` tests the same server. An install served under a path is named with that path:

```bash
netpace --provider librespeed --server-url http://nas.local/speedtest/
```

A LibreSpeed run reports everything an Ookla run does, in every output format, and the options that shape an Ookla run shape it the same way: `--profile`, `--connections`, `--download-size`, `--upload-size`, `--no-latency`, `--no-download`, `--no-upload`, and the repetition, file, exit-code and diagnostics options all apply. The server fields in CSV and JSON show the LibreSpeed URL tested; the sponsor and location read as they do for any server named by URL, because nothing else is known about one, except that a `--server-file` entry's `name` is shown as the sponsor and its `id` as `ServerId`.

There is nothing to discover: LibreSpeed publishes no server list, so `--provider librespeed` is rejected before any test runs unless `--server-url` or `--server-file` says which server to test. `netpace servers` lists Ookla's nearby servers and takes no `--provider`.

If the address answers but not as a LibreSpeed server, the run says which URL answered wrongly and what to check. If it answers with a server error, the run names the URL and the status, since the address is likely right but the server is failing. If it cannot be reached at all, the run reports that the same way an Ookla run does. Either way nothing is reported as measured, and the exit code stays `0` unless you opt in with `--fail-on` or set a target, which a run that measured nothing misses (see [Exit codes](#exit-codes)).

If you do not have a LibreSpeed server yet, [Running your own test server](#running-your-own-test-server) sets one up.

---

## Testing over a chosen connection

On a machine with more than one uplink (two ISPs, or a wired line with cellular backup), `--local-ipaddress` says which of the machine's addresses the run connects from. Server discovery, the latency probe, the download test and the upload test all leave from that address. Without it, the host chooses, as it always has.

One run per uplink, each with its own log:

```bash
netpace --csv --local-ipaddress 192.168.1.20 --file /var/log/netpace-fibre.csv
netpace --csv --local-ipaddress 10.64.0.5 --file /var/log/netpace-cellular.csv
```

Or one log for both, with a label on each row:

```bash
netpace --csv --local-ipaddress 192.168.1.20 --device-id fibre --file /var/log/netpace.csv
netpace --csv --local-ipaddress 10.64.0.5 --device-id cellular --file /var/log/netpace.csv
```

The `LocalIPAddress` field in CSV and JSON reports the address you gave, so every row says which uplink it came from. `ip -br address` on Linux, `ifconfig` on macOS and `ipconfig` on Windows list the addresses a machine has.

`netpace servers` takes the option too. Two ISPs may see different nearby servers, so list them per uplink before pinning one with `--server-url`:

```bash
netpace servers --local-ipaddress 10.64.0.5
```

**NetPace chooses the address, and your host chooses the route.** Connecting from an address does not by itself send the traffic out of that address's interface. The host's routing has to do that, and on Linux it usually takes a source-based routing rule. Without one, a run may fail, or may cross the default uplink while reporting the other address. NetPace changes no routing, so check the route before trusting the comparison.

**Name lookups are not bound to the address.** Server names are looked up by the host's resolver in the usual way, which may use another uplink.

What can go wrong:

- A value that is not an IP address is refused, and the run exits `2`. The option takes an address, not an interface name such as `eth0`.
- An address that belongs to no interface on this machine is refused before any test runs, and the run exits `1`. An address handed out by DHCP can change, which a scheduled script will meet this way.
- An address that cannot reach the server fails the way any unreachable server does, and the error the run writes names the address. A download or upload whose requests all fail is reported by its counts, as ever. The exit code stays `0` unless you opt in with `--fail-on` or set a target.
- An IPv4 address reaches only servers with an IPv4 address, and an IPv6 address only servers with an IPv6 one.
- An IPv6 link-local address needs its zone, such as `fe80::1%2`.

---

## Checking a vehicle's link before it sets off

A drone, rover or boat that sends video and telemetry over cellular or satellite depends on its upload. Run NetPace on the vehicle's onboard computer, such as a Raspberry Pi, for a go or no-go answer before it leaves:

```bash
netpace --provider librespeed --server-url http://ground-station:8081/ --profile medium --no-download --min-upload 5Mbps --max-latency 150ms
```

Replace `ground-station` with your own server's name or address, and set the targets to what your video and telemetry need. Exit code `0` means go, `3` means a target was missed, and anything else means the check itself did not work ([Exit codes](#exit-codes)).

> [!WARNING]\
> **Run this only while the vehicle is stationary and safe.** The test fills the link on purpose, which can delay or cut off control and telemetry sharing it.

- **Test to where the traffic goes.** Put the [LibreSpeed server](#running-your-own-test-server) on the ground station, or on the relay server the video passes through. A public server near the vehicle measures a different path. A server on a public address is open to anyone who can reach it, so limit it with a firewall or stop it when you finish.
- **Data.** Each run uploads about 20 MiB. A smaller profile can fail a healthy link ([Checking the line against a target](#checking-the-line-against-a-target)).
- **Latency under load.** `--max-latency` checks the idle latency only. Compare it with the latency shown for the upload, which is closer to what video meets on a busy link.
- **More than one connection.** If the computer also has Wi-Fi, see [Testing over a chosen connection](#testing-over-a-chosen-connection).

A pass describes the link where and when you tested it. It does not promise coverage along the route or at altitude, and NetPace does not measure packet loss.

---

## Running your own test server

NetPace has a Docker Compose setup for each kind of server it can test against. Run one or both on a machine that stays on, such as a home server, and test against it from the other machines on your network.

| Server | Setup file | Port | Where the server comes from |
|---|---|---|---|
| LibreSpeed | [`compose.librespeed.yaml`](https://github.com/FrankRay78/NetPace/blob/main/docker/servers/compose.librespeed.yaml) | 8081 | The LibreSpeed project's official image |
| OoklaServer | [`compose.ooklaserver.yaml`](https://github.com/FrankRay78/NetPace/blob/main/docker/servers/compose.ooklaserver.yaml) | 8080 | Built on your machine from Ookla's own download |

NetPace distributes no OoklaServer binary or image. OoklaServer is Ookla's software, under Ookla's terms.

Neither server asks for a password, and anyone who can reach one can use your bandwidth through it. Keep them on your own network: do not forward their ports from your router.

### Supported hosts and prerequisites

Linux on x64 or ARM64, which includes 64-bit Raspberry Pi OS. NetPace checks both setups on both architectures. Docker Desktop on Windows and macOS is expected to work but is not checked. 32-bit ARM is not supported.

Both setups need:

- Docker Engine with the Compose plugin, version 2.17 or later (`docker compose version` shows it).
- A user that may run `docker`, or `sudo` in front of each `docker` command below.
- Docker set to start when the machine does. Many installs do this already, and `sudo systemctl enable docker` makes sure.
- `curl`, to download the setup file.

OoklaServer also needs a CPU with AES instructions. Check before you start:

```bash
grep -qw aes /proc/cpuinfo && echo "AES: yes" || echo "AES: no"
```

If the answer is `AES: no`, use the LibreSpeed setup. Building OoklaServer also needs the machine to reach `install.speedtest.net`.

### Starting the LibreSpeed server

On the server machine, in a folder you will keep:

```bash
curl -fsSLO https://raw.githubusercontent.com/FrankRay78/NetPace/main/docker/servers/compose.librespeed.yaml
docker compose -f compose.librespeed.yaml up -d
```

Then, from another machine on your network, replacing `pi.local` with the server's name or IP address:

```bash
netpace --provider librespeed --server-url http://pi.local:8081/
```

### Starting the OoklaServer server

On the server machine, in a folder you will keep:

```bash
curl -fsSLO https://raw.githubusercontent.com/FrankRay78/NetPace/main/docker/servers/compose.ooklaserver.yaml
docker compose -f compose.ooklaserver.yaml up -d
```

The first start builds the image, which downloads OoklaServer from Ookla. Then, from another machine on your network, replacing `pi.local` with the server's name or IP address:

```bash
netpace --server-url http://pi.local:8080/speedtest/upload.php
```

OoklaServer runs with the settings Ookla ships, so it updates itself and tries to obtain a TLS certificate when it starts. A certificate error in its log does not affect NetPace, which tests this server over plain HTTP.

### Stopping, restarting and logs

A server you have started keeps running, and comes back after the machine restarts. To stop and remove it, so that it stays down:

```bash
docker compose -f compose.librespeed.yaml down
docker compose -f compose.ooklaserver.yaml down
```

`up -d` starts it again. To read what a server has logged:

```bash
docker compose -f compose.librespeed.yaml logs
```

### Updating

To update LibreSpeed, download the setup file again and start it. NetPace moves the file to a newer LibreSpeed version once it has been checked:

```bash
curl -fsSLO https://raw.githubusercontent.com/FrankRay78/NetPace/main/docker/servers/compose.librespeed.yaml
docker compose -f compose.librespeed.yaml up -d
```

OoklaServer updates itself. To rebuild it from Ookla's current download, with a fresh base image and the latest setup file:

```bash
curl -fsSLO https://raw.githubusercontent.com/FrankRay78/NetPace/main/docker/servers/compose.ooklaserver.yaml
docker compose -f compose.ooklaserver.yaml build --pull --no-cache
docker compose -f compose.ooklaserver.yaml up -d
```

### Choosing the port

Put the port you want in a file named `.env`, in the same folder as the setup file. Add only the line for each server you run:

```
NETPACE_LIBRESPEED_PORT=9081
NETPACE_OOKLASERVER_PORT=9080
```

Run `up -d` again to apply it, and use the new port in the `netpace` command. Downloading the setup file again leaves `.env` alone, so the port survives an update.

### Opening the host firewall

Other machines must be able to reach the server's TCP port. Docker adds its own firewall rules for a published port, so on many hosts it is already reachable, even though `ufw status` does not list it. If another machine cannot connect, allow the port, using your own number if you changed it.

With `ufw`:

```bash
sudo ufw allow 8081/tcp    # LibreSpeed
sudo ufw allow 8080/tcp    # OoklaServer
```

With `firewalld`:

```bash
sudo firewall-cmd --permanent --add-port=8081/tcp    # LibreSpeed
sudo firewall-cmd --permanent --add-port=8080/tcp    # OoklaServer
sudo firewall-cmd --reload
```

---

## How a server is chosen

This is how a run picks a server when it was not handed one. A run naming its server with `--server-url` or `--server-id` skips all of it.

With neither, NetPace picks the server for you in two steps. The candidates are the entries of a `--server-file` where one was given, and Ookla's nearby servers otherwise.

**Screening.** Every candidate is sent a few quick requests, all at the same time, to answer one question: did it answer, and roughly how fast? Screening normally ends within about two seconds, no matter how many candidates there are or how many of them never answer. If no server has been ranked by then — as on a satellite link or a congested mobile connection — it waits up to ten seconds, so a slow link can still have a server chosen. A server that answers slowly is not thrown out — it is simply ranked below the quicker ones. Only a server that has not answered by the time screening ends drops out of the running.

**Measuring.** The fastest server that answered is then measured properly, with the full latency probe, and that is the figure NetPace reports. Everything after it — latency, download, upload — runs against that same server; NetPace does not switch servers part-way through a run.

`--no-latency` leaves nothing to rank the candidates by, so neither step happens: the first candidate is used, unscreened. That is the first server Ookla's list offers, or the first entry of a `--server-file`.

If nothing answered during screening, the run reports `Error: No servers available` on standard error. That is a network outcome rather than a fault in NetPace, so the exit code stays `0`, unless you set a target: a run that reached no server misses every target it was given, and exits `3` (see [Exit codes](#exit-codes)).

The cap on screening exists to stop a single pathological server stalling a run: before it was introduced, a server taking 20–60 seconds to answer each request could hold up a test for minutes. If you want a particular server regardless, `--server-id <id>` or `--server-url <url>` skips selection entirely.

`netpace servers -l` lists each discovered server, with its ID, and its screening latency, the same figure auto-selection ranks on. It gives every server the full ten seconds to answer, though, where a run stops waiting after about two seconds once a quicker server has answered, so a server that is slow to answer can show a latency here and still be passed over by a run. A server shown with `-` could not be reached at all, and a run would not have used it either. Rows stay in their listed order rather than being re-sorted by latency. Press Ctrl+C part-way through and the rows that had not answered yet stay blank instead: nothing had been decided about those servers.

## Choosing a profile

The `--profile` flag bundles per-request payload sizes, parallelism, and a total-byte cap into one switch. Pick the profile that matches your link, and NetPace adapts the traffic shape to suit it. `medium` is the default.

| Profile | Use it when… | Total per run (down + up, approx) |
|---|---|---|
| `tiny`   | IoT / 10 MB-month plans — minimal traffic, single small request | ≤ 2 MiB (~245 KB + ~50 KB) |
| `small`  | Cellular / metered — small budget, modest parallelism | ≤ 12 MiB (~10 MiB + ~2 MiB) |
| `medium` | Typical home broadband — the default | ≤ 125 MiB (~100 MiB + ~20 MiB) |
| `large`  | Fibre / business — saturates gigabit links | ≤ 1.25 GiB (~1 GiB + ~211 MiB) |
| `mega`   | Inter-DC / 10 Gbps — saturates fibre, see warning below | ≤ 12 GiB (~10 GiB + ~2 GiB) |

The approximate figures are what an Ookla run actually moves, and the ≤ figure is the profile's ceiling. A run can move less than its ceiling, because most profiles schedule fewer upload bytes than their upload ceilings allow. A profile's ceilings bind both providers, but the request sizes under them are each provider's own, so a LibreSpeed run moves a slightly different amount inside the same ceiling: its downloads come in whole mebibytes, which makes `tiny` about 1 MiB down rather than about 245 KB.

The figures count the download and upload transfers alone. Choosing a server and the latency probes add traffic that neither these figures nor the CSV byte columns include, so allow some headroom on a capped line.

Decision guide:

- Cellular or metered IoT? → `--profile small` (or `tiny` for the most miserly plans, where a speed that reads low is acceptable; see [Checking the line against a target](#checking-the-line-against-a-target)).
- Most users / home broadband? → no flag needed (`medium` default).
- Gigabit fibre or business link? → `--profile large`.
- 10 Gbps inter-DC saturation? → `--profile mega`.

You can still pin a hard cap on top of a profile — the profile sets per-request shape, `--download-size` / `--upload-size` override only the total cap:

```bash
netpace --profile large --download-size 200
```

Each takes a whole number of mebibytes, one or more. A value below one caps a test at nothing to measure, so `--download-size 0`, `--upload-size -1` and anything that is not a whole number are refused before any test runs, with a message naming the option and the range, and exit `2`. The value is refused whatever else is on the command line, so `--download-size 0 --no-download` is refused too rather than excused by the download test not running.

> [!WARNING]\
> **`--profile mega` uses undocumented OoklaServer payloads** (`5000`, `6000`, `7000`)
> which are not part of the historic Speedtest.net Flash-client array. The selected
> server may not host them; future OoklaServer releases may break this profile. If
> `mega` returns short reads or errors, fall back to `--profile large`. See
> [docs/architecture/download-upload-size-controls.md](https://github.com/FrankRay78/NetPace/blob/main/docs/architecture/download-upload-size-controls.md)
> for the per-request payload tables and the fallback strategy.

---

## Choosing how many connections

How hard a test pushes the line decides what it reads. A single connection may never fill a fast link, so the speed reads low. Many connections fill it, which is what a saturation test is for. `--connections <n>` lets you set that load yourself, as a whole number from 1 to 32:

```bash
netpace --connections 1
```

`--connections` overrides one part of the profile and nothing else. The profile still decides the per-request payload sizes, how many requests there are, and the total-byte caps:

```bash
netpace --profile large --connections 2
```

That runs Large's payloads and Large's 1 GiB download cap, but never more than two transfers at once in either direction. Leave `--connections` out and the profile's own count applies, exactly as before: Tiny 1, Small 2, Medium 4, Large 16, Mega 32.

The number is a **maximum**, not a target. A profile only has so many requests to make — Tiny makes a single download request — so a small profile can finish without ever reaching the maximum you asked for. A profile needs at least as many requests as the count you ask for, and each provider schedules its own number of download requests. Ookla schedules 4 for Small, 10 for Medium, 60 for Large and 200 for Mega, so counts of 16 or 32 need Large or Mega to be reached at all. LibreSpeed schedules 8 for Small, 32 for Medium, 160 for Large and 800 for Mega, so Medium can reach 32 connections there. Tiny makes a single download request on both.

Reach for it when:

- You are tuning your router's queue settings (SQM) and need every run to push the line the same way, so the before and after are comparable.
- You want the speed of one ordinary file transfer: that is `--connections 1`.
- You are on a fast link with a small data allowance — use Small or above with a count no higher than the profile's request count, such as `netpace --profile small --connections 4`. Small's whole download plan is only about 12 MiB, so it cannot overshoot by much whatever count you set. Avoid a high count on Large or Mega with a small `--download-size`: as the note below explains, that can move several times the cap.

> [!NOTE]\
> More connections means more data in flight when a cap is reached. NetPace stops scheduling transfers and cancels those still running once the total-byte cap is hit, so the bytes actually transferred can overshoot the profile's cap (or `--download-size` / `--upload-size`) by roughly what was in flight at that moment — and that overshoot grows with the connection count. On a metered connection, choose the profile and the connection count together.

---

## Writing a duration

Two options take a length of time: `--time-limit`, which bounds one run, and `--delay`, which separates repeated runs under `--count` and `--loop`. Both read a value the same way, in either of two forms:

| Form | Examples | Means |
|---|---|---|
| A whole number with a unit | `30s`, `10m`, `2h`, `1d` | seconds, minutes, hours or days |
| Hours, minutes and seconds | `00:00:30`, `00:10:00`, `02:00:00` | exactly that, up to `23:59:59` |

The unit letter is lower case, and the number is whole: `1.5h` and `1h30m` are not accepted, so write `90m` instead. Thirty days is the longest either option takes, and only the suffixed form reaches it: the hours field of `HH:MM:SS` stops at 23, so for a day or longer use the suffixed form, such as `2d` or `48h`, up to `30d`.

Anything else is refused before any test runs, with a message naming the option, the value you gave and a value that would have worked, and exits `2`. A bare number is refused too, with a message saying it needs a unit and suggesting one. That is deliberate: `--delay 5` looks like five seconds, and nothing about a run that waits five days instead would be obvious from a log the next morning.

`--time-limit` needs more than zero. `--delay` accepts zero, which is its default.

## How long a run may take

Every run is bounded. Left alone it ends after ten minutes, and `--time-limit` sets a bound of your own:

```bash
netpace --time-limit 2m
```

The value is written the way [Writing a duration](#writing-a-duration) describes, and must be more than zero.

A run that reaches the limit has not failed. NetPace ends it and reports what it measured up to then, in the same output and with the same exit code as a run that finished on its own. The one exception is a limit reached before a server was chosen: there is nothing to measure against, so the run ends as one with no server available does, with that error and, under `--fail-on`, exit code `4`.

Otherwise:

- A download or upload in progress reports a figure for the data it delivered before it stopped, measured over the time it ran. If it had delivered nothing yet and none of its requests had failed, it is reported as a test the run never reached.
- A latency test in progress reports a figure from the probes answered so far. If none had answered, it is reported as a test the run never reached.
- A test the run never reached is reported the way a test you switched off is: no line under `--simple`, no field in the `--minimal` line, an empty cell in CSV, an absent field in JSON, no row in the table on screen. If no test has anything to show, no table is drawn.
- Requests stopped at the limit count as neither successes nor failures, so `--fail-on` is tripped by real failures only.
- Nothing is printed about the limit, in any output format.

Under `--count` and `--loop` each run gets the limit afresh, and the `--delay` between runs does not count towards it.

Reach for it when:

- You run NetPace from cron or a systemd timer and need every run to finish before the next one starts, whatever the server does. The ten minute default already does this for you, as long as runs start more than ten minutes apart.
- You run NetPace with `--loop` and want a stuck server to cost one run rather than stall the loop.
- You want a quick reading and would rather have a rough figure soon than an exact one eventually.

To see where a run was cut short, pass `--diagnostics`: every request stopped at the limit is recorded as cancelled, with a reason naming the time limit, and counted among its test's cancelled requests.

---

## Choosing a colour theme

A theme is a standing preference rather than a per-run choice, so you set it once with the `NETPACE_THEME` environment variable — in your shell profile, say — and every command picks it up:

```bash
export NETPACE_THEME=green
```

| Theme | What it looks like |
|---|---|
| `default` | NetPace's own colours. What you get when `NETPACE_THEME` is unset or empty. |
| `plain` | No colour and no bold anywhere. The live table still says how each test went, by its mark and its failed count. |
| `green` | A green-led look, in mid-tone greens chosen to read on a light terminal as well as a dark one. The brighter green of the pair the `--help` lettering is drawn in is the one exception: it reads on a dark terminal and washes out on a light one, which costs you nothing, because the lettering says the product name and no more. |
| `halloween` | An orange-led look for Halloween, with purple beside it and green for what has finished. Chosen by name, never by the date. |
| `solar` | A warm look in yellows and oranges, with tan and brown for what is quiet, in tones chosen to read on a light terminal as well as a dark one. A finished test is marked in yellow, and a partly or wholly failed one in orange. |

Names are matched without regard to case, so `GREEN` and `green` are the same request. Set the variable to something that is not a theme and NetPace says so on the error stream, naming the theme it is drawing in instead — the run is never stopped by a typo. `--quiet` suppresses that notice along with the result. Errors are not suppressed (see [Where errors are written](#where-errors-are-written)).

The theme reaches every screen a person reads: the speed test, `servers` in all its forms, and `--help`. Both `--help` screens open with the product name drawn large, in plain ASCII characters, so the lettering is the same characters on every console and in every monospace font. The `default` theme draws it in the same yellow as the help headings; the other themes draw it in two of their colours, one for `Net` and one for `Pace`. The colours are purely decorative, so the lettering says the same thing under `plain` or `NO_COLOR`, where it is drawn without colour. The theme never reaches output another program parses — `--csv` and `--json` are byte-for-byte the same whatever the theme is. `--file` output is always written without colour, and `--minimal` and `--simple` have no colour to change.

Colour never carries meaning on its own in anything NetPace composes itself, and there is no exception. Where colour is only decoration, as in the `--help` lettering, losing it loses nothing. A failure is marked by the word `Error:`, and in the live table each test carries a mark of its own — `✓` for a clean run, `!` where some requests failed, `✗` where every one did or the measurement could not be taken at all. Where a test reports how many of its requests failed, a `Failed` column appears beside the marks with the count. So the table reads the same where you cannot tell the colours apart or have turned colour off entirely. Where the terminal cannot draw those marks either, `OK`, `!` and `X` stand in for them.

If you have set `NO_COLOR` — the [convention](https://no-color.org/) for asking every program on the machine to stop colouring its output — that wins, and NetPace draws the `plain` theme whatever `NETPACE_THEME` says.

---

## Where errors are written

Every error NetPace reports goes to standard error, in every output format and from every command: a measurement that failed, an option the parser rejects, a combination of options it refuses, and an operational fault such as a `--file` target that cannot be written. Standard output and a `--file` target carry the result and nothing else, so a script reading `--csv`, `--json`, `--minimal` or `--simple` never meets a line that is not part of its format, and a log on a schedule collects results only.

At a terminal both streams land on the screen, so an error still appears where you are reading. Redirect the result and the error still reaches you:

```bash
netpace --csv > result.csv           # the row goes to the file, the error to the screen
netpace --csv > result.csv 2> err.log # or capture the error too
```

Each error is one unbroken line, however narrow the terminal, so a reader taking the stream a line at a time sees the whole message. Errors follow the same colour rules as everything else: `NO_COLOR`, the `plain` theme, and whether the stream itself is a terminal (see [Choosing a colour theme](#choosing-a-colour-theme)).

`--quiet` does not suppress errors. It silences the result; an error still reaches standard error, with or without `--file`.

Where an error is written does not change the exit code: a network condition is still data, and [Exit codes](#exit-codes) sets out what each outcome exits with.

---

## Detecting failed measurements

A speed test runs many small requests in parallel and reports the aggregate throughput. If some of those requests fail (a dropped connection, a TLS error, a timeout, or a server that rejects the transfer), NetPace does **not** silently treat them as zero-speed data — it counts them, so you can tell a genuinely slow link from a server that isn't transferring at all.

The speed is about the link, so it counts every byte that arrived, including the bytes of a request that then failed. A slow link whose transfers the server keeps cutting off still reports close to what it carries, rather than a fraction of it. The speed reads zero only where nothing moved at all, such as a connection refused or a TLS handshake that failed. An upload the server rejects still counts what it sent, because the body goes out before the rejection comes back. The counts, not the figure, are what tell you a test failed.

Every output format carries the counts:

**Default** — a `Failed` column appears as soon as a test finishes with failures, and the test's mark says which kind of failure it was. A test whose every request failed reports the speed of whatever those requests moved before they failed (zero in the example below, where nothing arrived) and no latency under load: its probes never saw a loaded line, so those cells stay blank.
```
    Test          Done       Speed   Latency   Jitter     Failed
✓   Pinging       100%                 24 ms     3 ms
!   Downloading   100%    513 Mbps     60 ms     4 ms   1 of 150
✗   Uploading     100%       0 bps                      32 of 32
```

**`--simple`** — the same annotation, on the line of the test it belongs to:
```
Ping: 24 ms
Download: 513 Mbps
Upload: 0 bps (32 of 32 requests failed)
```

**`--minimal`** — the same annotation, after the figure of the test it belongs to:
```
2026-10-16 08:21:17, Latency: 24 ms, Download: 513 Mbps, Upload: 0 bps (32 of 32 requests failed)
```

**CSV** — a `…SuccessCount` and `…FailureCount` column sits next to each speed column, and a test where nothing arrived reports a speed of `0` beside the counts that say so. Its latency-under-load cells are empty rather than `0`: a transfer whose every request failed never loaded the line, so there was nothing to measure.
```
Timestamp,LatencyMilliseconds,JitterMilliseconds,DownloadSpeedBitsPerSecond,DownloadSuccessCount,DownloadFailureCount,DownloadBytesProcessed,DownloadLatencyMilliseconds,DownloadLowestLatencyMilliseconds,DownloadHighestLatencyMilliseconds,DownloadJitterMilliseconds,UploadSpeedBitsPerSecond,UploadSuccessCount,UploadFailureCount,UploadBytesProcessed,UploadLatencyMilliseconds,UploadLowestLatencyMilliseconds,UploadHighestLatencyMilliseconds,UploadJitterMilliseconds,LocalIPAddress,Hostname,ServerId,ServerLocation,ServerSponsor,ServerUrl,DeviceId
1980-01-01T10:05:00+01:00,24,5,512600000,150,0,106430464,61,34,148,14,0,0,32,0,,,,,192.168.1.1,test-host,1234,London,Foo Telecom,http://speedtest.foo.example:8080/speedtest/upload.php,
```

**JSON** — each test that ran gains integer `…SuccessCount` / `…FailureCount` fields alongside its speed. A test where nothing arrived reports `0` with the counts beside it, exactly as the other formats do, and leaves out its latency-under-load fields, since nothing was measured. Only a test you skipped (`--no-download`, `--no-upload`) omits its fields entirely:
```json
{ "UploadSpeedBitsPerSecond": 0, "UploadSuccessCount": 0, "UploadFailureCount": 32, … }
```

The counts are the whole signal — no output format adds a prose warning on top of them. `--quiet` suppresses them along with the rest of the output; use `--fail-on` to detect an all-failed measurement in that mode. A measurement that failed outright, and so reported no counts, still writes its `Error:` line to standard error under `--quiet` ([Where errors are written](#where-errors-are-written)).

### Diagnosing a failure with `--diagnostics`

The counts tell you *that* requests failed. `--diagnostics` tells you *why*, and does it from one run — which is the whole point of the switch, because a bug report that needs a second run is a conversation rather than a report.

By default the records go to the error stream, never to the result stream, so the two can be captured separately:

```bash
netpace --json --diagnostics > result.json 2> diagnostics.log
```

Or name a file and skip the redirection altogether (see [Writing the records to a file](#writing-the-records-to-a-file)).

The result is byte-for-byte what the same invocation produces without the switch, in every output format — so adding `--diagnostics` to a script that parses `--csv` or `--json` cannot break the parsing. Without the switch, the error stream carries only what went wrong ([Where errors are written](#where-errors-are-written)) the notice about an unrecognised `NETPACE_THEME` (see [Choosing a colour theme](#choosing-a-colour-theme)), and a line for each target the run missed (see [Checking the line against a target](#checking-the-line-against-a-target)). A test's records come before the lines about the targets it missed. At a terminal with nothing redirected, the records appear after the result, leaving the live table intact. A failed test's records are written before its error, so the stream reads what was attempted before what went wrong.

`--diagnostics` works alongside whichever output format you chose, and is unaffected by `--quiet`. It never writes to the `--file` target.

Each line is one record, as `key=value` pairs (an excerpt — a real run also carries the `screening` and `latency` test blocks, with `server.selected` between them: the choice is recorded as soon as it is made, which is before the chosen server's latency is measured). If `NETPACE_THEME` names no theme, its one-line notice comes first on the same stream, ahead of the records:

```
ts=1980-01-01T10:05:00.000 event=run.start version=0.25.0 runtime=".NET 10.0.0" os="Linux 6.8.0-137-generic" arch=x64
ts=1980-01-01T10:05:00.000 event=run.invocation args="--json --diagnostics"
ts=1980-01-01T10:05:05.000 event=server.selected id=1234 sponsor="Foo Telecom" location="London, GB" url=http://speedtest.foo.example:8080/speedtest/upload.php selection=auto-latency latency_ms=12
ts=1980-01-01T10:05:10.000 event=test.start test=upload
ts=1980-01-01T10:05:11.412 event=request test=upload seq=1 url=http://speedtest.foo.example:8080/speedtest/upload.php status=failed bytes=0 duration_ms=1203 reason="The SSL connection could not be established, see inner exception. <- Authentication failed because the remote party sent a TLS alert: 'HandshakeFailure'." exception=HttpRequestException
ts=1980-01-01T10:05:11.662 event=probe test=upload seq=1 url=http://speedtest.foo.example:8080/speedtest/latency.txt status=ok bytes=9 duration_ms=58
ts=1980-01-01T10:05:25.000 event=test.end test=upload requests=8 succeeded=0 failed=8 cancelled=0 bytes=0
ts=1980-01-01T10:05:30.000 event=run.end exit=0
```

What the records cover:

| Event | What it says |
| --- | --- |
| `run.start` | The NetPace version, the .NET runtime, the operating system and the architecture. |
| `run.invocation` | How NetPace was invoked. |
| `server.selected` | The server used, its `id=` where it has one, and `selection=`: `auto-latency`, `server-id`, `server-url` or `first-in-list`. `latency_ms` is the screening figure that chose it, and is absent when latency played no part in choosing. |
| `test.start` / `test.end` | Which tests ran — `screening`, `latency`, `download`, `upload` — and, on `test.end`, the total `requests`, how many `succeeded`, `failed` or were `cancelled`, and the `bytes` they moved between them, whatever their outcome. Those totals cover exactly the `request` lines above them, so the two always reconcile, and the `bytes` figure is the one the reported speed is built from. `probe` lines are not among them. |
| `request` | One per request, with its sequence number, address, outcome, bytes, duration and — where it did not succeed — the `reason` and, if an exception was involved, its `exception` type. `status=` is `ok`, `failed` or `cancelled`. `bytes=` is what that request moved before it ended, so a request the server cut off partway reports what had arrived rather than nothing. |
| `probe` | One per latency probe sent *during* a download or upload, to measure the latency of the line while it is loaded. It carries a `request` line's fields, `status=` included, and is numbered in its own run of `seq` numbers, so it never displaces one of the transfer's requests — `event=` and `seq=` together identify a record within a test, since a probe and a transfer request can share a number. `--minimal`, `--simple` and `--no-latency` all send no under-load probes, so a run with any of them carries no `probe` line at all. |

Every line repeats enough to stand alone, so `grep status=failed diagnostics.log` is a complete triage pass. Nothing is summarised away: every measured request gets its own record, including the latency probes made while choosing a server. Two kinds of request are not recorded individually: the initial server-list fetch, whose failure surfaces as the run's error instead; and a screening request that finishes after the selection ceiling has already passed, which arrives too late for the `test.end` it would belong to and is dropped so that summary stays exact — so a candidate you expected to see may be absent rather than untried. One request appears that you did not ask for: the upload test resolves its endpoint with an empty probe POST first, which takes the opening `seq` numbers of that test and reads `bytes=0`, so `test.end requests=` counts one more than the uploads measured (more, if the server redirects several times).

The download and upload tests also each send a small latency probe at most about four times a second while they run, to measure the latency of the line under load, and every one of those gets a `probe` line of its own — except under `--minimal`, `--simple` or `--no-latency`, which send none. They are deliberately not `request` lines: a probe is something the test does alongside its measurement rather than part of it, so `test.end` totals none of them and keeps reconciling with the transfer's own `request` lines. A probe that was still waiting when the transfer ended reads `status=cancelled reason="transfer ended"`, or `reason="run time limit reached"` where the run's time limit is what ended the transfer, and one that errored reads `status=failed` — neither fails the transfer, and a run of them means the under-load figure came from fewer probes than went out, or from none. These probe lines carry the raw under-load samples; the average and the jitter computed from them are on each transfer's row of the live table, and the lowest and highest are available only to `NetPace.Core` consumers, on the transfer result. A transfer shorter than the probe interval produces no probe line at all. The probes made while *choosing* the server, and then measuring it, are a different thing: there the probes are the measurement, so the `screening` and `latency` tests record them as ordinary `request` lines and count them.

Record volume is driven by how many servers the feed offers — roughly three records per candidate screened — on top of the request counts your `--profile` sets and up to about four probe lines per second of transfer, so expect a few hundred lines from a default run.

Under `--count` or `--loop`, `run.start`, `run.invocation` and `run.end` appear once, and the test and request records repeat per iteration.

#### Writing the records to a file

`--diagnostics-file` takes a path and writes the records there instead of to the error stream:

```bash
netpace --json --diagnostics-file diagnostics.log > result.json
```

This is the one to reach for when you have been asked to attach the records to a bug report. It turns diagnostics on by itself, so `--diagnostics` alongside it adds nothing, and it needs no `2>` redirection, whose syntax differs between shells. The file holds the same records `--diagnostics` writes to the error stream, with the `run.invocation` record naturally naming the options you actually passed, and no record reaches the error stream at all, so a failing run still shows you its `Error:` line on screen while the records go quietly to the file.

By default the file is replaced on every run, so each one describes a single run. `--diagnostics-file-mode append` keeps whatever the file already holds and writes the new run's records after it, which is what you want when a cron line or a scheduled task starts NetPace afresh each time and you need the records for the run that went wrong hours later. Each run's records still open with their own `run.start` line, so the runs in an appended file can be told apart, and a file whose last line was left unfinished gets a line break before the first new record rather than having one joined onto it. `--diagnostics-file-mode overwrite` is the default and asks for today's behaviour explicitly.

Note that `--file-mode` does not reach the diagnostics file and `--diagnostics-file-mode` does not reach the `--file` target: each option governs its own file, so you can append your diagnostics while replacing your results, or the other way round. The two defaults differ, `append` for `--file-mode` and `overwrite` for `--diagnostics-file-mode`, because a results file is a log you add rows to while a diagnostics file describes one run. `--diagnostics-file-mode` on its own, with no `--diagnostics-file`, does nothing at all and does not turn diagnostics on.

The diagnostics file is opened before the first test, so a path that cannot be written stops the run there and then with a message naming the file and what to do, and exits `1`. Giving the option no path is refused before the run starts at all, and exits `2`. If writing fails later, once the run is under way, NetPace says so once on the error stream and leaves the result and the exit code alone. That message is a warning, not an `Error:` line, so a script watching for errors does not mistake the run for a failed one, and `--quiet` does not hide it.

### Exit codes

By default the exit code reports only whether **NetPace itself** functioned. Network conditions like a total outage, 100% request failure, or no servers found are *data*, not errors, and NetPace will exit `0`. So a `0 bps` measurement still exits `0`: inspect the counts (or use `--fail-on`) to detect it. Two opt-ins change that, and only when you ask for them: `--fail-on` and a `--min-download`, `--min-upload` or `--max-latency` target.

Each kind of non-zero outcome has a code of its own, so a cron line or a monitoring check can tell from the code alone whether to fix the command or chase the ISP:

| Code | Meaning |
|---|---|
| `0` | NetPace ran, and met every opt-in condition that was asked for |
| `1` | Operational fault: the command line was usable, but NetPace could not do its job. The `--file` or `--diagnostics-file` output could not be written, the `--server-file` list could not be read, the `--server-id` given is not among the nearby servers or in the `--server-file`, or the `--local-ipaddress` address is not one of this machine's |
| `2` | Usage error: the command line itself cannot be run. An unknown option, a missing or unusable value, or a forbidden combination such as two output formats at once. Decided before any test runs |
| `3` | A `--min-download`, `--min-upload` or `--max-latency` target was missed |
| `4` | `--fail-on` was triggered by a failed measurement, or by a measurement that never ran |

What separates `1` from `2` is whether the command line alone decides it. A refusal you would get on any machine for the same arguments is a usage error. A failure that depends on what the run met, such as a file system, a permission, the list of nearby servers or the machine's addresses, is an operational fault.

Where more than one applies to a run, the most serious is reported: a usage error (`2`) over an operational fault (`1`) over a `--fail-on` trigger (`4`) over a missed target (`3`). A usage error is decided before any test, so it is reported ahead of an operational fault the run would otherwise have met: a command line that is refused on its own terms and also names an unreadable `--server-file` exits `2`.

Those are the only codes NetPace itself chooses. A process ended from outside, by a second Ctrl+C or by a service manager stopping it, exits with whatever code the operating system gives it.

**The rule covers every command, not just a speed test.** `netpace servers`, `netpace servers --latency` and `netpace servers --fastest` each report an empty server list, and a failed or timed-out attempt to fetch it — and exit `0` for both. A list no server answered on only arises where screening runs: `--fastest` reports it, `--latency` shows `-` against each row, and both exit `0`. Pressing Ctrl+C exits `0` as well, wherever you press it, and reports no error — it leaves whatever had already been drawn on screen. A script that wants to know whether servers were found reads standard error, where each of these conditions is reported, not the exit code.

If you want a failed measurement to fail the process, opt in with `--fail-on`. It applies to a speed test; the `servers` command has no opt-in of its own:

| Value | Exits non-zero when… |
|---|---|
| `none` | Never — measurement outcomes don't affect the exit code |
| `total` | A requested test is all-failed (no request succeeded) |
| `partial` | Any request in a requested test failed (strict; intended for pristine-run checks) |

A measurement that never ran at all — the network was down, or no server could be reached — counts as worse than an all-failed one, so it meets either threshold.

`--fail-on` is fail-fast and uniform across single runs, `--count`, and `--loop`: NetPace exits `4` at the first measurement that meets the threshold.

```bash
# Treat a totally-failed test as a failure
netpace --fail-on total
```

#### Checking the line against a target

A scheduled run can say whether the line met the level you pay for. `--min-download` and `--min-upload` set a speed the run must reach, `--max-latency` a latency it must stay under, and any combination of the three may be given:

```bash
# Alert when the line falls short of a 100/20 plan
netpace --quiet --min-download 50Mbps --min-upload 10Mbps --max-latency 40ms
```

A speed takes any unit NetPace displays a speed in: bits or bytes per second, SI or IEC, at any scale (`Kbps`, `Mbps`, `Gbps`, `MBps`, `Mibps` and so on). The scale prefix is read in any case, so `50mbps` and `50Mbps` are the same, but `b` and `B` are not: `50MBps` is 50 megabytes a second, eight times `50Mbps`. Decimals are accepted (`2.5Mbps`). `--max-latency` takes milliseconds, and is checked against the idle latency, the headline figure every output format reports. `--unit`, `--unit-system` and `--unit-scale` change how the result is displayed and have no effect on how a target is read.

A target is missed when the figure is below a minimum or above a maximum. A figure exactly at its target meets it, a test whose every request failed measures zero and so misses any minimum, and a target with no figure at all to compare, because no server could be reached, is missed too. When a target is missed:

- The result is written exactly as it would be without the targets, in every output format and in a `--file` target.
- One line per missed target goes to standard error, naming the measurement, the figure measured where there is one, and the target. `--quiet` does not suppress it.
- NetPace exits `3`.

So a cron line or a systemd timer can act on the exit code with no wrapper script: `0` means the line met every target, `3` means it fell short, and `1` still means NetPace itself did not work. An operational fault (`1`) or a `--fail-on` trigger (`4`) is reported ahead of a missed target, whatever the targets say.

A target answers one question about one run, so it is refused, before any test runs, alongside `--loop` or `--count` above 1, and alongside the `--no-` switch for its own test. Schedule repeated checks with cron, a systemd timer or Windows Task Scheduler. A value with no unit, an unrecognised unit, or a value that is not positive is refused the same way, with a workable example. Pressing Ctrl+C writes no target lines and exits `0`, as it does today.

Give a speed target enough data to be judged on. The less a run moves, the further short of the line's speed it reads, most of all over a long round trip such as cellular or satellite. `--profile tiny` reads so low that a healthy line can miss a target it meets, so do not set a speed target with it, and `small` can fall short on a faster line. Where data is limited and only the upload matters, `--profile medium --no-download` tests it properly for about 20 MiB a run.

Targets are not marked in CSV or JSON output: both carry the plain figures, and a script reading them compares the numbers itself.

---

For more options and details, run:  
```bash
netpace --help
```

To report problems or suggest features, visit [GitHub Issues](https://github.com/FrankRay78/NetPace/issues).
