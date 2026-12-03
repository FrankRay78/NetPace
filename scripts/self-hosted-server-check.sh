#!/usr/bin/env bash
# Starts one of the self-hosted server setups in docker/servers/, runs the NetPace in the working
# tree against it, and fails unless that run reports latency, download and upload with no failed
# request.
#
#   bash scripts/self-hosted-server-check.sh librespeed|ooklaserver
#
# Run by .github/workflows/self-hosted-servers.yml. Needs a Linux host with Docker and Compose, the
# .NET SDK, curl and jq. It is not a *.tests.sh matrix on purpose: it builds an image from Ookla's
# download, so it must not gate unrelated pull requests.
#
# The setup runs under a Compose project of the check's own, which is removed afterwards, so a
# server you started from the same file is not touched. Its port still has to be free: set
# NETPACE_LIBRESPEED_PORT or NETPACE_OOKLASERVER_PORT to check on another one.

set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

setup="${1:-}"
case "$setup" in
  librespeed)
    port="${NETPACE_LIBRESPEED_PORT:-8081}"
    probe_path=backend/empty.php
    url_path=""
    provider=(--provider librespeed)
    ;;
  ooklaserver)
    port="${NETPACE_OOKLASERVER_PORT:-8080}"
    probe_path=speedtest/latency.txt
    url_path=speedtest/upload.php
    provider=()
    ;;
  *)
    echo "Usage: bash scripts/self-hosted-server-check.sh librespeed|ooklaserver" >&2
    exit 2
    ;;
esac

compose=(docker compose --env-file /dev/null -p "netpace-check-$setup" -f "$root/docker/servers/compose.$setup.yaml")
work="$(mktemp -d)"
started=false

cleanup() {
  local status=$?
  if [ "$started" = true ]; then
    if [ "$status" -ne 0 ]; then
      "${compose[@]}" logs --tail=50 >&2 || true
    fi
    "${compose[@]}" down --rmi local >&2 || true
  fi
  rm -rf "$work"
}
trap cleanup EXIT

fail() {
  echo "::error::$setup: $*"
  exit 1
}

# The host's own network address rather than localhost, so a port published on loopback alone
# fails here as it would for another machine on the network.
address="$(hostname -I | awk '{print $1}')"
[ -n "$address" ] || fail "this host has no network address to test through."
server="http://$address:$port/"

dotnet build "$root/src/NetPace.Console" -c Release -o "$work/netpace"

if [ "$setup" = ooklaserver ]; then
  # --no-cache, so every check downloads from Ookla rather than reusing an earlier layer.
  if ! BUILDKIT_PROGRESS=plain "${compose[@]}" build --pull --no-cache 2>&1 | tee "$work/build.log"; then
    # The Dockerfile's own message, which BuildKit prefixes and so GitHub would not annotate.
    if grep -q "could not download OoklaServer from Ookla's site, install.speedtest.net" "$work/build.log"; then
      fail "OoklaServer could not be downloaded from Ookla's site (install.speedtest.net)."
    fi
    fail "the image did not build."
  fi
fi

started=true
"${compose[@]}" up -d

ready=false
for _ in $(seq 60); do
  if curl -fs -o /dev/null --max-time 5 "$server$probe_path"; then
    ready=true
    break
  fi
  sleep 1
done
[ "$ready" = true ] || fail "no successful answer from $server$probe_path."

status=0
dotnet "$work/netpace/netpace.dll" "${provider[@]}" --server-url "$server$url_path" \
  --json --fail-on partial >"$work/result.json" || status=$?
cat "$work/result.json"
[ "$status" -eq 0 ] || fail "NetPace exited $status against $server$url_path."

jq -e '.LatencyMilliseconds != null and .DownloadSpeedBitsPerSecond > 0 and .UploadSpeedBitsPerSecond > 0' \
  "$work/result.json" >/dev/null \
  || fail "the run did not report latency, download and upload."

echo "$setup: NetPace reported latency, download and upload against $server$url_path."
