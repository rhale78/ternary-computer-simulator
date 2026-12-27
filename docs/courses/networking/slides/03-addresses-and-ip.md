# Week 3: Addresses and IP

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A frame knows a station number, 1 to 13. The Internet has billions of computers. What does a layer need to add so that a letter can find a house in another street?

> **Notes.** Reading: [The Internet](../../../book/3-programming/internet.md), sections 1 and 6; [network.md](../../../hardware/network.md#a-router-between-the-cable-and-the-network) for routers. Lab: [Lab 3](../labs/03-addresses-and-ip.md). The contract between machine and host is in [13-internet.md](../../../spec/13-internet.md), which the students may read for the exact rules.

## Try it first

What are the address of this computer, its mask and its gateway? What is "10.18.0"?

```text
H:\>ipconfig
NET
  Address        10.18.0.2
  Mask           255.255.255.0
  Gateway        10.18.0.254
  Names          10.18.0.254
  Station        2, called BERT
  Largest        576 bytes in one datagram

LOOPBACK
  Address        127.0.0.1
  Mask           255.0.0.0
  Largest        576 bytes in one datagram
H:\>tracert 10.18.0.1
The way to 10.18.0.1, at most 30 computers:
 1    8 ms    9 ms    9 ms  10.18.0.1
```

> **Notes.** The station is 2; the address ends in 2. The network is 10.18.0.0/24: 24 bits of the address are the street, 8 the house. The gateway at 10.18.0.254 is station 14; it is off unless somebody switched the gateway on, and **it stays off in this course**.

## One address, four numbers

- 10.18.0.n is station n (1 to 13). **No ARP:** the address says the station, so no question is needed.
- 10.18.0.254 is the gateway, the way out to the real Internet; 255.255.255.255 and 10.18.0.255 are everybody.
- 127.0.0.1 is this computer itself. Everything in this course also works with one machine and no cable.
- Everything outside 10.18.0.0/24 goes to the gateway. Nothing is passed on when the gateway is off.

An IP datagram travels as the data of an ordinary datagram **from port 4 to port 4**:

| Tryte | Content |
|---|---|
| 0, 1 | to station, from station |
| 2, 3 | 4, 4 |
| 4 and on | the whole IP datagram, packed, 7 bytes in 4 trytes |

> **Notes.** From [13-internet.md](../../../spec/13-internet.md#what-both-sides-share). The point of "port 4": IP is not below the datagram, it **rides on** the datagram. So the stack here is frame, then datagram, then IP; a real stack has Ethernet, then IP. This is a design that a student can find strange; it is the cost of building the Internet on a machine whose frames were designed first.

## The header

IPv4 has a header of at least 20 bytes. The fields that matter now:

| Field | Size | Meaning |
|---|---|---|
| version, header length | 4 + 4 bits | 4, and how many 4-byte words |
| total length | 16 bits | header and data; at most 576 here |
| time to live | 8 bits | every computer on the way takes one off; at 0 the datagram ends |
| protocol | 8 bits | 1 ICMP, 6 TCP, 17 UDP |
| header check sum | 16 bits | against a wrong header |
| source, destination | 32 bits each | the four-number addresses |

> **Notes.** The field table is general IPv4 (RFC 791); the limit of 576 bytes is from the spec. The machine drops a datagram whose check sum, length or version is wrong "without an answer", and does not trust the length field: it is compared with what has arrived.

## The check sum

Add the 16-bit words, add the carries back, turn it round. A header whose sum is right, checked with the sum in it, gives 0.

```text
H:\>ipsum 4500 0073 0000 4000 4011 0000 c0a8 0001 c0a8 00c7
sum of the words: 2479c
after adding the carries: 479e
turned round: b861
H:\>ipsum 4500 0073 0000 4000 4011 b861 c0a8 0001 c0a8 00c7
sum of the words: 2fffd
after adding the carries: ffff
turned round: 0000
```

The program `IPSUM` of this course does it. It is written without `&` and `>>`, because on a ternary machine those do **not** work on bits:

```c
sum = sum % 65536 + sum / 65536;
```

> **Notes.** The example header is a well-known one: the sum should come out b861, and does. The comment about `&` and `>>`: on the TERN-1 the shift operators move trits, so `sum >> 16` would divide by 3^16, not 2^16. The first version of `IPSUM` used `sum >> 16` and printed wrong numbers; the fix is the division. That is a real finding of writing the course. See [Tern C](../../../toolchain/tern-c.md) for what the operators do.

## Time to live and the way there

`TRACERT` sends datagrams with a time to live of 1, then 2, and so on; every computer that ends one answers.

```text
H:\>tracert 10.18.0.1
The way to 10.18.0.1, at most 30 computers:
 1    8 ms    9 ms    9 ms  10.18.0.1
```

One street has one hop: station 1 answers itself. A **router** is a computer with two connections that passes datagrams from one to the other and takes one off the time to live.

```mermaid
flowchart LR
    A["A<br/>10.18.1.1"] -- serial cable --- B["B, the router<br/>10.18.1.2 and 10.18.0.1"]
    B -- network --- C["C<br/>10.18.0.2"]
```

> **Notes.** The picture is that of [network.md, "A router between the cable and the network"](../../../hardware/network.md#a-router-between-the-cable-and-the-network). It needs three computers (two switches and a serial cable), which this course does not need; the lab uses the page's description only. The `TRACERT` line above comes from the real machine with one hop. With a third computer set up as in the picture, `TRACERT` from A shows two lines, B first and then C.

## Nobody there

```text
H:\>ping 10.18.0.7 1
No answer from 10.18.0.7
1 sent, 0 answered
```

A datagram to 10.18.0.7 is accepted by the kernel (it is a good address) and disappears: nobody has that station number. The ping gets no answer and **no error message**. A port nobody has (week 4) is different: there the other kernel answers.

> **Notes.** Listed in the spec: the addresses 10.18.0.0 and 10.18.0.14 to 10.18.0.253 belong to nobody. The result "No answer" is what the experiment printed for station 7, which is a good address with no computer behind it.

## Binary and ternary

| | Binary computers | This machine |
|---|---|---|
| The byte | 8 bits, the unit of the Internet | 7 bytes are packed into 4 trytes |
| Header fields | 16 and 32-bit words | the same fields, but each is made of bytes taken out of trytes |
| Cost | none | packing and unpacking: 23,600 and 40,800 cycles for a datagram of 576 bytes |
| A byte per tryte | | would waste room: a byte has 256 values, a tryte has 19,683 |

> **Compare with binary.** Here the ternary machine is plainly **worse**. The Internet is made of bytes. A ternary computer that wants to speak it must cut every number into bytes and every byte back, and for the long wire pack seven bytes into four trytes to waste nothing. The spec gives the cost it measured for the serial line; the check sum above shows the other price: programmers must not use `&` and `>>` as in binary.

> **Notes.** The numbers 23,600 and 40,800 and 576 bytes = 331 trytes are from [13-internet.md, "Over the serial line"](../../../spec/13-internet.md#over-the-serial-line); they were measured there for the serial path, not for this network. 19,683 is 3^9. Say that the student can verify the packing claim from [12-binary.md](../../../spec/12-binary.md) if wanted.

## Summary

- An IP address says which station directly (no ARP). 127.0.0.1 is the machine itself.
- An IP datagram rides inside a datagram from port 4 to port 4.
- A header has a length, a time to live, a protocol and a check sum; a wrong one is dropped without a word.
- A check sum is arithmetic, and on this machine it must be written with `%` and `/`, not with `&` and `>>`.

> **Notes.** Next week: what sits on top of IP: UDP, ICMP and names.
