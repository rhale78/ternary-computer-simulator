# Week 8: Clear text and strangers

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Everything we have sent so far could be read by a person with a wire clip. What can somebody do when they sit on your network, and what can a program do that you started yourself?

> **Notes.** Reading: [The Internet](../../../book/3-programming/internet.md), section 10 ("Strangers"); [network.md, "What a share gives away" and "What a router exposes"](../../../hardware/network.md#the-programs). Lab: [Lab 8](../labs/08-clear-text-and-strangers.md). This course does not teach encryption: the public version has no secure protocols, and the machine's `TELNETD` and `FTPD` have no password. The right answer to "how would you secure this?" is a discussion, not a program.

## Try it first

`FTPD` is a server for one folder. We call it as a user, with a user name and a password. What does it say about the password?

```text
H:\>tcpcall 10.18.0.1 21 USER+ann PASS+secret1234 PWD LIST QUIT
[ESTABLISHED]
< 220 TernDOS shows a directory for reading
> USER ann
< 331 Any password will do. It travels readable, so send none that matters
> PASS secret1234
< 230 Come in
> PWD
< 257 "/"
> LIST
< 425 Use PASV first
> QUIT
< 221 Goodbye
[CLOSED]
```

> **Notes.** `331 Any password will do. It travels readable, so send none that matters`. The server **tells the user** that nothing is checked. It is a teaching server; the honest design says so before it takes the password. (`425` is the answer to `LIST`: FTP sends lists over a second connection, which `TCPCALL` does not open.)

## What is on the wire

On this network everything is clear text:

| Program | What anybody on the wire can read |
|---|---|
| `FTPD` | the user, the password, every file name and every file |
| `HTTPD` | the path asked for and the page that comes back |
| `TELNETD` | every key that is typed, and the screen that comes back |
| `NET CHAT` | every message |
| `NET SHARE` | the list of files and the files |

On a real network the "anybody" is whoever has a cable clip, a switch with a mirror port, or a program on one of the computers. Here the wire is a program, and the page of TernarySim counts the frames: **Settings**, **Network**, the line "… frames sent, … received".

> **Notes.** The table lists what is in the docs: [13-internet.md](../../../spec/13-internet.md) says "No secrets. Whoever holds the other end of the cable can say anything, as on the network" and the guide says of `TELNETD`: "gives everybody a prompt, and with it the whole computer. None of the three asks for a password". The page shows counts, not contents. To see a frame itself, stop in the circuit view of U16 when `RX_ON` is +: exercise 1 of [network.md](../../../hardware/network.md#exercises). The labs use only counters and what programs receive.

## A prompt without a password

`TELNETD` gives a prompt. Three words from station 2, and the other computer does what they say:

```text
H:\>tcpcall 10.18.0.1 23 ver ver ver ver
[ESTABLISHED]
< TernDOS. You type at another computer now, and what you do happens there.
> ver
< EXIT ends it.
> ver
< H:\>TernDOS 1.0 on a TERN-1: T18 processor, 18-trit words, balanced ternary
> ver
< H:\>TernDOS 1.0 on a TERN-1: T18 processor, 18-trit words, balanced ternary
> ver
< H:\>TernDOS 1.0 on a TERN-1: T18 processor, 18-trit words, balanced ternary
[CLOSED]
```

The greeting says: "You type at another computer now, and what you do happens there." The command `ver` ran on station 1 and station 1's answer comes back. No question about who you are.

> **Notes.** The first answer to `ver` is the second line of the greeting (`EXIT ends it.`): the replies come one line late in this transcript, because the client reads one line per command. The command did run: the other answers show the version line of station 1, and the last one is still on its way when the call ends. Another run may cut differently. Do not clean this up for the students; it is a nice example of "one write is not one read" from week 5.

## Everybody can read what is sent to everybody

Week 2: station 0 means everybody. Any program that opens the port reads it:

```text
H:\>dgsay 0 100 hi-all
answer from station 1, port 100, 6 trytes: HI-ALL
```

`NET CHAT` works so. One message, one datagram for everybody, nobody confirms it. Anybody who types `NET CHAT` reads all of it. There is no "private" here: an address on this network is a **delivery address**, not a secret.

> **Notes.** This is the same output as week 2. The idea: **clear text plus broadcast is publication**.

## What a server must not give away

| Rule | Where |
|---|---|
| a share shows only its folder and what is below | `path_inside`, week 7 |
| without `/W` nothing can be written | `NET SHARE`, `FTPD`, `HTTPD` |
| hidden files and folders are answered as if they were not there | `path_hidden`, the same for all three servers |
| one client at a time | the others wait at the door |
| a router passes a datagram from the cable only to stations that asked for it (`/VIA`) | `IPCONFIG /ROUTE` |
| nothing goes to the real Internet while the gateway is off | the gateway page |

> **Notes.** From [network.md](../../../hardware/network.md). The router row is a warning in the docs: "Whoever holds the other end of the cable reaches every server on every station that has typed `/VIA`". The last row is why this course can be taught in a school that blocks the Internet: the simulated network ends at the computer.

## What would you change?

Take `HTTPD`, `FTPD`, `TELNETD`. Say for each:

1. What could be done with the real Internet's tools to protect the content (encrypt)?
2. What could be done without them (a password, a list of allowed stations, a short time window)?
3. What does each cost?

There is no right answer at the end of the course, only reasons.

> **Notes.** The public copy of TernarySim has no encryption; do not go beyond naming the idea. A list of allowed stations is possible with what exists (`NET SHARE` without `/W`, a closed folder); a password in clear text protects against a stranger on the same computer, not against a person on the wire. Let the students say that.

## Binary and ternary

| | Binary computers | This machine |
|---|---|---|
| Clear text | the same dangers | the same dangers |
| Encryption | runs fast with special instructions in many processors | not part of this course; the public TernarySim has none |
| Strange numbers | a wrong length field can overflow a buffer | a wrong length field can overflow a buffer |

> **Compare with binary.** Nothing in this week depends on the number system. A ternary computer is not more secure or less secure, and a password sent in clear text is read as easily on a ternary wire. If a student argues that "ternary is harder to attack because nobody has the tools", the answer is: tools can be written in a week, and this course wrote them. Security through strangeness is not security.

> **Notes.** The last sentence is an opinion, but a safe one; the facts under it are the documents of the course. Close the course with the table of weeks 1 to 8 and ask which layer of each could have prevented the worst of this lesson.

## Summary

- On a shared wire, clear text is public. Everything in this course was clear text.
- A server that says "any password will do" is honest; many do not say it.
- Check paths, lengths and numbers from outside, always.
- Broadcast plus clear text is publication.

> **Notes.** The course is done. Quiz 4 is this week; the project is due. The final exam is next week.
