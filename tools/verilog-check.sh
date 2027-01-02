#!/usr/bin/env bash
# Proves that the exported Verilog is the same machine: compiles it with Icarus Verilog, runs three programs under several
# settings, and compares registers, flags, RAM and the number of clock cycles with our own gate-level board.
# Needs the .NET SDK and Docker. The Debian packages go into a container that is removed at the end.
# The simulation computes about 50 clock cycles per second, so the check takes about six minutes on a busy computer.
# Usage: tools/verilog-check.sh [--random] [--synth] [--fast-adder] [--small-cache] [--large-guard]
#   --random  only random programs and random signals on the pins of the processor, compared wire by wire (seven to ten minutes)
#   --synth   also maps the processor to an ECP5 FPGA with yosys (six more)
set -uo pipefail
root="$(cd "$(dirname "$0")/.." && (pwd -W 2>/dev/null || pwd))"
image="node:24-bookworm-slim"   # Debian 12; any Debian image will do
name="${TERNARYSIM_CONTAINER:-ternarysim-verilog}"
work="$root/artifacts/verilog-check"
mkdir -p "$root/artifacts"        # not there yet in a fresh clone
synth=0; random=0; adder=(); suffix=""; guard=""
for option in "$@"; do
  case "$option" in
    --synth) synth=1 ;;
    --random) random=1 ;;
    --fast-adder) adder+=(--fast-adder); suffix="Fast$suffix" ;;
    --small-cache) adder+=(--small-cache); suffix="${suffix}Small" ;;
    --large-guard) adder+=(--large-guard); guard="Guard" ;;
    *) echo "Usage: tools/verilog-check.sh [--random] [--synth] [--fast-adder] [--small-cache] [--large-guard]" >&2; exit 2 ;;
  esac
done
suffix="$suffix$guard"
programs=(arithmetic sorting caches)
# wait states : CFG after reset (0 = everything off, 121 = everything on, 13 = no caches)
settings=(2:0 0:121 5:13)
export MSBUILDDISABLENODEREUSE=1
export MSYS_NO_PATHCONV=1       # Git Bash must not rewrite paths inside the container

if [ "$random" = 1 ] && [ $((synth + ${#adder[@]})) -gt 0 ]; then echo "--random goes alone; it uses the processor with small caches and the one with fast adders, large caches and the large page guard." >&2; exit 2; fi

# Starts the container and installs the packages given. It is removed when the script ends.
container() {
  if docker container inspect "$name" > /dev/null 2>&1; then
    echo "There already is a container called $name. Remove it first: docker rm -f $name" >&2; exit 1
  fi
  trap 'docker rm -f "$name" > /dev/null 2>&1' EXIT
  docker run -d --name "$name" "$image" sleep 3600 > /dev/null || exit 1
  docker exec "$name" sh -c "apt-get update -qq && apt-get install -y -qq --no-install-recommends $*" > "$work/install.log" 2>&1 \
    || { tail -5 "$work/install.log"; exit 1; }
  docker cp "$work/." "$name:/work" > /dev/null || exit 1
}

if [ "$random" = 1 ]; then
  echo "== Random programs and pins, with the expected signals from our own simulator"
  rm -rf "$work"; mkdir -p "$work"
  TERNARYSIM_VERILOG_CASES="$work" "$root/tools/test.sh" verilog Hardware "FullyQualifiedName~VerilogTraceTests" | tail -1
  [ -s "$work/cases.txt" ] && [ -s "$work/pinsfast/3.expected" ] || { echo "The cases were not written." >&2; exit 1; }
  container iverilog
  echo "== Compile, run and compare"
  docker exec -i -w /work "$name" sh -s <<'INSIDE' | tee "$work/results.txt"
for d in ripple fast pinsripple pinsfast; do (cd $d && iverilog -g2001 -Wall -o ../$d.vvp -c files.f trace.v) 2>&1; done
cat > one.sh <<'ONE'
if [ "$1" = pins ]; then
  timeout 900 vvp -n $2.vvp +pins=$2/$3.pins > $2/$3.actual; expected=$2/$3
else
  [ "$6" -ge 0 ] && again="+reset=$6 +again=$7"
  timeout 900 vvp -n $2.vvp +rom=$1.rom.hex +ram0=$1.ram0.hex +ram1=$1.ram1.hex +ram2=$1.ram2.hex +waits=$3 +cfg=$4 +cycles=$5 $again > $1.actual; expected=$1
fi
if cmp -s $expected.expected $expected.actual; then echo "same $*"; else echo "DIFFER $*: $(diff $expected.expected $expected.actual | sed -n 2p)"; fi
ONE
for d in pinsripple pinsfast; do for i in 0 1 2 3; do echo "pins $d $i"; done; done >> cases.txt
xargs -P 3 -L 1 sh one.sh < cases.txt
INSIDE
  same=$(grep -c '^same' "$work/results.txt"); all=$(ls "$work"/*.expected "$work"/pins*/*.expected | wc -l)
  echo "$same of $all runs are the same in every cycle."
  [ "$same" = "$all" ] && [ "$(wc -l < "$work/results.txt")" = "$all" ]; exit
fi

echo "== Export"
timeout 280 dotnet build "$root/src/TernarySim.Cli" --nologo -v q -m:4 --artifacts-path "$root/artifacts/verilog" > "$root/artifacts/verilog-check.log" 2>&1 \
  || { tail -20 "$root/artifacts/verilog-check.log"; exit 1; }
tern="$root/artifacts/verilog/bin/TernarySim.Cli/debug/tern.dll"
rm -rf "$work"; mkdir -p "$work"
arguments=()
for program in "${programs[@]}"; do arguments+=(--program "$root/src/TernarySim.Hardware/Export/Programs/$program.asm"); done
for setting in "${settings[@]}"; do
  dotnet "$tern" export verilog -o "$work/w${setting%%:*}c${setting##*:}" --waits "${setting%%:*}" --cfg "${setting##*:}" "${adder[@]}" "${arguments[@]}" || exit 1
done

packages="iverilog"; [ "$synth" = 1 ] && packages="iverilog yosys"
container $packages

echo "== Compile: $(docker exec "$name" sh -c 'iverilog -V 2>/dev/null | head -1')"
first="w${settings[0]%%:*}c${settings[0]##*:}"
docker exec -w "/work/$first" "$name" sh -c 'iverilog -g2001 -Wall -o /work/bench -c files.f testbench.v 2>&1' > "$work/compile.log" || { head -20 "$work/compile.log"; exit 1; }
echo "$(wc -l < "$work/$first/files.f") files, $(grep -c 'warning' "$work/compile.log") warnings"
sed -E 's/^[^:]+:[0-9]+: //' "$work/compile.log" | sort | uniq -c | sort -rn | head -10

echo "== Run and compare"
run() { # wait states, CFG, program
  local folder="$work/w$1c$2" start=$SECONDS lines
  docker exec -w "/work/w$1c$2" "$name" timeout 900 vvp -n /work/bench "+rom=$3.rom.hex" "+waits=$1" "+cfg=$2" | tr -d '\r' > "$folder/$3.actual.txt"
  lines=$(wc -l < "$folder/$3.expected.txt")
  if [ "$lines" -gt 20 ] && diff "$folder/$3.expected.txt" "$folder/$3.actual.txt" > "$folder/$3.diff"; then
    echo "same   $3, $1 wait states, CFG $2: $(sed -n 1,2p "$folder/$3.actual.txt" | tr '\n' ' ')and $((lines - 2)) registers and trytes ($((SECONDS - start)) s)"
  else
    echo "DIFFER $3, $1 wait states, CFG $2:"; head -10 "$folder/$3.diff"; return 1
  fi
}
failed=0
for setting in "${settings[@]}"; do
  jobs=()
  for program in "${programs[@]}"; do run "${setting%%:*}" "${setting##*:}" "$program" & jobs+=($!); done
  for job in "${jobs[@]}"; do wait "$job" || failed=1; done
done

if [ "$synth" = 1 ]; then
  echo "== Synthesis of the processor alone for a Lattice ECP5 (yosys)"
  dotnet "$tern" export verilog "T18$suffix" -o "$work/t18" "${adder[@]}" || exit 1
  docker cp "$work/t18" "$name:/work/t18" > /dev/null
  docker exec -w /work/t18 "$name" sh -c "timeout 1500 yosys -q -l synth.log -p \"read_verilog -DSYNTHESIS \$(tr '\n' ' ' < files.f); synth_ecp5 -top T18$suffix; tee -o stat.txt stat\" > /dev/null" || failed=1
  docker cp "$name:/work/t18/stat.txt" "$work/stat.txt" > /dev/null && sed -n '/Number of cells/,$p' "$work/stat.txt"
fi
if [ "$failed" = 0 ]; then echo "All the same."; else echo "NOT the same."; fi
exit "$failed"
