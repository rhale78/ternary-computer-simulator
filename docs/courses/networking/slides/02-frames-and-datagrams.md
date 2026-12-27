# Week 2: Frames and datagrams

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

One computer runs many programs. A frame arrives at the computer: which program gets it? And what happens when twenty of them come at once and the program is not looking?

> **Notes.** Reading: [network.md, "Datagrams: the kernel"](../../../hardware/network.md#datagrams-the-kernel). Lab: [Lab 2](../labs/02-frames-and-datagrams.md). Programs: `dgecho.c`, `dgsay.c`, `dgflood.c`, `dgcount.c` in [code](../code/).

## Try it first

On station 1 run `dgecho` (it waits at port 100). On station 2 ask it something. What does the answer look like?

```text
H:\>dgsay 1 100 hello
answer from station 1, port 100, 5 trytes: HELLO
H:\>dgsay 1 101 anyone
answer from station 1, port 101, 0 trytes:
H:\>dgsay 1 100 stop
answer from station 1, port 100, 4 trytes: STOP
```

On station 1 the screen shows:

```text
H:\>dgecho
waiting at port 100
from station 2, port 101: hello
from station 2, port 104: stop
```

> **Notes.** `DGECHO` answers with capitals. The second `dgsay` goes to port 101, where nobody listens. The answer has 0 trytes: the kernel of station 1 sent an **empty datagram** back so the sender learns at once that nobody is there. Ask the class why the sender's port number moved from 101 to 104 on the other screen (every `dgsay` opens a new free port: 0 means any).

## A datagram is a frame with two port numbers

| Tryte | Content |
|---|---|
| 0, 1 | to station, from station (the frame) |
| 2, 3 | to port, from port |
| 4 and on | up to 359 trytes for the program |

A station is a computer; a **port** is a mailbox in it. Nine ports can be open at once, and nine datagrams may wait in each.

```c
int handle = dos_netopen(100);      /* port 100; 0 gives any free port */
dos_netsend(handle, &out);          /* out.station, out.port, out.length, out.data */
dos_netrecv(handle, &in, 1000);     /* sleeps up to 1000 ms; 1 when something came */
```

> **Notes.** Source: [network.md](../../../hardware/network.md#datagrams-the-kernel). Port 1 is the kernel itself (it answers ping and "who is there?"), port 4 belongs to TCP/IP and `dos_netopen(4)` is refused. A datagram to the own station never reaches the chip: the kernel delivers it.

## Nothing promises arrival

Twenty datagrams from station 2, numbered 1 to 20, to a program on station 1 that does not look for eight seconds:

```text
H:\>dgflood 1 100 20
sent 20 datagrams, 0 refused
H:\>frames
station 2 BERT: 49 sent, 29 received, 0 damaged, 0 lost
```

```text
H:\>dgcount 8
not looking for 8 seconds
9 datagrams were waiting: the first was number 1, the last number 9
H:\>frames
station 1 ANNA: 29 sent, 49 received, 0 damaged, 11 lost
```

> **Notes.** Nine waiting: the queue of the port holds nine, the first nine that came. The other eleven were thrown away, and the kernel counted them as "lost" (11). Station 2 did not learn anything: 20 sent, 0 refused. This is the first of three ways in which a datagram can disappear: the queue of its port is full, the chip has no room, or the check was wrong.

## Who loses what

```mermaid
flowchart TD
    S["Sender: dos_netsend"] --> W["wire"]
    W --> C{"check right?"}
    C -- no --> D1["damaged: counted, dropped"]
    C -- yes --> Q{"room in the chip? (3)"}
    Q -- no --> D2["lost: counted"]
    Q -- yes --> K{"room in the port? (9)"}
    K -- no --> D3["dropped by the kernel: counted as lost"]
    K -- yes --> P["the program reads it"]
```

The sender sees **none** of this. That is what "no promise" means: not that datagrams usually get lost, but that you cannot tell.

> **Notes.** The diagram follows the text of [network.md](../../../hardware/network.md#registers) (damaged and lost) and the measurement above. "Counted as lost" for the port queue is the observation of the experiment: the kernel counter said 11 lost after the flood. The kernel counts the chip loss and the port loss in one counter (`os/kernel/net.c`).

## Everybody

Station number 0 means "everybody else":

```text
H:\>dgsay 0 100 hi-all
answer from station 1, port 100, 6 trytes: HI-ALL
```

Station 1 had `dgecho` running at port 100, and so it got the datagram of station 2 although that was sent "to nobody in particular". No password, no list of guests.

> **Notes.** The chat of `NET CHAT` is one such datagram for everybody per message, with no confirmation: [network.md](../../../hardware/network.md#the-programs). It comes back in week 8, because **what is sent to everybody can be read by everybody who opens that port**.

## What the kernel keeps for itself

| Rule | Why |
|---|---|
| Port 1 answers ping and "who is there?" | the computer answers whatever program is running |
| A port nobody has gets an empty datagram back | the sender learns at once |
| Empty datagrams and those for everybody are never answered that way | two computers must not answer each other for ever |
| 54 packets for all, a program that sends may use all but 18 | a busy sender cannot make the computer deaf |

> **Notes.** From [network.md](../../../hardware/network.md#datagrams-the-kernel). The third row is the lesson in a protocol design: **an error message must never cause an error message**. ICMP has the same rule (week 4).

## Binary and ternary

| | Binary computers | This machine |
|---|---|---|
| Port | 16 bits, 1 to 65,535 | 2 to 9,841 (the largest value of nine trits) |
| Datagram payload | up to 65,507 bytes in UDP | at most 359 trytes at this level |
| Order of the bytes | big endian on the wire (network byte order) | no byte order: a tryte is one number |

> **Compare with binary.** There is one headache that a binary programmer has and this machine does not: the order of the bytes of a number. A tryte is one unit and is sent whole. The headache comes back in week 3, when the Internet needs 16-bit numbers in a header and this machine has to cut its trytes into bytes first.

> **Notes.** "9,841" is the largest value of 9 balanced trits (3^9 - 1)/2 = 9,841; the documentation says the ports run 2 to 9,841. UDP and byte order of real networks: general knowledge (RFC 768 and 791).

## Summary

- A datagram is a frame plus ports; a port is a mailbox.
- A datagram may disappear without anyone telling the sender: wrong check, no room in the chip, no room in the port.
- 9 waiting at a port; the 20-datagram flood left 9 and a counter of 11 lost.
- A kernel answer for "nobody at this port" avoids a long wait; it must never itself be answered.

> **Notes.** Next week: IP addresses on top of these frames.
