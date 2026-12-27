# Week 4: UDP, ICMP and names

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A postcard with a port on it. A note that says "nobody lives here". A telephone book. Three small things that every network needs before it can do anything useful.

> **Notes.** Reading: [The Internet](../../../book/3-programming/internet.md), sections 2 to 4. Lab: [Lab 4](../labs/04-udp-icmp-and-names.md). Programs: `udphear.c`, `udpsay.c`. Names with a point (`example.org`) need the gateway and the real Internet, which this course does not use: say so, and show that the machine then answers nothing.

## Try it first

`UDPHEAR` waits at port 4000 on station 1. From station 2 send it a word. Then send one to a port where nobody waits. Then to a station that does not exist.

```text
H:\>udpsay 10.18.0.1 4000 hello
answer from 10.18.0.1, port 4000: got it
H:\>udpsay 10.18.0.1 4001 hello
nobody listens at that port
H:\>udpsay ANNA 4000 stop
answer from 10.18.0.1, port 4000: got it
H:\>udpsay 10.18.0.7 4000 hello
no answer
```

What is different in the last two answers?

> **Notes.** The first answer is "got it" from port 4000: UDP works as a postcard with a reply. Port 4001: "nobody listens at that port": the other kernel sent a note back. Station 7: "no answer": nobody could send a note, so the program waited three seconds. The difference between "refused" and "silence" is the whole point of ICMP.

## UDP: a postcard

```c
int handle = udp_open(4000);
count = udp_receive(handle, ip, &port, card, INET_BLOCK, -1);
udp_send(handle, ip, port, "got it", 6);
```

- A UDP datagram has the **source port**, the **destination port**, a length and a check sum. That is all.
- At most 548 bytes (INET_BLOCK): 576 minus 20 for IP and 8 for UDP.
- No connection, no order, no confirmation. It can be lost, as in week 2.
- The sender needs a port, too, or the answer would not know where to go: `udp_open(0)` takes any free one.

> **Notes.** The arithmetic of 548: [13-internet.md](../../../spec/13-internet.md#what-both-sides-share) gives 576 bytes for a whole datagram; sys.h defines INET_BLOCK as 548. The header of UDP is 8 bytes (RFC 768), the IP header 20 bytes without options.

## ICMP: a note back

ICMP is IP's own language for saying that something went wrong, or for asking whether somebody is there.

| Type | Meaning | You saw it |
|---|---|---|
| echo, echo reply | "are you there?", "yes" | `PING` |
| destination unreachable | no such port, no way, not allowed | "nobody listens at that port" |
| time exceeded | the time to live ran out | `TRACERT` |

**A note about a note is never sent.** An ICMP error never gets an ICMP error back, or two computers could answer each other for ever.

> **Notes.** The same rule as the empty datagram of week 2. From the spec: the sender gets ICMP 3/13 when a router refuses ("not allowed"), 3/4 when the datagram is too long. A student who wants the list must read [13-internet.md](../../../spec/13-internet.md); do not expect them to learn the numbers.

## Names

- A name **without a point** (ANNA) is a neighbour. The machine asks the whole street: "who is called ANNA?" That is a datagram to port 1, and one more frame pair than a ping by number (week 1).
- A name **with a point** goes to the **name service** (DNS) at 10.18.0.254, the gateway, over UDP port 53. The gateway answers only for names that its list allows; with the gateway off nothing answers.

```text
H:\>nslookup ANNA
ANNA                           10.18.0.1
H:\>nslookup BERT
BERT                           10.18.0.2
H:\>nslookup nobody
nobody: nobody has that name
H:\>nslookup example.org
example.org: no answer
```

> **Notes.** The last two commands fail in different words. `NSLOOKUP nobody` asked the street: the question went out twice, one second apart, and after two seconds the machine gave up (`os/lib/net.c`). `NSLOOKUP example.org` asked the gateway, which is off: there the retry rule of the book holds (again after 1 second, then after 2 more, giving up after 4 more). Ask the class what "no answer" can and cannot tell the user.

## Why a name costs a question

Every ANNA must be turned into a number before anything else can happen. So the name service sits **below** every other program:

1. The program asks `inet_resolve("ANNA", ip)`.
2. The kernel sends one datagram to port 1 of the street: "who is ANNA?"
3. The station called ANNA answers with its name; the kernel knows the address now (10.18.0.n).
4. Only now the real datagram goes out.

If the name is wrong, step 3 never happens: the kernel asks a second time after one second and gives up after two.

> **Notes.** This is the experiment of week 1 (`PING ANNA 1` cost two frame pairs) seen from the program. The shape of the protocol (ask, answer, remember) is the same as in real DNS; here the street is small enough to ask everybody.

## Binary and ternary

| | Binary computers | This machine |
|---|---|---|
| UDP/ICMP header | the same fields, 16-bit numbers | the same, built from bytes (week 3) |
| Port numbers | up to 65,535 | up to 65,535 in UDP, as the Internet defines them |
| Names | UTF-8 or ASCII bytes | one byte per tryte inside the machine, packed on the wire |

> **Compare with binary.** For a protocol that is made of bytes and numbers, the ternary computer has nothing to add and a little to lose: the UDP and ICMP code is the same in every language, and the machine pays the packing of week 3 for every datagram. The only gain here is not a speed but a view: because the machine is simple enough to read, a student can see the whole UDP receive path in one file and find where the check sum is tested.

> **Notes.** Where is that file? `os/kernel/inet.c` ("takes the frames of port 4, checks IP, answers ICMP echo, and gives UDP, TCP and ICMP errors to the handle that has the port", [13-internet.md](../../../spec/13-internet.md#part-a-the-machine)). A student can open it; the course does not require them to.

## Summary

- UDP is a postcard: ports, a length, a check sum, nothing else.
- ICMP carries errors and pings; it never answers itself.
- "Nobody listens" is an answer; "no answer" is only silence. The first is faster and kinder.
- A name without a point costs a question to the street; one with a point needs the gateway.

> **Notes.** Next week: a telephone call on top of postcards.
