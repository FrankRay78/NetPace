#!/usr/bin/env bash
#
# record-demo.sh — re-records the demo at the top of README.md, resources/images/netpace-demo.gif.
#
#   bash scripts/record-demo.sh
#
# Needs Docker, the .NET 10 SDK and a network connection. It publishes NetPace from this checkout,
# so the recording shows this code, and plays scripts/record-demo.tape in VHS against live Ookla
# servers. The figures therefore differ every time, and the servers can; the picture names them,
# so look at it before committing it. Nothing in CI runs this.

set -euo pipefail

repo=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
build="$repo/scripts/.build"
gif="$repo/resources/images/netpace-demo.gif"
image=netpace-demo-recorder

# Assigned first: set -e ignores a command that fails inside a case word.
arch=$(docker info --format '{{.Architecture}}')
case $arch in
    x86_64) rid=linux-x64 ;;
    aarch64 | arm64) rid=linux-arm64 ;;
    *) echo "record-demo: unsupported Docker architecture" >&2; exit 1 ;;
esac

rm -rf "$build"
mkdir -p "$build/work"

dotnet publish "$repo/src/NetPace.Console" -c Release -r "$rid" --self-contained -o "$build/netpace"

# The VHS v2.0.0 image has neither the CA certificates nor the ICU library the published binary needs.
docker build -t "$image" - <<'EOF'
FROM ghcr.io/charmbracelet/vhs@sha256:7aeb3b71e4bb872e0177b6945a622c252ee9ced46b7a0007ede1b96c557799ca
RUN apt-get update && apt-get install -y --no-install-recommends ca-certificates libicu-dev && rm -rf /var/lib/apt/lists/*
EOF

# The host name goes into the CSV row on screen, so it is fixed rather than the container's id.
docker run --rm \
    --hostname pi-router \
    --user "$(id -u):$(id -g)" \
    --env HOME=/tmp \
    --env PATH=/opt/netpace:/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin \
    --volume "$build/netpace:/opt/netpace:ro" \
    --volume "$repo/scripts/record-demo.tape:/record-demo.tape:ro" \
    --volume "$build/work:/work" \
    --workdir /work \
    "$image" /record-demo.tape

# VHS records a failed run as readily as a good one, so the tape notes how each of its three ended.
if [ "$(cat "$build/work/exit-codes" 2>/dev/null)" != $'0\n0\n0' ]; then
    echo "record-demo: a run failed, so the demo was left as it was. See $build/work/demo.gif" >&2
    exit 1
fi

mv "$build/work/demo.gif" "$gif"
echo "record-demo: wrote ${gif#"$repo"/}"
