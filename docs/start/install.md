# Install

**Level:** Start. A grown-up may help with the first start.
**Time:** 10 to 20 minutes, most of it waiting
**You need:** a computer with Windows or Linux, a browser, and internet for the first start.
**You will have:** TernarySim running at `http://localhost:5117`.

## What to install first

Two free programs. If you have them, skip this table.

| Program | Version | Where |
|---|---|---|
| .NET SDK | 11.0 | <https://dotnet.microsoft.com/download> |
| Node.js | 24 (22.12 or newer works, too) | <https://nodejs.org> |

How to check: open a terminal and type `dotnet --version` and `node --version`. The first number should be 11 or more, the second 22 or more.

## Get the files

With git: on the GitHub page of the project click **Code** and copy the address under HTTPS. Then, in a terminal:

```text
git clone <the address you copied>
cd ternary-computer-simulator
```

Without git: on the GitHub page click **Code**, then **Download ZIP**, unpack it, and open the folder in a terminal.

## Start it

| System | In the folder, type | Good to know |
|---|---|---|
| Windows | `.\start.cmd` | or double-click `start.cmd` |
| Linux | `./start.sh` | a ZIP can lose the right to run: use `bash start.sh`. In WSL (Linux inside Windows) install Node.js inside Linux, too |
| macOS | `./start.sh` | **not tested.** Nobody has tried it on a Mac yet |

The first start fetches the web packages and builds everything. It takes some minutes and needs the internet. Then the page opens at `http://localhost:5117`. Later starts take seconds. To stop, press Ctrl+C in the window where it runs.

If something is missing, too old or in the way, the script says what, and where to get it.

## Options

The same on Windows and Linux:

| Option | What it does |
|---|---|
| `-Port 5200` | another port than 5117, for example if something else uses it |
| `-NoBrowser` | does not open the browser |
| `-Rebuild` | builds the web part again |
| `-Network` | other computers on your network can **watch**. They cannot press a key or change anything |
| `-NoInternet` | for schools: locks the internet gateway off for this run ([how it works](../guide/internet.md#lock-it-off-for-a-school)) |

## What it does on your computer

- It answers only to your computer, unless you give `-Network`.
- It keeps its files in the folder `data/`: drive C of the simulated machine, a shared folder (drive H), settings and logs. To remove everything, delete the folder.
- It sends nothing to anybody. Programs inside the machine can reach the internet only if you open the [gateway](../guide/internet.md), which is off and has an empty list.
- It does not need an account.

More in [SECURITY.md](../../SECURITY.md).

## When it does not start

| You see | Do this |
|---|---|
| "The .NET SDK on this computer does not fit" | install SDK 11 from the table above, then start again |
| "Node.js ... is too old" | install a newer Node.js |
| "Another program uses port 5117" | start with `-Port 5200` |
| "TernarySim is running already" | open the address it prints. A second copy needs another port |
| In WSL: "The npm that was found belongs to Windows" | install Node.js inside Linux, too, and put its folder first in `PATH` |
| the page is empty | wait: the first start builds for some minutes. Look at the window of the terminal |

If that does not help, ask in [Questions](questions.md).

## Without a browser

You can also use the machine from the command line, without the page: `tern run` starts it and prints the screen. [The command line](../simulator/command-line.md) has all options. Everything in this guide that is typed at the `C:\>` prompt works that way, too.

## Next

[The first hour](first-hour.md).
