# The internet gateway

Programs in the simulated machine live in a network of their own ([tools.md](tools.md#network)). The internet gateway is the only way out of it. It is off until you switch it on, and it reaches only what you have put into its list.

## Switch it on

1. Open **Settings** (the gear in the top bar) and choose **Open the gateway** under **Internet gateway**.
2. Switch on **Let programs in the machine out of the simulated network**. Nothing can be reached yet, because the list is empty.
3. Type a name or an address, choose the ports, and press **Add**.

A gold sign at the bottom of the page, **Internet on**, stays there as long as the gateway is on. A click on it opens the same window. The choice is kept, so the gateway is on again after the next start if it was on before.

You need no network cable for it: while the gateway is on and nothing is plugged in, the machine is station 1 of a network with nobody else on it. If this computer is the switch, the programs of all copies that are plugged into it can use the gateway too. If it is plugged into another switch, the gateway there counts, and the page says so.

Only the page on this computer can switch the gateway or read its log. A computer that watches cannot, and neither can a program in the machine.

### Lock it off, for a school

Start TernarySim with `-NoInternet` (`.\start.cmd -NoInternet`, `./start.sh -NoInternet`; the server's own option is `--no-internet`). Then the gateway is off until TernarySim ends. The page shows the switch as locked and says why, the server refuses every order to switch it on, and a choice that was saved earlier does not count for this run. For programs in the machine it is as if there were no gateway. The next start without the option brings the saved choice back.

What this does **not** do:

- **Machines that are joined with each other still work.** `NET`, `LINK`, `FTP` and the others reach the simulated machines of other copies on this computer, if somebody has plugged them together. The gateway of such a copy stays closed for this one, even if the other copy was started without the lock. But a program on that other machine could pass something on.
- It does not lock the option itself. Whoever can start programs on the computer can end TernarySim and start it without `-NoInternet`. Where that matters, block it in the network of the school or with the rules of the computer.
- It is about programs in the simulated machine only: not about the browser and other programs of the computer, and not about the start script, which fetches the web packages at the first start.
- It has nothing to do with `-Network`, which lets other computers watch.

## What to put into the list

| Entry | Opens |
|---|---|
| `example.org` | this name, not the names below it |
| `*.example.org` | all names below it, not `example.org` itself |
| `93.184.216.34` | this address. Write it with four numbers; other ways of writing an address are refused |

- **Ports.** Web pages with `http://` use 80. **All ports** leaves out 25, 465 and 587, which send mail; they are open only when an entry names them.
- **Your home network** (addresses such as 192.168.1.9) is never reached through a name, only through an entry with exactly that address.
- **This computer** needs an entry with its address and the ports by number. Use its address in the home network, not 127.0.0.1: for a program in the machine, 127.0.0.1 is the machine itself. Be careful with such an entry: many services trust whoever comes from the computer they run on, and to them a program in the machine looks like you. The ports of TernarySim stay closed always, so that no program can switch the gateway or control another copy. **What cannot be recognised:** copies of an older version, and any other program that passes requests on to TernarySim, such as `vite preview`, a Vite server on another port than 5173, or a proxy. Whoever reaches such a port has control of that copy. So only list a port of this computer whose program may take orders from anybody.
- **Several names, one address.** Many websites share an address. When a program has looked up a listed name, the address behind it is open for an hour on the ports of that entry, and the gateway cannot tell which of the websites there is meant.
- **The public address of your own router** cannot be recognised as yours. It counts as an address on the internet.

## Any public address

This switch opens the whole internet without a list. Then every program in the machine, also one that somebody else wrote, can connect to any public address, and to the others it looks as if you had done it. Your home network, this computer and the mail ports stay closed unless an entry opens them. Use it only for programs you know, and use the list for everything else.

## Programs that use it

TernDOS has these programs for the network. Type `HELP INTERNET` there for an overview, and the name with `/?` for its page.

| Program | With the gateway |
|---|---|
| `NSLOOKUP example.org` | the address of a listed name |
| `PING example.org` | whether it answers, and how fast |
| `TRACERT example.org` | the computers on the way. The gateway is the first |
| `TELNET example.org 80` | a TCP connection to type into. Everything goes readably over the internet |
| `FTP example.org` | gets files and puts files there, also readably. Each file has a second connection at a port the server chooses, so the entry needs **All ports** |
| `BROWSE example.org` | shows web pages, without scripts, pictures and cookies. The entry needs port 80. `https://` pages cannot be read |
| `IPCONFIG`, `NETSTAT` | the addresses of the machine, its connections and counters |

`HTTPD`, `FTPD` and `TELNETD` serve other machines in the simulated network only: nobody outside can call them.

What the programs say when something is refused:

| Message | Reason |
|---|---|
| `no cable leads there, or IPCONFIG /SERIAL is not ON at both ends` | the gateway is off, and there is no other network |
| `no answer` | nobody answered in time. Also when the machine is plugged into a switch whose gateway is off |
| `the gateway does not allow that` | the name or the address is not in the list |
| `the gateway does not allow that, or nobody answers there` | a TCP connection failed. The log says which of the two it was |

Your own programs use `inet.h`: see [the chapter about the internet](../book/3-programming/internet.md) and [the library](../os/c-library.md#ineth).

## Limits

All programs together have 32 connections and 32 pairs of UDP ports at a time, 8 new ones a second (16 at once after a pause), 10 pings and 20 questions for names a second, and 512 KB a second in each direction. One station can have 16 of each. A connection ends after 5 minutes of silence, a pair of UDP ports after 60 seconds. The limits cannot be changed.

## The log

The window shows the last 500 connections and refusals: when, which station, where to, how much, and why something was refused. The same refusal within a minute is counted in one line. The log is in the memory of the server on this computer. It is sent nowhere and is gone when the server ends.

When you change the list, connections that it no longer allows are cut at once. Switching the gateway off cuts all.

## What does not work

- **IPv6.** Only IPv4.
- **Calls from outside.** Nobody on the internet can connect to the machine; connections begin inside.
- **Large UDP datagrams.** More than 548 bytes of data do not fit into the simulated network and are dropped.
- **Routes with UDP.** Windows gives raw network access to administrators only, and TernarySim does not ask for that. Pings go through the ping function of Windows, which also reports the routers on the way. For UDP and TCP it does not report them, so a route traced with UDP shows the gateway and nothing behind it.

## No encryption

This version encrypts nothing. What a program sends through the gateway can be read by everybody on the way: the text of a page, what you write into a form, and a password for `TELNET` or `FTP`. So never use a password there that you use anywhere else. `BROWSE` and `WEB` read `http://` only. Many websites answer with `https://` alone and cannot be read here.

How it works inside: [the simulator server](../simulator/server.md#the-internet-gateway) and the contract in [13-internet.md](../spec/13-internet.md).
