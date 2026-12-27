# Week 1: Two computers and a wire

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

How do two computers that know nothing of each other find out that the other one is there? This week there are two machines, a cable that is only a program, and the question: what does it cost to say "are you there?"

> **Notes.** Reading: [The network controller and the network](../../../hardware/network.md), up to "Registers"; [Tools: Network](../../../guide/tools.md#network). Lab: [Lab 1](../labs/01-two-computers-and-a-wire.md). Everything in this course happens between two copies of TernarySim on **one** real computer; nothing needs the real Internet, and the internet gateway stays off. Before the lesson both machines must be started and plugged together (lab 1, part 1).

## Try it first

Two machines are plugged together. On station 2 type `NET`, then `PING 1 4`. What do you expect to see? How many frames travel for the four pings?

```text
H:\>net
In the network socket: a cable. This is station 2, BERT
Frames: 8 sent, 8 received, 0 damaged, 0 lost

Station  Name
      1  ANNA
```

> **Notes.** `NET` shows the station number, the name, the counters of frames, and the other stations that answered. Let the students guess the frame count before the next slide: it is 4 sent and 4 received.

## Station, name, frame

- A **station** is one computer on the wire. The numbers are 1 to 13. Number 0 means "everybody".
- A **name** is a word you give with `NET NAME ANNA`. It lives until the computer is switched off.
- A **frame** is what the wire carries: the station it is for, the station it comes from, data, and a check at the end. At most 363 trytes.

| Tryte | Content |
|---|---|
| 0 | the station it is for |
| 1 | the station it is from (the chip writes it, whatever the program put there) |
| 2 and on | data |
| last | the check tryte, made by the chip |

> **Notes.** Source: [network.md, "The frame"](../../../hardware/network.md#the-frame). The point about tryte 1: a program cannot pretend to be another station at this level. At the level of IP (week 3) the same rule appears again.

## What does a ping cost?

`PING 1 4` asks station 1 four times. Counting the frames before and after, with a program that sends nothing itself:

```text
H:\>frames
station 2 BERT: 19 sent, 19 received, 0 damaged, 0 lost
H:\>ping 1 4
Station 1 answers: 81 trytes there and back in 4 ms
Station 1 answers: 81 trytes there and back in 4 ms
Station 1 answers: 81 trytes there and back in 4 ms
Station 1 answers: 81 trytes there and back in 3 ms
4 sent, 4 answered
H:\>frames
station 2 BERT: 23 sent, 23 received, 0 damaged, 0 lost
H:\>ping 10.18.0.1 4
10.18.0.1 answers: 32 bytes there and back in 7 ms, time to live 64
10.18.0.1 answers: 32 bytes there and back in 7 ms, time to live 64
10.18.0.1 answers: 32 bytes there and back in 7 ms, time to live 64
10.18.0.1 answers: 32 bytes there and back in 6 ms, time to live 64
4 sent, 4 answered
H:\>frames
station 2 BERT: 27 sent, 27 received, 0 damaged, 0 lost
H:\>ping ANNA 1
10.18.0.1 answers: 32 bytes there and back in 7 ms, time to live 64
1 sent, 1 answered
H:\>frames
station 2 BERT: 29 sent, 29 received, 0 damaged, 0 lost
```

> **Notes.** The first ping adds 4 sent and 4 received. `PING 10.18.0.1 4` (an IP ping, week 3) is also 4 and 4. `PING ANNA 1` adds **2** each way: one frame pair to ask "who is ANNA?" and one for the ping. A name costs a question. (With a third computer on the wire it adds 3 each way: that one answers the question too, and station 2 sends it an empty datagram back.) The counters are those of the kernel (`dos_netinfo`); the program `FRAMES` of the course reads them without sending anything.

## The wire

```mermaid
flowchart LR
    A["Station 1<br/>ANNA"] --- W["the wire:<br/>one trit in every clock cycle"] --- B["Station 2<br/>BERT"]
```

| | |
|---|---|
| Speed | one trit per clock cycle: 5 million trits a second, about 556,000 trytes |
| Longest frame | 363 trytes and the check: 3,276 cycles, 0.66 ms |
| Frames waiting in the chip | 3 |
| Interrupt | line 6 |

> **Notes.** From the table in [network.md](../../../hardware/network.md#summary). The 4 ms of a ping are not the wire (the book says 774 cycles, 0.15 ms, for a frame of 85 trytes): they are the two servers handing frames to each other between slices of machine time. A student who wants a hard number for the wire should compute it from the table, not read it off the ping.

## How a frame is checked

The chip adds a check tryte: nine flip-flops in a row that compute the remainder of a division of the whole frame by a polynomial, counted modulo 3. The receiver sends the whole frame, check included, through the same flip-flops and must find all nine zero. They start at 1, not at 0, so a dead wire full of zeros is no frame.

- A wrong check: the frame is **damaged** and thrown away, and counted.
- No room (three frames waiting already): the frame is **lost**, and counted.
- Frames for other stations are neither.

> **Notes.** Source: [network.md, "The frame" and "Registers"](../../../hardware/network.md#registers). The checks are the first of three lessons that come back in every layer: a layer adds one thing the lower one cannot do (here: "the whole frame is right"), and it does not promise more than that.

## Four layers

| Layer | Unit | Adds |
|---|---|---|
| wire and chip | frame | a station address, a check, "only what is for me" |
| kernel | datagram | a port, so that several programs can use the network |
| library | stream | everything arrives, once and in order, or both sides learn that it did not |
| program | lines and files | a meaning |

TCP/IP travels **on** these frames, from port 4 to port 4. We will take them one by one: weeks 2 and 3 for the lower two, weeks 4 to 6 for the upper two, week 7 for the web, week 8 for what goes wrong.

> **Notes.** This is the table of [network.md, "Four layers"](../../../hardware/network.md#four-layers). The course follows the usual order of a network course from the bottom: link, network, transport, application. The TERN-1 has no ARP: the IP address says the station directly (10.18.0.n is station n), so one layer that a real Ethernet needs is missing here. Say so, so students do not think the missing layer is a feature of all networks.

## Binary and ternary

| | Binary computers | This machine |
|---|---|---|
| unit on the wire | bytes in octets (8 bits) | trytes of 9 trits; one trit per cycle |
| check of a frame | a CRC of 32 bits on real Ethernet | nine flip-flops, remainder modulo 3 |
| address of a station | a MAC address of 48 bits, found with ARP | a number from 1 to 13 from three wires; no ARP |
| frame size | up to 1,500 bytes | up to 363 trytes |

> **Compare with binary.** A ternary wire could carry three levels, and one wire carries more than one bit per moment. Here the wire is a simulation that sends one trit per cycle, so the gain of a trit over a bit (about 1.58 bits) is not used to make the wire faster, only to make the tryte larger. The price comes in week 3: the Internet speaks bytes, and a byte is not a tryte.

> **Notes.** Be careful with the "1.58 bits": log2(3) = 1.585. It is a property of the number system, and this simulator does not claim a faster wire because of it. The MAC and CRC data about real Ethernet are general knowledge (IEEE 802.3), not measured here.

## Summary

- A frame is an address, a sender, data and a check; the chip does the check.
- Frames can be damaged (a wrong check) or lost (no room). Both are counted.
- A name costs a question; a ping costs one frame each way.
- Everything above builds on this, and each layer adds exactly one thing.

> **Notes.** Next week: what the kernel adds (ports) and what a program can send with `dos_netsend`. Lab 1 is the first look with two machines, plus `PING`, `NET` and the counters.
