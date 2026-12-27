# Week 6: Sockets, a server of your own

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Anyone can type `HTTPD`. What does it take to write a server, with its own words, that does not fall over when somebody sends it rubbish?

> **Notes.** Reading: [The Internet](../../../book/3-programming/internet.md), section 5 ("Three rules for your own programs") and 10; `os/lib/inet.h`. Lab: [Lab 6](../labs/06-a-server-of-your-own.md). The program of the week is `store.c`. The labs add a command and break the server on purpose.

## Try it first

Read the server's main loop. What is the order of the calls, and which one waits?

```c
int listener = tcp_listen(7000);
while (customers-- > 0 && tcp_accept(listener, &t, -1) == 1) {
    printf("%s has called from port %d\n", inet_text(t.ip, text), t.port);
    serve(&t);
    tcp_close(&t);
}
```

> **Notes.** `tcp_listen` opens the door; `tcp_accept(..., -1)` waits for ever for the next caller; `serve` talks until the caller says `QUIT` or goes away; `tcp_close` ends in order. One customer at a time: another caller waits at the door.

## The calls

| Call | Does |
|---|---|
| `tcp_listen(port)` | opens a door: a handle or an error |
| `tcp_accept(listener, &t, ms)` | waits for a caller: 1 and `t` is connected, 0 when time ran out |
| `tcp_connect(&t, ip, port, ms)` | calls a server: 0 or an error |
| `tcp_gets(&t, line, size)` | a line without its `\r\n`: 1, or 0 when there is none |
| `tcp_read`, `tcp_write` | bytes; a read waits for at least one |
| `tcp_close`, `tcp_abort` | end in order / break off |

Errors are negative numbers; `inet_error(n)` turns one into words.

> **Notes.** From the comments in `os/lib/inet.h`. The students will not have `inet.h` open in the browser; the lab sheet repeats the names it needs. Note the name of the library "sockets" is the usual name for this kind of interface; TernDOS's names are its own (`tcp_*`, `udp_*`), not the Berkeley `socket`, `bind`, `listen`, `accept`.

## Our protocol

One line is one command; every answer is one line (except `LIST`, which ends with a point):

| Line | Answer |
|---|---|
| `SET name word` | `OK` or `ERROR no room` |
| `GET name` | the word, or `NONE` |
| `LIST` | the names, then `.` |
| `QUIT` | `BYE` and the call ends |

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
```

> **Notes.** The same transcript as last week; this week we read the server, not the client. Ask: what does the client do if a word contains a space? (The server cuts at the first space only: `SET a b c` stores "b c". Check this in lab 6.) The `+` in `SET+color+blue` is only the client's way of putting blanks into one command-line argument.

## Never believe the other side

| What the other side may do | What `STORE` does |
|---|---|
| send a line without a command | `ERROR what?` |
| send a name of 40 letters | `ERROR no room` (the name is at most 11) |
| send a word of 100 letters | `ERROR no room` (at most 39) |
| send a line that is too long | `tcp_gets` cuts it at the size we give |
| say nothing | the server waits 60 seconds or more, and nobody else is served meanwhile |
| disappear | `tcp_gets` returns 0 |

Every number that comes from outside is checked against what you reserved **before** you copy.

One silent customer, and a second one that wants to talk, measured:

```text
H:\>silent hold 10.18.0.1 12 &
H:\>silent probe 10.18.0.1
held the call for 12100 ms
greeting after 12104 ms: STORE ready
```

> **Notes.** The second customer waited as long as the first one was silent (12 seconds here; `SILENT` holds the call for as long as it is told). The library's `tcp_gets` waits for 60 seconds by default (`PATIENCE` in `os/lib/inettcp.c`; a program may change `t.patience`), so a silent customer holds up `STORE` for a minute. `tcp_close` then waits as long again for that customer to confirm the end, so a program that stays silent and serves its connection no longer can hold `STORE` for up to two minutes. This is a **fault of `STORE` left in on purpose**: a server for one customer at a time is open to a very cheap attack. The students look for the fix in lab 6: a shorter patience, or serving several. The checks `strlen(rest) > 11` and `> 39` can be tested on the machine; so can the bad commands.

## One write is not one read, again

Week 5 showed that three writes can be one read. So never write `tcp_read` once and hope for a whole command:

- **Lines:** read until `\n`. `tcp_gets` does it.
- **Length first:** send the number of bytes, then the bytes, as in a file transfer.
- **Fixed size:** every message has the same length.

HTTP (week 7) uses lines for the head and a length (`Content-Length`) for the body: both in one protocol.

> **Notes.** The three ways are the usual ones; the machine's own programs use the first two: `FTP` and `HTTP` use lines and `Content-Length`; the stream of the library (`net.h`) uses numbered blocks.

## Several at once

A server for one customer is simple. Two ways to serve more:

| Way | How | Cost |
|---|---|---|
| a child per customer | start a program or thread for each caller | memory of a process: about 12,000 trytes for a small one, a table of 27 processes |
| watch many | `tcp_wait` on each, serve the one that has something | one loop, more code |

On TernDOS the process table holds 27 processes ([week 2 of the OS course](../../operating-systems/slides/02-processes.md)). A server that starts one process for each caller is **full** after about two dozen callers.

> **Notes.** The size 12,000 trytes is from the `ps` listing of the machine (the size column of `PS` for a small program; for example 12,355 for `PS` itself). The link to the OS course names a slide that exists in this repository (checked by the link test). A real server limits how many callers it takes at once; so does this one, with `customers`.

## Binary and ternary

| | Binary computers | This machine |
|---|---|---|
| Names for things | `socket`, `bind`, `listen`, `accept` (Berkeley) | `tcp_listen`, `tcp_accept`, `tcp_connect` |
| Text on the wire | bytes, usually ASCII or UTF-8 | one byte in each tryte inside; packed 7 in 4 on the wire |
| Integers | `htons`, `htonl` for the byte order | not needed: a number is a number |

> **Compare with binary.** A good point for the ternary machine: **there is no `htons`**. In a binary program every number that goes into a protocol must be turned into network order, and every number that comes out must be turned back: a famous source of bugs. A tryte has no byte order, so a program that sends a number as a number cannot get this wrong. The Internet formats still fix a byte order, so `inet_*` does the work once, in the library, not in your program.

> **Notes.** This is a real advantage, but a small one: it holds only for programs on this machine that talk to each other. Where they talk to the world the library has to do what `htons` does. Be careful not to claim more.

## Summary

- A server is: listen, accept, loop over lines, close.
- Check every length and every number from outside before you use it.
- A read is not a write. Use lines, a length, or a fixed size.
- One silent customer can stop a server that serves one at a time.

> **Notes.** Next week: the biggest protocol made of lines, HTTP.
