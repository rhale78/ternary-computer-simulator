#!/usr/bin/env bash
# Builds and runs one test project in a private output folder, so parallel sessions never lock each other's files.
# Usage: tools/test.sh <tag> <Project> [xunit filter]     e.g. tools/test.sh me Core "FullyQualifiedName~T3"
set -uo pipefail
root="$(cd "$(dirname "$0")/.." && (pwd -W 2>/dev/null || pwd))"
tag="$1"; project="$2"; filter="${3:-}"
export MSBUILDDISABLENODEREUSE=1
args=(test "$root/tests/TernarySim.$project.Tests" --nologo -v q -m:4 --artifacts-path "$root/artifacts/$tag")
if [ -n "$filter" ]; then args+=(--filter "$filter"); fi
timeout 280 dotnet "${args[@]}"
