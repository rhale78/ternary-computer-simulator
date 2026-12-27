# Security

## Report a problem

Please **not** in an issue: issues are public. Use GitHub's private form instead: [Report a vulnerability](https://github.com/rhale78/ternary-computer-simulator/security/advisories/new) (on the page of the project: **Security**, then **Report a vulnerability**). Only the maintainer reads it.

Say what you did, what happened and what you expected, and which commit you have. An answer can take some days: this is one person's project, without a promise of a time and without a reward. Only the newest state of `main` gets corrections.

## What the server can reach

TernarySim is a small web server on your own computer. The page in the browser controls it.

| It can | It cannot |
|---|---|
| read and write its folder `data/`: the simulated disk, settings, logs, and `data/share`, which programs in the machine see as drive H | read or write other files for a program or a page. Paths and links that leave `data/share` are refused |
| answer the browser on this computer | be reached from another computer, unless you start it with `-Network` |
| open connections for programs in the machine, **after** you switch on the internet gateway, to the addresses in your list | open any connection of its own to another computer: no update check, no statistics |

It runs with your rights as a user. Do not start it as administrator or root; it never needs that.

## What protects it, and what does not

| Situation | What holds |
|---|---|
| Another website in your browser | It cannot give orders or read anything: the server checks the headers `Host`, `Origin` and `Sec-Fetch-Site`, and the page comes with a content policy |
| Another person or program **on the same computer** | **Nothing.** There is no password. Who can open `localhost:5117` can control the machine, use drive H and switch the gateway on. On a computer that several people use at the same time, such as a terminal server, all of them can |
| `-Network` | Other computers with a private address can watch, at most 100 at a time. They cannot change anything or read files. There is no password and no encryption: whoever is in the network sees the screen |
| A proxy, a tunnel or a forwarded port | **Do not do that.** To the server, a visitor who comes through a program on this computer looks like you. It refuses requests that carry the usual headers of a proxy, but a tunnel that adds none gets full control |
| A program that a stranger wrote, in the machine | It is as free as any DOS program inside the machine: it can delete the simulated disk and everything in `data/share`. It gets no further, except through the gateway if that is on |
| "Any public address" in the gateway | Every program in the machine can then connect anywhere, and to the others it looks as if you had done it. Prefer the list. In a school start with `-NoInternet`, which locks the gateway off for this run: there is no filter for content |
| `-NoInternet` | The gateway cannot be switched on until TernarySim ends, neither by the page nor by a saved setting. Machines on this computer that are joined with NET or LINK still reach each other, and whoever can start programs can start TernarySim again without the option ([details](docs/guide/internet.md#lock-it-off-for-a-school)) |
| `TELNET`, `FTP`, `BROWSE` and everything else that goes through the gateway | **There is no encryption in this project.** Everybody on the way can read what is sent, also a password. Never use a password there that you use anywhere else. `BROWSE` reads `http` only, not `https`. Why this is so: [docs/COMPLIANCE.md](docs/COMPLIANCE.md#no-encryption) |

On Linux and macOS a new folder `data/` is readable for you only. The check for links that are swapped in the middle of an access is as strict there as the system allows; a program that already runs with your rights could win that race, and it could read your files without it, too.

The details are in [docs/simulator/server.md](docs/simulator/server.md#safety-rules), [docs/simulator/storage.md](docs/simulator/storage.md#safety-rules) and [docs/guide/internet.md](docs/guide/internet.md).
