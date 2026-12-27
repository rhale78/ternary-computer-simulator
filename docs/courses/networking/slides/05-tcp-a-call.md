# Week 5: TCP, a telephone call

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Week 2 lost eleven of twenty postcards. A file cannot be sent like that. What do two computers have to say to each other so that nothing is lost, nothing comes twice, and both know when it is over?

> **Notes.** Reading: [The Internet](../../../book/3-programming/internet.md), sections 5, 7 and 8; [network.md, "The stream"](../../../hardware/network.md#the-stream-neth) for the older stream of the library that works on datagrams. Lab: [Lab 5](../labs/05-tcp-a-call.md). Programs: `store.c`, `tcpcall.c`, `burst.c`, `burstsink.c`.

## Try it first

`STORE` is a server at port 7000 on station 1. `TCPCALL` calls it from station 2 and sends five lines. What do the words in square brackets tell you?

```text
H:\>tcpcall 10.18.0.1 7000 SET+color+blue GET+color GET+size LIST QUIT
[ESTABLISHED]
< STORE ready
> SET color blue
< OK
> GET color
< blue
> GET size
< NONE
> LIST
< color
< .
> QUIT
< BYE
[CLOSED]
```

> **Notes.** The brackets show the state of the connection, from `tcp_state`: ESTABLISHED after the connect, CLOSED at the end. Between them the lines are text; `LIST` has an answer of several lines that ends with a point. This protocol is ours: we invented it for the course.

## Lost against kept

Twenty postcards (week 2): nine arrived. Now ten bytes at a time, 300 times, to a program that does not read for three seconds:

```text
H:\>burst send 10.18.0.1 300
wrote 300 pieces of 10 bytes
```

```text
H:\>burstsink
...
read 6: 500 bytes
read 7: 36 bytes
read 8: 140 bytes
3000 bytes in 8 reads
```

All 3,000 bytes. While the program did not read, they waited in the connection's receive room (4,288 bytes). Nothing was lost. Had the room been full, the sender would have had to wait.

> **Notes.** The reader read nothing for the first 3 seconds. The whole 3,000 bytes still came, in 8 reads. The head of the output is cut (the first reads are not shown). Compare with the flood of week 2: the datagram program could not have asked the sender to wait. That ability is what TCP adds: **flow control**.

## The call

```mermaid
sequenceDiagram
    participant A as client
    participant B as server
    A->>B: SYN (can we talk? my numbers start at x)
    B->>A: SYN, ACK (yes; mine start at y)
    A->>B: ACK
    Note over A,B: ESTABLISHED
    A->>B: data
    B->>A: ACK
    A->>B: FIN (nothing more from me)
    B->>A: ACK, FIN
    A->>B: ACK
    Note over A: TIME_WAIT
```

Every byte has a number. An ACK says "I have everything up to here". If an ACK does not come, the sender sends again.

> **Notes.** The picture is the usual three-way handshake and four-step close of RFC 793; the simulator follows the RFCs as the spec says ("Everything is as in the RFCs: the byte order, the check sums ... the sequence numbers modulo 2^32"). The course does not show a recorded handshake on the wire, because **a program cannot read the frames of others**: it sees only the states.

## States

The server sits in LISTEN. The client, afterwards, in TIME_WAIT:

```text
H:\>netstat
Kind   Port  Other side             State     Waiting  Program
TCP    7000  anybody                LISTEN          0     32 STORE

Datagrams: 11 received, 11 sent
Dropped: 0 damaged, 0 fragments, 0 with an address that cannot be true,
         1 for a port that nobody has, 0 because a program was too slow
```

```text
H:\>netstat
Kind   Port  Other side             State     Waiting  Program
TCP   63953  10.18.0.1:7000         TIME_WAIT       0      - has ended

Datagrams: 38 received, 44 sent
Dropped: 0 damaged, 0 fragments, 0 with an address that cannot be true,
         0 for a port that nobody has, 0 because a program was too slow
```

TIME_WAIT is the side that closed first, waiting in case the last ACK was lost. It frees the port only after a while. When both sides close at almost the same time, as can happen here after `QUIT`, both show TIME_WAIT.

> **Notes.** `NETSTAT` shows connections, open ports and counters. In the second listing the program name is "- has ended": the program has gone but the kernel still keeps the connection. "1 for a port that nobody has" in the first listing is the call at port 4001 of the week before, counted.

## One write is not one read

TCP carries a **stream of bytes**, not messages. Three writes of 5, 5 and 7 bytes:

```text
H:\>burst serve
(on the other computer:)
H:\>burst read 10.18.0.1
read 1: 5 bytes
read 2: 5 bytes
read 3: 7 bytes
```

Twenty writes of 10 bytes, read slowly:

```text
H:\>burstsink
read 1: 200 bytes
200 bytes in 1 reads
```

One read got all twenty writes at once, because they had arrived while the program was not reading. A different run may cut differently.

> **Notes.** Both listings are real, and they differ in how many reads there were; the first happened to give 3 reads for 3 writes, the second 1 read for 20 writes. Do not let students conclude that "usually it matches": it matches only when the receiver is as quick as the sender. A protocol that needs message boundaries must say where they are (a line end, a length at the front).

## Binary and ternary

| | Binary computers | This machine |
|---|---|---|
| Sequence numbers | 32 bits | 32 bits, taken modulo 2^32, as in the RFC |
| The numbers in the header | bytes in network order | cut from trytes, same as in week 3 |
| Segment size | 1,460 bytes on Ethernet | 536 bytes (576 minus two 20-byte headers) |
| A byte on the wire | one byte | a byte takes 4/7 of a tryte after packing |

> **Compare with binary.** TCP is where it hurts a ternary machine most. Every segment goes through packing (week 3). And a sequence number is 32 bits, but a word of the TERN-1 holds only -193,710,244 to 193,710,244 (18 trits), about 387 million values against 4.3 billion. So a sequence number does not fit in one word, and the code must keep it in two parts and wrap by hand at 2^32. A binary CPU adds and wraps for free. The protocol has no advantage from ternary; its only job is to look exactly like TCP everywhere else.

> **Notes.** The range of a word is the range of 18 balanced trits: (3^18 - 1)/2 = 193,710,244. How the library keeps the number is in `os/lib/inet*.c`; the course does not need it, and no cost is claimed. The segment size 536 is from the spec; 1,460 is the usual value for Ethernet (general knowledge).

## Summary

- TCP: a handshake, numbered bytes, ACKs, a window, and an orderly end.
- States are visible: LISTEN, ESTABLISHED, TIME_WAIT. `NETSTAT` shows them.
- A stream has no message boundaries. Make your own.
- Where a datagram flood lost 11 of 20, TCP delivered 3,000 of 3,000.

> **Notes.** Next week: write your own server on top of this.
