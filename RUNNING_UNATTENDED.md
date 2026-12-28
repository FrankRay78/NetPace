# Running NetPace unattended

This guide takes an always-on Linux machine, such as a Raspberry Pi or a home server, from nothing to a speed test that runs on a schedule, logs each result and records when your line falls short. The same `netpace` command runs from Windows Task Scheduler.

The examples use two machines:

- `pi-router`, cabled straight into your router. It tests the internet line.
- `pi-upstairs`, wherever the connection feels slow. It is optional, and [tests your own network](#test-your-own-network) against `pi-router`.

## Install NetPace

Pick a route from [Installing NetPace](INSTALLATION.md). The examples expect the command at `/usr/local/bin/netpace`, which is where this puts a [release binary](INSTALLATION.md#any-platform-release-binaries) downloaded into the current folder. Take the `linux-arm64-aot` archive on a 64-bit Pi, `linux-arm-aot` on a [32-bit one](INSTALLATION.md#32-bit-arm-linux-raspberry-pi-os-and-other-armhf-boards) and `linux-x64-aot` on a PC. Put its version and platform in the command:

```bash
sudo tar --no-same-owner -xzf netpace-{version}-linux-arm64-aot.tar.gz -C /usr/local/bin netpace
```

If you installed it another way, put the path that `command -v netpace` prints in place of `/usr/local/bin/netpace` below. Cron and systemd do not search the same folders your shell does.

Then make a folder for the scripts and logs:

```bash
mkdir -p ~/netpace
```

## Choose a server

List the servers near you [with the latency of each](USER_GUIDE.md#how-a-server-is-chosen), and copy the URL of one:

```bash
netpace servers -l
```

The schedule names that server with `--server-url`, so every row is measured against the same one. Left to choose, NetPace may pick a different server on another run, and a busy server looks like a slow line. See [Choosing a server to test against](USER_GUIDE.md#choosing-a-server-to-test-against).

## Write the line test

Save this on `pi-router` as `~/netpace/line-test.sh`. Replace the server URL with the one you copied, and the three targets with figures that suit your line:

```bash
messages=$(/usr/local/bin/netpace \
  --server-url http://speedtest.example.net:8080/speedtest/upload.php \
  --profile small \
  --time-limit 5m \
  --csv --file "$HOME/netpace/internet.csv" --quiet \
  --device-id pi-router \
  --min-download 50Mbps --min-upload 10Mbps --max-latency 40ms 2>&1)
status=$?

# NetPace's messages carry no time, so date each line.
if [ -n "$messages" ] || [ "$status" -ne 0 ]; then
  printf '%s\n' "${messages:-netpace exited $status}" | sed "s/^/$(date -Is) /" >> "$HOME/netpace/internet-errors.log"
fi

# Exit code 3 means a target was missed.
if [ "$status" -eq 3 ]; then
  echo "$(date -Is) $(printf '%s' "$messages" | tr '\n' ' ')" >> "$HOME/netpace/internet-alerts.log"
fi

exit "$status"
```

Each run leaves up to three things behind:

- A row in `internet.csv`. `--file` appends and writes the header once ([Collecting CSV in a log](USER_GUIDE.md#collecting-csv-in-a-log) shows what that looks like), and `--device-id` [labels the machine](USER_GUIDE.md#a-label-for-the-machine---device-id).
- Anything NetPace reported on standard error, in `internet-errors.log` ([where errors are written](USER_GUIDE.md#where-errors-are-written)). `--quiet` keeps the result out of it. A run that fails without a message logs its exit code there.
- A line in `internet-alerts.log`, only when the line missed a target. A run that fails with any other exit code writes no alert, so check the errors log now and then.

The alerts come from `--min-download`, `--min-upload` and `--max-latency`: see [Checking the line against a target](USER_GUIDE.md#checking-the-line-against-a-target) and [Exit codes](USER_GUIDE.md#exit-codes). To be told without looking, add a command that sends an email or a push notification beside the line that writes the alert.

Run it once by hand, then look at what it wrote:

```bash
sh ~/netpace/line-test.sh
cat ~/netpace/internet.csv
```

If `internet.csv` is missing or empty, `internet-errors.log` says why.

### Stay within a data cap

Every run moves real data, and the schedule multiplies it. `--profile` bounds what one run's transfers move: pick one for your allowance from the table in [Choosing a profile](USER_GUIDE.md#choosing-a-profile). A small profile may not fill a fast line, so its speeds can read low. Use one profile for the whole log, so its rows compare.

### Make sure every run ends

`--time-limit 5m` ends a stuck run well before the next one starts. Keep it shorter than the gap between runs if you change the schedule. A run cut short still logs what it measured, and a target for a figure it never reached counts as missed. See [How long a run may take](USER_GUIDE.md#how-long-a-run-may-take).

## Schedule it

Use cron or a systemd timer, not both. Both examples run the line test every half hour.

### With cron

Open your crontab with `crontab -e` and add:

```cron
0,30 * * * * sh $HOME/netpace/line-test.sh
```

### With a systemd timer

Save the service as `~/.config/systemd/user/netpace-line.service`, creating the folder if it is not there:

```ini
[Unit]
Description=NetPace line test

[Service]
Type=oneshot
ExecStart=/bin/sh %h/netpace/line-test.sh
```

Save the timer beside it as `netpace-line.timer`:

```ini
[Unit]
Description=Run the NetPace line test every half hour

[Timer]
OnCalendar=*:00,30

[Install]
WantedBy=timers.target
```

Start the timer, and let it keep running when you are logged out:

```bash
systemctl --user daemon-reload
systemctl --user enable --now netpace-line.timer
sudo loginctl enable-linger $USER
```

`systemctl --user list-timers` shows when it next runs. A run that exits with anything but `0` shows as failed in `systemctl --user status netpace-line.service`, which is expected after a missed target. The timer still starts the next one.

## Test your own network

A public server cannot tell a slow line from a slow house network. A test server on your own network can: run a LibreSpeed server on `pi-router`, following [Running your own test server](USER_GUIDE.md#running-your-own-test-server) (it needs a 64-bit system), and test against it from `pi-upstairs`.

On `pi-upstairs`, [install NetPace](#install-netpace) and save this as `~/netpace/local-test.sh`, replacing `pi-router.local` with the name or IP address of your `pi-router`:

```bash
messages=$(/usr/local/bin/netpace \
  --provider librespeed --server-url http://pi-router.local:8081/ \
  --time-limit 5m \
  --csv --file "$HOME/netpace/local.csv" --quiet \
  --device-id pi-upstairs 2>&1)
status=$?

if [ -n "$messages" ] || [ "$status" -ne 0 ]; then
  printf '%s\n' "${messages:-netpace exited $status}" | sed "s/^/$(date -Is) /" >> "$HOME/netpace/local-errors.log"
fi

exit "$status"
```

Schedule it a quarter of an hour after the line test, so the two do not compete for the network. With cron:

```cron
15,45 * * * * sh $HOME/netpace/local-test.sh
```

With systemd, set up and start the same two units under the name `netpace-local`, running `local-test.sh` with `OnCalendar=*:15,45`.

## Read the logs

This shows the time, the latency in milliseconds, then the download speed and failed requests, then the upload speed and failed requests. Speeds are in bits per second, so divide by 1,000,000 for Mbps. [Numeric values in CSV](USER_GUIDE.md#numeric-values-in-csv) describes every column.

```bash
cut -d, -f1,2,4,6,12,14 ~/netpace/internet.csv | column -s, -t | less
```

These numbers keep working when you upgrade, because the built-in columns keep their positions until a new major version. A later release may still add columns after them, so [start a new log](USER_GUIDE.md#when-the-columns-change-start-a-new-log) when you upgrade to one that does.

Look for:

- **A slow patch:** the download or upload figure drops for several rows, or at the same time each day.
- **Failed requests:** a count above zero means transfers broke, not only slowed ([Detecting failed measurements](USER_GUIDE.md#detecting-failed-measurements)).
- **A gap:** a run that could not reach or measure the server adds no row. `internet-errors.log` says what went wrong and when, and an alert is written too. Where neither log has anything for the gap, the machine was probably off, its disk was full or the schedule stopped.

With a second machine, compare `local.csv` over the same hours. Its gaps are explained in `local-errors.log` on `pi-upstairs`, and it writes no alerts. Compare each log with its own normal figure rather than with each other, since the two tests use different profiles and servers.

| Line test | Local test | Look first at |
| --- | --- | --- |
| Slow | Normal | The internet line, your provider or the test server |
| Normal | Slow | Wi-Fi, boosters or cabling in the house |
| Slow | Slow | The router, or `pi-router` itself |

For charts, [import the CSV into a spreadsheet](USER_GUIDE.md#what---file-writes), or feed it to a dashboard tool such as Grafana.
