#!/usr/bin/env bash
# Starts a private copy of the server: own build output, own port, own data folder.
# Usage: src/TernarySim.Server/run.sh <tag> <port> [more server options]
# When the build fails because someone is in the middle of an edit, the last good build is used.
set -uo pipefail
root="$(cd "$(dirname "$0")/../.." && (pwd -W 2>/dev/null || pwd))"
tag="$1"; port="$2"; shift 2
export MSBUILDDISABLENODEREUSE=1
out="$root/artifacts/$tag/bin/TernarySim.Server/debug"
if timeout 280 dotnet build "$root/src/TernarySim.Server" --nologo -v q -m:4 --artifacts-path "$root/artifacts/$tag" > "$root/artifacts/$tag-server-build.log" 2>&1; then
  dll="$out/TernarySim.Server.dll"
else
  dll="$(ls -d "$root"/artifacts/server-good/*/TernarySim.Server.dll 2>/dev/null | sort | tail -1)"
  echo "The build failed (see artifacts/$tag-server-build.log). Using $dll"
fi
exec dotnet "$dll" --port "$port" --data "$root/artifacts/$tag/data" --no-browser "$@"
