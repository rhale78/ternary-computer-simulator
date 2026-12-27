#!/usr/bin/env bash
# Builds whatever is missing or out of date, starts TernarySim and opens it in the browser. For Linux and macOS;
# start.cmd and start.ps1 do the same on Windows. Written for bash 3.2, which macOS has.
set -u

usage() {
  cat <<'TEXT'
Usage: ./start.sh [options]
  -Port <n>     port of the local server, 5117 if not given
  -NoBrowser    do not open the browser
  -Network      other computers on the local network may watch; only this one can control the machine
  -NoInternet   for schools: the internet gateway is locked off until TernarySim ends. Machines that are joined with
                NET or LINK still reach each other. The first start still fetches the web packages
  -Rebuild      build the web app and the book even if they look up to date
Upper and lower case do not matter, and --port, --no-browser, --network, --no-internet and --rebuild work, too.
TEXT
}

port=5117
browser=yes
network=no
internet=yes
rebuild=no
while [ $# -gt 0 ]; do
  case "$(printf '%s' "$1" | tr '[:upper:]' '[:lower:]')" in
    -port|--port)
      port="${2:-}"
      case "$port" in
        ''|*[!0-9]*|??????*) echo "-Port needs a number from 1 to 65535." >&2; exit 2 ;;
      esac
      if [ "$port" -lt 1 ] || [ "$port" -gt 65535 ]; then echo "-Port needs a number from 1 to 65535." >&2; exit 2; fi
      shift ;;
    -nobrowser|--no-browser) browser=no ;;
    -network|--network) network=yes ;;
    -nointernet|--no-internet) internet=no ;;
    -rebuild|--rebuild) rebuild=yes ;;
    -h|-help|--help) usage; exit 0 ;;
    *) echo "Unknown option $1." >&2; usage >&2; exit 2 ;;
  esac
  shift
done

root="$(cd "$(dirname "$0")" && pwd)"
web="$root/web"
url="http://localhost:$port"

# "yes" when TernarySim answers on the port, "other" when somebody else does, "free" when nobody does.
who_answers() {
  if ! (exec 3<>"/dev/tcp/127.0.0.1/$port") 2>/dev/null; then echo free; return; fi
  (
    exec 3<>"/dev/tcp/127.0.0.1/$port" || { echo other; exit; }
    printf 'GET / HTTP/1.0\r\nHost: localhost:%s\r\n\r\n' "$port" >&3
    while IFS= read -r -t 3 line <&3; do
      case "$line" in *TernarySim*) echo yes; exit ;; esac
    done
    echo other
  ) 2>/dev/null
}

open_page() {
  if command -v xdg-open >/dev/null 2>&1; then xdg-open "$url" >/dev/null 2>&1 &
  elif command -v open >/dev/null 2>&1; then open "$url"
  fi
}

need() {
  if ! command -v "$1" >/dev/null 2>&1; then echo "$1 was not found. $2" >&2; exit 1; fi
}

case "$(who_answers)" in
  yes)
    # Nobody knows how that one was started. Whoever wants the lock must not believe that it is there.
    if [ "$internet" = no ]; then
      echo "TernarySim is running already on port $port, perhaps without -NoInternet. End it first, or choose another port: ./start.sh -NoInternet -Port 5200" >&2
      exit 1
    fi
    echo "TernarySim is running already on port $port: $url. For a second one choose another port: ./start.sh -Port 5200"
    if [ "$browser" = yes ]; then open_page; fi
    exit 0 ;;
  other)
    echo "Another program uses port $port. Choose a different one: ./start.sh -Port 5200" >&2
    exit 1 ;;
esac

wanted="$(sed -n 's/.*"version": *"\([^"]*\)".*/\1/p' "$root/global.json" | head -n 1)"
# 2026-12-26: every SDK of this version will do (rollForward latestFeature), so only 11.0 is said.
wanted="${wanted%.*}"
sdk="Install the .NET SDK $wanted from https://dotnet.microsoft.com/download/dotnet/$wanted."
node_hint="Install Node.js 24 (22.12 or newer will do) from https://nodejs.org."
need dotnet "$sdk"
# In this folder, because global.json there says which SDK is wanted.
if ! (cd "$root" && dotnet --version >/dev/null 2>&1); then
  echo "The .NET SDK on this computer does not fit. $sdk" >&2
  exit 1
fi
need node "$node_hint"
version="$(node --version)"
major="${version#v}"; minor="${major#*.}"; major="${major%%.*}"; minor="${minor%%.*}"
if [ "$major" -lt 22 ] || { [ "$major" -eq 22 ] && [ "$minor" -lt 12 ]; }; then
  echo "Node.js $version is too old. $node_hint" >&2
  exit 1
fi
need npm "It belongs to Node.js. $node_hint"
# In WSL the programs of Windows are found, too. Their npm fetches the packages of Windows and cannot build in a folder of Linux.
if [ -e "$(command -v npm).cmd" ]; then
  echo "The npm that was found belongs to Windows: $(command -v npm). Install Node.js inside Linux, too, and put its folder first in PATH. $node_hint" >&2
  exit 1
fi

built="$web/dist/index.html"
# The book is made of docs/ by tools/book, in the same build.
if [ "$rebuild" = yes ] || [ ! -f "$built" ] || [ ! -f "$web/dist/book/index.html" ] ||
   [ -n "$(find "$root/docs" "$root/tools/book" "$web/src" "$web/public" "$web/index.html" "$web/package-lock.json" -type f -newer "$built" 2>/dev/null | head -n 1)" ]; then
  # npm writes this file last. It is missing after a break, and old after an update of the packages.
  fetched="$web/node_modules/.package-lock.json"
  if [ ! -f "$fetched" ] || [ "$web/package-lock.json" -nt "$fetched" ]; then
    echo 'Fetching web packages (first start, or after an update)...'
    npm --prefix "$web" ci --no-fund --no-audit || exit $?
  fi
  echo 'Building the web app and the book...'
  npm --prefix "$web" run --silent build || exit $?
fi

echo "Starting TernarySim on $url. Press Ctrl+C to stop."
set -- run --project "$root/src/TernarySim.Server" -c Release -- --port "$port"
if [ "$network" = yes ]; then
  set -- "$@" --network
  echo "Other computers on this network can watch at http://$(hostname | tr '[:upper:]' '[:lower:]'):$port"
  echo 'A firewall on this computer has to let them through.'
fi
if [ "$internet" = no ]; then
  set -- "$@" --no-internet
  echo 'The internet gateway is locked off: programs in the machine cannot reach the internet.'
fi
if [ "$browser" = no ]; then set -- "$@" --no-browser; fi
exec dotnet "$@"
