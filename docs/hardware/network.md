# The network controller (U16) and the network

The serial port joins two computers and asks the processor for attention with every tryte. The network controller joins up to thirteen, and it takes a whole message off the processor's hands. This page goes from the bottom to the top: the wire and the frame, the chip (U16) and its registers, the datagrams of the TernDOS kernel, the reliable stream in the library, and the programs `NET` and `PING`. It ends with the virtual network between copies of TernarySim on one computer.

Every statement comes from the source: `src/TernarySim.Machine/Devices/NetworkPort.cs`, `NetworkFrames.cs` and `NetworkCable.cs` (the device of the fast engine), `src/TernarySim.Hardware/Board/NetworkChip.cs` (the circuit), `os/kernel/net.c`, `os/lib/net.c`, `os/bin/net/` and `os/bin/ping/` (the software) and `src/TernarySim.Server/Network/` (the wire between two servers). Numbers marked "measured" were printed by two servers that were joined by the network on 2026-12-24.

## Summary

| | |
|---|---|
| Chip | U16, port base 108, seven registers |
| Socket | J7 |
| Wires | TX and RX carry trits, TX_ON and RX_ON tell when a frame is on them, three wires bring the station number |
| Speed | one trit in every clock cycle: 5 million trits, about 556,000 trytes a second |
| Frame | up to 363 trytes and a check tryte |
| Received frames that may wait in the chip | 3 |
| Interrupt | line 6, vector -16 |
| Stations | 1 to 13; 0 means everybody |
| Size | 593 gates and 104 flip-flops, 12,742<!--=u16.transistors--> transistors |
| Not made of gates | the frame memory, and the socket J7 |

## Four layers

Each layer uses only the one below it and adds one thing that the lower one cannot do.

| Layer | Unit | Adds | Where |
|---|---|---|---|
| wire and chip | frame | a station address, a check, "only what is for me" | U16 |
| kernel | datagram | a port, so that several programs can use the network at once | `os/kernel/net.c` |
| library | stream | everything arrives, once and in order, or both sides learn that it did not | `os/lib/net.c` |
| program | lines of text and files | a meaning | `os/bin/net/` |

## The frame

| Tryte | Content |
|---|---|
| 0 | the station it is for, 0 for everybody |
| 1 | the station it comes from. The chip writes this number itself, whatever the program had put there |
| 2 and on | data |
| last | the check tryte, made by the chip |

A frame goes out tryte by tryte, each with its lowest trit first. No start trit is needed: TX_ON is + exactly as long as the frame lasts.

**The check** is nine flip-flops in a row. In every cycle the trits move one place on; the one that falls out is added to the new trit from the wire and fed back at two places. Mathematicians call that the remainder of a division by x⁹ - x⁴ + 1, counted modulo 3. The sender puts the remainder behind the frame with the signs turned round; a receiver that sends the whole frame through the same nine flip-flops must find them all 0 at the end. They start at 1 and not at 0, or a dead wire full of zeros would pass for a frame.

The check of the serial port finds any single wrong trit in a character. This one looks at the whole frame and also notices trits that have changed places.

## Registers

| Port | Name | Read | Write |
|---|---|---|---|
| 106 | CONTROL | what was written, only 0 and + | trit 0 + (LISTEN): interrupt while a received frame waits. Trit 1 + (TELL): interrupt while the sender is at rest |
| 107 | STATION | the own number, 0 without a cable | nothing |
| 108 | COMMAND | 0 | + sends the frame, - fetches the oldest received one |
| 109 | ADDRESS | 0 | where the frame is in RAM, or where it should go |
| 110 | LENGTH | trytes of the oldest waiting frame with its check, 0 when none waits | how many trytes to send, without the check. Ignored while a frame goes out |
| 111 | STATUS | frames waiting (0 to 3) + 9 when the sender is at rest, - 9 while it sends or its frame is still being copied, + 27 while a copy runs | nothing |
| 112 | ERRORS | damaged frames + 27 · lost frames since the last read, each up to 13. Reading clears both | nothing |

To send: write ADDRESS and LENGTH, then 1 to COMMAND. The chip then takes the frame out of RAM over the bus. As long as trit 3 of STATUS is + the program must leave this memory alone. A second send while a frame is going out does nothing.

To receive: when LENGTH is not 0, write ADDRESS and then -1 to COMMAND. When trit 3 of STATUS is 0 again, the frame is in RAM, and LENGTH tells about the next one.

A frame is *damaged* when its check is wrong or it does not consist of whole trytes. It is *lost* when all three places in the chip are taken. Frames for other stations count as neither.

## Parts of the chip

| Part | What it does |
|---|---|
| `access` | decodes the register number, reads and writes |
| `settings` | ADDRESS, LENGTH and the two switches of CONTROL. ADDRESS counts up with a copy, so a program writes it before every order |
| `orders` | can a copy begin, and how many trytes has it? |
| `master`, `copy`, `pins` | the way to RAM: ask for the bus, count the rows, drive the wires. `master` is the same part as in U12 and U19 |
| `station` | three flip-flops with the number from the plug |
| `sender` | two counters, for the tryte and for the trit in it, a selector that picks the trit, the check |
| `receiver` | collects trits to trytes, compares the first tryte with the own station (`filter`), judges the frame at its end |
| `places` | which of the three places are taken. They form a ring, so one trit is enough to name the next |
| `damaged_frames`, `lost_frames` | the error counters, the same module as in the serial port |
| `memory` (macro `NetworkMemory`) | room for one outgoing and three received frames |
| J7 (macro `NetworkSocket`) | the edge of the simulated machine: plays frames that arrive, writes down frames that leave |

**The copy** goes over the bus since 2026-12-26, three trytes in a transaction, in bursts of at most 27 with pauses of 27 cycles ([block-mover.md](block-mover.md#taking-turns)). The longest frame needs 121 moves, about 480 cycles at two wait states; sending it over the wire takes 3,276. Before that day a copy took no time at all.

**What is simplified.** A real wire has no common clock: each computer would need a circuit that recovers it from the signal. Here one trit comes with every cycle of the own board.

DROP is + with every write of a fetch, because it changes RAM behind the back of the processor's caches; U2 passes it on as `CDROP`, and the caches drop these trytes.

### Two engines

The fast engine and the gates agree cycle by cycle. `NetworkChipTests` compares every register and wire of the two under random orders and random traffic, `NetworkBoardTests` runs programs on the whole board beside the fast engine, and `OutsideEventTests` lets frames and pulled cables arrive at random moments while the processor sleeps or divides. The engines can take over from each other in the middle of a frame, and a snapshot (version 3) holds the chip, its frames and what is on the wires. Older snapshots still load; the chip then starts as after a reset.

## Datagrams: the kernel

A datagram is a frame whose data begins with two port numbers.

| Tryte | Content |
|---|---|
| 0, 1 | to station, from station |
| 2, 3 | to port, from port |
| 4 and on | up to 359 trytes for the program |

A station is a computer, a port is a mailbox in it. Nine ports can be open at once in one computer, and nine datagrams may wait in each. A program that waits for one sleeps.

| No. | C function | Result |
|---|---|---|
| 54 | `dos_netinfo(info)` | own station (0: no cable), frames sent and received, damaged, lost, own name |
| 55 | `dos_netname(name)` | sets the name of this computer, at most 16 characters without spaces |
| 56 | `dos_netopen(port)` | opens a port, 2 to 9841, or 0 for any free one. A handle; `dos_close` closes it, and so does the end of the program |
| 57 | `dos_netsend(handle, message)` | sends. Station 0 is everybody else |
| 58 | `dos_netrecv(handle, message, ms)` | sleeps until a datagram comes: 1, or 0 when the time is over |

Four rules make life easier for programs:

- **Port 4 belongs to TCP/IP.** `dos_netopen(4)` is refused.
- **Port 1 is the kernel itself.** It answers a ping with a pong and the question "who is there?" with the name. So a computer answers whatever program it is running.
- **A port that nobody has open answers with an empty datagram.** The sender learns at once that there is nobody, instead of waiting. Empty datagrams, and those for everybody, are never answered that way.
- **A datagram for the own station** never reaches the chip; the kernel delivers it.

Nothing here promises arrival. A datagram is lost when the queue of its port or the chip is full, or when the check was wrong.

The kernel keeps 54 packets for all of this, about 20,000 trytes. Programs that send may use all but 18 of them, so a busy sender cannot keep the computer from hearing.

## The stream: `<net.h>`

```c
#include <stdio.h>
#include <net.h>

int main(void)
{
    static struct stream s;
    char line[100];
    int station = net_find("ANNA");          /* or "2" */
    if (station < 0 || stream_open(&s, station, 100) < 0) return 1;
    stream_puts(&s, "hello\n");
    stream_end(&s);                          /* that was all from us */
    while (stream_gets(&s, line, sizeof(line)) > 0) puts(line);
    stream_close(&s);
    return 0;
}
```

The other side opens port 100 with `dos_netopen` and waits in `stream_accept`.

A stream sends blocks of at most 354 trytes, which fills a datagram. Until 2026-12-31 it was 243, and a computer from before still gets such blocks: in OPEN the client says what it can take, and OPENED tells what both can. Every block has a number, and the receiver takes them only in order. Three blocks may be under way before the first one is confirmed: the **window**. An ACK confirms everything up to its number.

```mermaid
sequenceDiagram
    participant A as client
    participant B as server
    A->>B: OPEN
    B-->>A: OPENED
    A->>B: DATA 0
    A-xB: DATA 1, lost
    A->>B: DATA 2
    Note over A: three are under way: DATA 3 has to wait
    B-->>A: ACK 0
    A->>B: DATA 3
    Note over B: throws 2 and 3 away
    B-->>A: MISSING 1
    A->>B: DATA 1, 2 and 3 again
    B-->>A: ACK 1, ACK 2
    B--xA: ACK 3, lost
    Note over A: 500 ms without an answer
    A->>B: DATA 3 once more
    Note over B: had it already: confirms, but does not take it twice
    B-->>A: ACK 3
    A->>B: END 4
    B-->>A: ACK 4
```

| Rule | Value |
|---|---|
| Blocks under way in one direction | 3 (`STREAM_WINDOW`). The sender keeps a copy of each, so a `struct stream` is about 750 trytes larger than with one block |
| What is sent again | everything that is under way ("go back n"). So the receiver needs no room for blocks that come too early |
| When | at once after a MISSING, but only once for the same block; else after 500 ms without an ACK, then twice as long each time, up to 4 s |
| Tries before the stream is given up | 8, about 24 s without an ACK |
| A reader that takes its time | sends no ACK, so at most three blocks leave the sender |
| How long a reader waits for the next block | 60 s |
| Server busy with somebody else | the client knocks again every 200 ms, up to 100 times |
| Check | a word over the whole block, in addition to the check of the chip. It goes from program to program, so it also covers the memory of both computers |

**When `stream_write` returns**, up to three blocks may still be under way. Every later call for the stream looks after them, also `stream_read`. `stream_end` and `stream_flush` wait until the other side has everything. A program that does something else for a long time after writing calls `stream_flush` first.

**What the window brings.** One block at a time leaves the wire idle while the answer travels. Measured on 2026-12-26, two computers in the test program, 48,600 trytes; in the first column is the time that a frame waits before the other computer sees it (the server runs a machine in slices of 5 ms, 25,000 cycles). `StreamWindowTests` measures it again.

| Test | One block, cycles for each tryte | Three blocks | (Nine) |
|---|---|---|---|
| 2,000 cycles, `stream_write` of everything | 264 | 175 | 175 |
| 20,000 cycles | 362 | 191 | 176 |
| 100,000 cycles | 909 | 360 | 190 |
| 20,000 cycles, `stream_write_bytes` | 326 | 241 | 240 |
| 20,000 cycles, 40 trytes in each write | 1,710 | 1,144 | 992 |
| 20,000 cycles, question and answer of 40 trytes | 1,508 | 1,508 | 1,508 |
| `NET COPY` of `CC.EXE`, 68,649 trytes, with both disks | 259 | 150 | 148 |

**What was done on 2027-01-01.** A profile of `NET COPY` showed the wire busy for 7 % of the time and both processors for 97 %. So the work of the programs was made smaller, not the wire faster:

| Step | `NET COPY` of a text, 60,000 trytes | of `CC.EXE`, 71,654 trytes |
|---|---|---|
| before | 184 cycles for each tryte | 152 |
| files go as they are and no longer as `stream_write_bytes` packs them; the check of a block is in assembly | 109 | 106 |
| blocks of 354 trytes, and a shorter pause of the disk | 93 | 90 |
| a check over words; a received block is not copied any more; an ACK for every second block; fewer questions for the time; whole sectors from and to the disk; small characters are packed | 57 | 69 |

**Small characters.** The packing `bytes` puts 7 bytes into 4 trytes. It cuts a stream of bits into pieces of 14, and for a machine that counts in trits that means a dozen divisions by powers of two, at 20 cycles each. But a number from -364 to 364 has only six trits that are not 0. That is every byte, and every letter of most languages of Europe. So three of them fit into the 18 trits of a word exactly as they are, with two shifts and two additions:

```
word = first + second * 729 + third * 531441        (shifted by 6 and by 12 trits)
```

That is 1.5 characters in a tryte and not 1.75, but it takes 5.7 cycles for a character, and 4.7 to take it apart again. A stream looks at every block by itself: when all of it is small and it is longer than one block anyway, it is packed. Programs, pictures and everything else that uses whole trytes goes as it is, tryte by tryte.

The kind of a block says what was done. Its lowest three trits are the kind (`OPEN` ... `MISSING`), and above them stand

| Added to the kind | Meaning |
|---|---|
| 27 | the check is the sum of words |
| 81 · n, n = 1 to 6 | the data is packed, and n - 1 characters at the end are none |
| 729 | no ACK for this block, the next one follows at once |

Only two computers that both say 355 in OPEN and OPENED use them: it means blocks of 354 trytes and all of this.

Who asks and then waits for the answer gains nothing: only one block is under way anyway. At about 175 cycles (120 since 2027-01-01) the processors are the limit, no longer the wire. Nine blocks would help only over slow connections, and would fill the whole queue of a port, so that nobody else could knock.

**Computers from before** 2026-12-26 know one block at a time and no MISSING. Both ways still work, without asking who is who. As a sender such a computer is simply a window of one. As a receiver it takes the blocks one after the other from the queue of its port and confirms each; when one gets lost the clock repeats all.

## The programs

| Command | What it does |
|---|---|
| `NET` | the state of the network, the own station and name, counters, and who else is there |
| `NET NAME ANNA` | gives this computer a name until it is switched off. In `C:\AUTOEXEC.BAT` it stays |
| `NET SHARE folder [/W]` | lets the others list and get what is in the folder; with `/W` also put files there. Ctrl+C ends it |
| `NET DIR 2:` | lists what station 2 shares; a name works too, and a path and wildcards behind the colon |
| `NET COPY 2:A.TXT C:\T` | gets a file. `NET COPY A.TXT 2:` puts one there |
| `NET CHAT` | everybody who has typed it reads what the others say. Esc ends it |
| `PING 2 [times]` | asks for an answer and measures how long it takes |

TCP/IP travels on the same frames, from port 4 to port 4, and has programs of its own: `PING` with addresses, `TRACERT IPCONFIG NETSTAT NSLOOKUP TELNET FTP HTTPD`. See [the chapter about the Internet](../book/3-programming/internet.md).

Two computers, measured:

```
C:\>NET
In the network socket: a cable. This is station 1, ANNA
Frames: 544 sent, 543 received, 0 damaged, 0 lost

Station  Name
      2  BERT
C:\>PING 2
Station 2 answers: 81 trytes there and back in 4 ms
Station 2 answers: 81 trytes there and back in 23 ms
Station 2 answers: 81 trytes there and back in 12 ms
Station 2 answers: 81 trytes there and back in 12 ms
4 sent, 4 answered
```

Most of that time is not the wire (85 trytes and the check take 774 cycles, 0.15 ms) but the two servers, which hand frames over between portions of machine time.

Before the window came (2026-12-26), `NET COPY` brought `EDIT.EXE` (57,152 trytes) over in 1.8 seconds and took `CC.EXE` (59,241 trytes) the other way in 1.9 (measured). Both copies were identical. Since 25 December 2026 files of bytes and most texts take four trytes on the wire for seven, when both stations know that form; programs go as before.

**What a share gives away.** Only the folder and what is below it. Every path from outside goes through one function, `path_inside` in `os/lib/path.c`, which `FTPD` and `HTTPD` use as well: it takes names with `\` between them and refuses an empty name, `.`, `..`, a drive, a wildcard and the names of devices. What is left can only lead downwards. Without `/W` nothing can be written. There is no password: whoever is on the network may read. One client is served at a time; others wait at the door. Hidden files, and everything below a hidden folder, are answered as if they were not there, and cannot be replaced (`path_hidden`, the same for all three servers).

An incoming file is called `NETPART` until all of it is there. Only then it replaces an old one.

**The chat** is one datagram for everybody per message. Nobody confirms it, so a message can get lost, as in a loud room.

## The network between copies of TernarySim

All copies run on this computer. One is the switch, the others plug into it.

1. Start the copies on different ports, each with its own data folder. See [running.md](../guide/running.md).
2. On one page open the settings, section "Network", and choose **Be the switch**. The page says which port to enter on the others. This machine is station 1.
3. On each of the others choose **Plug in** and enter that port. The switch gives out the numbers 2 to 13.
4. Type `NET` in TernDOS.

The network is off until somebody chooses it. The choice is kept and holds again after a restart.

| Rule | Source |
|---|---|
| The address is always 127.0.0.1; the user enters a port and nothing else. No copy on another computer can join | `LinkCaller` |
| The call is a WebSocket to `/ws/network` with the header `X-TernarySim-Network: <own port>` and the subprotocol `ternarysim-network-1`. A request with an `Origin` is refused (403), so no web page can plug itself in | `NetworkHandshake` |
| No proxy, no cookies, no redirects. The caller hangs up when the answer does not name the subprotocol | `LinkCaller`, shared with the serial cable |
| A copy that is not the switch refuses (409); a switch without a free place too (503) | `VirtualNetwork.Accept` |
| The first message from the switch is one tryte, the station number. After that every message is one frame with its check, 16 bits per tryte. A message that is too long or holds a number that is no tryte ends the connection | `VirtualNetwork`, `LinkLine` |
| The switch looks at the first tryte and passes the frame on to that station, or to all. A frame that names another sender than the one it came from is dropped | `VirtualNetwork.PassOn` |
| The switch does not look at the check tryte; the receiving chip does | `VirtualNetwork.PassOn` |
| At most 81 frames wait for a machine. More are dropped and counted | `NetworkCable.Capacity` |
| When the switch goes away, the others call again after 1, 2, 4 and from then on every 5 seconds, and ask for the number they had. They go on until the user chooses **Nothing** | `VirtualNetwork`, `LinkCaller` |

Station 14 is the internet gateway, the only way out of this network. It is off until the user switches it on: [internet.md](../guide/internet.md).

The last rule of the table differs from the serial cable, where pulling one end pulls the other. A switch that is switched off for a moment should not disconnect everybody for good.

`GET` and `PUT /api/network` are the web interface; see [server.md](../simulator/server.md#the-network).

## A router between the cable and the network

A computer can have a cable in the network socket and one in the serial port. Then it can pass TCP/IP datagrams on:

```mermaid
flowchart LR
    A["A<br/>10.18.1.1"] -- serial cable --- B["B, the router<br/>10.18.1.2 and 10.18.0.1"]
    B -- network --- C["C<br/>10.18.0.2"]
    B -. never .- G["station 14, the gateway"]
```

| Computer | Types | Why |
|---|---|---|
| A | `IPCONFIG /SERIAL ON` | nothing is in its network socket, so everything for a station goes to the other end of the cable by itself |
| B | `IPCONFIG /SERIAL ON`, `IPCONFIG /ROUTE ON` | off after every start |
| C | `IPCONFIG /VIA 10.18.0.1` | the way back. Without it C takes a datagram from the cable for forged and drops it |

```
C:\>TRACERT 10.18.0.2
The way to 10.18.0.2, at most 30 computers:
 1   35 ms   35 ms   34 ms  10.18.1.2
 2   43 ms   45 ms   45 ms  10.18.0.2
```

The switches are part of `IPCONFIG` because `/SERIAL` is there and because its page shows the result. There is no table of routes: only one kind of network can be behind a station, 10.18.1.0/30, so one number is enough.

**What a router exposes.** Think before you type `/ROUTE ON`:

- Whoever holds the other end of the cable reaches **every server on every station that has typed `/VIA`**: `TELNETD` gives a prompt without a password, `FTPD /W` lets everybody write. And these stations reach the servers of the computer on the cable.
- A station that has not typed `/VIA` drops what comes from the cable, without an answer. The datagrams still arrive there and take time.
- **The way to the Internet stays closed.** A router never passes anything on to or from station 14, also when the gateway is switched on. The sender gets "not allowed" (ICMP 3/13).
- `NET SHARE`, `NET CHAT` and the names of stations are no TCP/IP. They stay on the network.
- Every program in the computer may throw the switch, as with `/SERIAL`. `IPCONFIG` shows "Passes on" while it is on.

**What does not work.** A computer with a network cable of its own uses that for all of 10.18.0.x, never the serial line. Two routers on one network both have 10.18.1.0/30 behind them, so each station can choose only one. A router answers only at the address that is on your side: A reaches B as 10.18.1.2, not as 10.18.0.1.

## Limits

| Limit | Value |
|---|---|
| Computers on one network | 13, all on this computer |
| Data in a frame, a datagram, a block of a stream | 361, 359, 354 trytes |
| Received frames in the chip | 3 |
| Ports open at once in one computer, datagrams waiting at each | 9, 9 |
| Error counters of the chip | 13 each; the kernel adds them up |
| Blocks of a stream under way | 3 in each direction |
| Networks joined to each other | a network and a serial line, by a computer that has both and has typed `IPCONFIG /ROUTE ON`; TCP/IP only ([below](#a-router-between-the-cable-and-the-network)). Two networks cannot be joined. TCP/IP datagrams for other addresses go to station 14, the gateway |

What was tried on 2026-12-24: two servers, both on the fast engine, one of them on the gates, and both on the gates. With both on the gates a ping and a copy of 2,001 trytes worked; the copy took 32.5 seconds of real time, because the gates run the clock at a small part of its speed. Three servers on the fast engine saw each other, answered pings and chatted. With one of the two on the transistor engine, `PING` got four answers of four.

## Exercises

1. **Look.** Open U16 on the board while a second computer sends you a ping, and stop when `RX_ON` is +. Find the tryte with your station number.
2. **Count.** How many cycles does the longest frame take on the wire? (Answer: 364 trytes of 9 trits, 3,276 cycles, 0.66 ms.)
3. **Predict.** Two computers send you three frames each, and your program has switched interrupts off. How many do you get? Check with port 112.
4. **Write** a program that opens port 100 and sends back every datagram it gets. What must it do so that two of them do not talk to each other for ever? (Look at how the kernel avoids that.)

## Where to read more

| You want | Read |
|---|---|
| the other chips, the bus and the port map | [board.md](board.md) |
| the serial port | [serial.md](serial.md) |
| the system calls | [system-calls.md](../os/system-calls.md) |
| the shell | [shell.md](../os/shell.md) |
| the registers as a contract | `docs/spec/02-machine.md`, k=12 |
