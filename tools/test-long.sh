#!/usr/bin/env bash
# The long tests (trait Kind=Long): TernDOS starts on the board of gates, both engines are compared step by step, hundreds of random programs.
# Each one is a process of its own, so that one that fails or hangs does not take the results of the others with it. About 15 minutes.
# Run it after a change of the kernel, of the board or of an engine: the ordinary suites leave these tests out.
# Usage: tools/test-long.sh <tag>     e.g. tools/test-long.sh me
set -uo pipefail
root="$(cd "$(dirname "$0")/.." && (pwd -W 2>/dev/null || pwd))"
tag="${1:?a name for the folder of this run, for example: me}"
out="$root/artifacts/$tag/long"
export MSBUILDDISABLENODEREUSE=1
rm -rf "$out" && mkdir -p "$out"
dotnet build "$root/tests/TernarySim.Hardware.Tests" --nologo -v q -m:4 --artifacts-path "$root/artifacts/$tag" || exit 1

run() {
  dotnet test "$root/tests/TernarySim.Hardware.Tests" --no-build --nologo --artifacts-path "$root/artifacts/$tag" \
    --filter "Kind=Long&($2)" --logger "console;verbosity=normal" > "$out/$1.txt" 2>&1
}
n=FullyQualifiedName
# Five at a time, the slowest ones first.
run start-on-gates "$n~The_system_starts_and_answers" &
run rest-of-self-test "$n~The_rest_of_the_quick_self_test" &
run self-test "$n~The_self_test_finds" &
run start-compared "$n~Every_part_of_the_start" &
run programs "$n!~BootTests" &
wait

failed=0
for file in "$out"/*.txt; do
  passed=$(grep -cE '^ +Passed ' "$file")
  wrong=$(grep -E '^ +Failed ' "$file")
  # A process that was cut short has no line with the total: that is no result, and not a pass.
  if ! grep -q 'Total tests:' "$file" || [ -n "$wrong" ] || [ "$passed" -eq 0 ]; then failed=1; echo "NOT PASSED  $(basename "$file" .txt)"; echo "$wrong"; else echo "passed $passed  $(basename "$file" .txt)"; fi
done
exit $failed
