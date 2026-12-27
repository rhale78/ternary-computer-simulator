# Networking on the TERN-1

**Level:** College.
**Time:** 8 weeks, one lesson of 90 minutes and one lab of 90 to 120 minutes each week

A first course on how computers talk to each other, with two simulated machines on one wire. You start at the frame that the network chip puts on the wire, and go up: datagrams, IP, UDP and ICMP, TCP, your own server, HTTP, and at the end what a stranger on the wire can read. Everything runs between two copies of TernarySim on one real computer. Nothing needs the real Internet, and the internet gateway stays off. Every number and every listing in the slides was printed by the machines.

> **For teachers.** Everything you need is in this folder. Answer keys are not in the public repository: see the table of courses for how teachers get them. The programs are in [code](code/). Most outputs of the course come from **two** copies of TernarySim (see "What to install").

## For whom

- computer science and engineering students in a first course on networks
- programmers who have used sockets and want to see every layer, small enough to read

## Prerequisites

- the [assembly course](../assembly/README.md) is not needed, but a first look at C is: the labs read and change small C programs (Tern C). Week 1 of the [compilers course](../compilers/README.md) is not needed
- the prompt of TernDOS: [the prompt](../../book/2-using/04-the-prompt.md)
- a computer that can run two copies of TernarySim at once, each with its own browser tab

## What you will be able to do (tested by the quizzes, the exam and the project)

1. describe a frame and say what the chip checks, and what a datagram, a port and a station are
2. show that a datagram can be lost without the sender knowing, and count where
3. read an IP address, a mask and a gateway, and compute the header check sum by hand and in a program
4. say what UDP, ICMP and a name service add, and tell "nobody listens" from silence
5. explain the handshake, the states and the flow control of TCP, and show that a read is not a write
6. write a server and a client with lines as messages, with every input checked and a limit on waiting
7. send an HTTP request by hand, read the answer, and say why a server must refuse paths that leave its folder
8. say what is readable on a shared wire, and what can and cannot be done about it without encryption
9. say where a ternary machine pays a price for the Internet, and where it does not

## Calendar

| Week | Topic | Slides | Lab |
|---|---|---|---|
| 1 | Two computers and a wire | [1](slides/01-two-computers-and-a-wire.md) | [1](labs/01-two-computers-and-a-wire.md) |
| 2 | Frames and datagrams | [2](slides/02-frames-and-datagrams.md) | [2](labs/02-frames-and-datagrams.md), quiz 1 |
| 3 | Addresses and IP | [3](slides/03-addresses-and-ip.md) | [3](labs/03-addresses-and-ip.md) |
| 4 | UDP, ICMP and names | [4](slides/04-udp-icmp-and-names.md) | [4](labs/04-udp-icmp-and-names.md), quiz 2 |
| 5 | TCP, a telephone call | [5](slides/05-tcp-a-call.md) | [5](labs/05-tcp-a-call.md), project starts |
| 6 | Sockets, a server of your own | [6](slides/06-sockets-a-server-of-your-own.md) | [6](labs/06-a-server-of-your-own.md), quiz 3 |
| 7 | HTTP, the web by hand | [7](slides/07-http-the-web-by-hand.md) | [7](labs/07-http-the-web-by-hand.md) |
| 8 | Clear text and strangers | [8](slides/08-clear-text-and-strangers.md) | [8](labs/08-clear-text-and-strangers.md), quiz 4, project due |

The [week plan](week-plan.md) says what to read. The quizzes are [1](quizzes/quiz-1.md), [2](quizzes/quiz-2.md), [3](quizzes/quiz-3.md) and [4](quizzes/quiz-4.md). The [final exam](exams/final-exam.md) is in the week after week 8. The [project](project/project.md) has its own [rubric](project/rubric.md).

## Grading (a proposal, change it as you like)

| Part | Share |
|---|---|
| four quizzes | 15 % |
| labs (done or not done) | 25 % |
| project | 30 % |
| final exam | 30 % |

## What to install

1. The usual start of TernarySim ([the guide](../../guide/start.md)) for the first copy.
2. A **second copy on another port with its own data folder**: the server options `--port` and `--data` ([the server page](../../simulator/server.md)). One data folder cannot be used by two copies.
3. In the first copy, **Settings, Network, Be the switch**; in the second, **Plug in** with the port of the first ([Tools: Network](../../guide/tools.md#network)). Lab 1 walks through it.
4. Put the programs of [code](code/) into the shared folder of each copy (drive `H:`) and compile them there with `cc name.c`.

Leave the [internet gateway](../../guide/internet.md) off. A school that wants to be sure starts TernarySim with the lock option the guide describes.

## What this course does not teach

- **Encryption.** The public version has none; week 8 says what clear text gives away and stops there.
- **The real Internet.** Nothing here reaches it. Names with a point (`example.org`) get no answer with the gateway off, and the course says so.
- **Routers and routing tables.** A router needs three computers; week 3 shows the picture and [the network page](../../hardware/network.md#a-router-between-the-cable-and-the-network) has the rules.
- **Wireless, Ethernet, BGP, IPv6.** Not in this machine.
- **Exact times.** Pings take a few milliseconds (2 to 11 were seen) because the two copies hand frames over between slices of machine time, not because of the wire.
- **A third computer.** The labs use two. A third one hears what is sent to everybody and answers name questions, so some frame counts grow.

## Tried and not tried

Tried: every program of [code](code/) was compiled and run, and the commands of the labs were typed, on two machines; the changes that the labs ask for (`DEL`, patience, capitals, status line) were written and run. With a third machine: the broadcast, the name question and the router of week 3.

Not tried: the internet gateway and anything on the real Internet; the gate and transistor engines; the themes of the project; the frame inside the circuit view of U16; a class of students.

## Binary and ternary, side by side

| Part | Same as binary | Different here | Better or worse |
|---|---|---|---|
| frame and check | station address, a check, a queue | a tryte of 9 trits, one trit a cycle; the check is nine flip-flops, modulo 3 | no gain; the wire is a simulation |
| addresses | 10.x.x.x, mask, gateway | no ARP: the address says the station | one layer less, but only because the network is small |
| IP header and sums | all the fields | bytes must be cut out of trytes; `&` and `>>` do not work on bits | **worse**: the Internet is made of bytes, packing costs cycles |
| TCP | handshake, windows, states | 32-bit sequence numbers do not fit an 18-trit word | **worse**: extra work for no gain |
| numbers in protocols | `htons` and `htonl` | not needed between TERN-1 programs | **better**, for a small part |
| security | clear text is public | nothing differs | no difference |

## How it fits other curricula

The order follows the usual first course on networks: link, network, transport, application, then security. A shorter course can take weeks 1 to 5 and the project; week 8 can be given as a discussion without the lab.

## Licence

The programs are MIT, the texts CC BY-SA 4.0. Use and change them for your teaching, and keep the name of the licence.
