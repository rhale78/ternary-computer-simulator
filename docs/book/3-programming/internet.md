# The Internet: addresses, postcards and telephone calls

**Level:** Start (age 8 to 11) for section 1, School to section 5, College to section 7, Advanced after that.
**You need:** [the prompt](../2-using/04-the-prompt.md). For the programs: [Tern C 1](c-1-first-programs.md) and [Tern C 3](c-3-files-and-the-system.md).

The TERN-1 speaks TCP/IP, the language of the Internet, although it counts in trits. This chapter begins with the question what an address is and ends with the question how a computer can tell that the network is full.

Every program here was really run. Most outputs come from one machine that talks with itself, which you can repeat at once. Where two machines were used, the text says so. The sources are in the folder [code/c](code/c/).

## 1. What is an address?

You want to send a letter to a friend. You write the friend's address on it: the town, the street, the number of the house. The people at the post office do not know your friend. They only read the address, and each of them brings the letter a little nearer.

Computers do the same. Each has an **address** of four numbers, with points between them:

```text
C:\>IPCONFIG
NET
  Address        10.18.0.1
  Mask           255.255.255.0
  Gateway        10.18.0.254
  Names          10.18.0.254
  Station        1, without a name
  Largest        576 bytes in one datagram

LOOPBACK
  Address        127.0.0.1
  Mask           255.0.0.0
  Largest        576 bytes in one datagram
```

- `10.18.0` is the street. All TERN-1 on your network live in it.
- The last number is the house. Station 1 lives in house 1, station 5 in house 5.
- The **gateway** is the post office at the end of the street. Every letter for another street goes there.
- With a serial cable between two computers, `IPCONFIG /SERIAL ON` on both of them builds a tiny street with two houses: `10.18.1.1` for the one who was first, `10.18.1.2` for the other. Everything in this chapter works there, except the post office: nothing goes on from there to the gateway.
- One house can stand in both streets. If its owner types `IPCONFIG /ROUTE ON`, it carries letters from one to the other, as a **router** does. Section 4 shows it.
- `127.0.0.1` is always **you**. A letter to yourself never leaves the house. So you can try everything in this chapter with one computer and no cable.

Is somebody at home? `PING` rings the bell and measures how long it takes until somebody answers. Here station 1 asks station 2:

```text
C:\>PING 10.18.0.2 2
10.18.0.2 answers: 32 bytes there and back in 12 ms, time to live 64
10.18.0.2 answers: 32 bytes there and back in 11 ms, time to live 64
2 sent, 2 answered
```

A thousand milliseconds (ms) are one second. Say "one": in that time the letter could have gone there and back about eighty times.

## 2. Names

Nobody likes to remember numbers. So computers have names as well, and somebody has to know which address belongs to a name:

- A name **without a point**, such as `ANNA`, is a neighbour. `NET NAME ANNA` gives your computer a name. Who looks for it asks the whole street: "who is called ANNA?"
- A name **with a point**, such as `example.org`, is a name of the Internet. The machine asks the gateway, and the gateway asks the **name service** (DNS), the telephone book of the Internet.

`NSLOOKUP` shows the address of a name. A program does it with `inet_resolve`:

```c
#include <stdio.h>
#include <inet.h>

int main(int argc, char **argv)
{
    char ip[4];
    char text[16];
    inet_own(ip);
    printf("I am %s\n", inet_text(ip, text));
    for (int i = 1; i < argc; i++) {
        int error = inet_resolve(argv[i], ip);
        if (error) {
            printf("%s: %s\n", argv[i], inet_error(error));
        } else {
            printf("%s is %s, the bytes %d %d %d %d\n", argv[i], inet_text(ip, text), ip[0], ip[1], ip[2], ip[3]);
        }
    }
    return 0;
}
```

On a computer without a cable:

```text
H:\>addr1 localhost 5 10.18.0.254 10.18.0.300 ANNA
I am 127.0.0.1
localhost is 127.0.0.1, the bytes 127 0 0 1
5 is 10.18.0.5, the bytes 10 18 0 5
10.18.0.254 is 10.18.0.254, the bytes 10 18 0 254
10.18.0.300: no cable leads there, or IPCONFIG /SERIAL is not ON at both ends
ANNA: no cable leads there, or IPCONFIG /SERIAL is not ON at both ends
```

An address is four **bytes**, each from 0 to 255, so 300 cannot be part of one. `10.18.0.300` is then taken for a name with points in it, and names need the network.

**The gateway is closed at first.** It is a part of the program on the real computer, and it is off until somebody switches it on there and says which names may be reached. No program inside the TERN-1 can do that.

## 3. Postcards: UDP

A computer runs many programs. A letter for "10.18.0.2" also needs a door: the **port**, a number from 1 to 65,535. A web server waits at port 80, `TELNETD` at 23.

The simplest thing you can send is a **datagram** of UDP. It is like a postcard: it says where it goes and who sent it, it has room for a little text (here 548 bytes), and nobody tells you whether it has arrived.

`HEAR1` waits for postcards. The heart of it:

```c
int handle = udp_open(4000);
...
count = udp_receive(handle, ip, &port, card, INET_BLOCK, -1);
card[count] = 0;
printf("from %s, port %d: %s\n", inet_text(ip, text), port, card);
udp_send(handle, ip, port, "got it", 6);
```

`SAY1` sends one and waits three seconds for the answer. The `&` lets `HEAR1` run in the background, so both print on the same screen:

```text
H:\>hear1 &
[5] started
H:\>say1 localhost 4000 hello
from 127.0.0.1, port 60491: hello
the answer: got it
H:\>say1 localhost 4001 hello
nobody listens at that port
H:\>say1 localhost 4000 stop
from 127.0.0.1, port 54788: stop
the answer: got it
```

Look at two things:

- `SAY1` has a port, too: 60491, then 54788. It did not care which, so it asked for port 0 and got any free one. The answer needs it, as an answer to a letter needs the address of the sender.
- At port 4001 nobody was waiting. The kernel of the other computer sent a note: "no such door". Such notes are a language of their own, **ICMP**. `PING` uses it as well.

Names are looked up with UDP: one card with the question, one with the answer. When no answer comes, the machine asks again after 1 second, then after 2 more, and gives up 4 seconds after that.

## 4. The way there: TRACERT

Between you and a computer far away there are ten or twenty others, and each passes your datagram on. What if two of them send it to each other for ever?

For that reason each datagram has a **time to live**, a number that everybody on the way makes smaller by 1. Who gets 0 throws the datagram away and tells the sender.

`TRACERT` makes a tool of it. It sends a datagram with the time to live 1: the first computer on the way complains, and so we know its address. Then it sends one with 2, then 3, until the goal itself answers. Between two neighbours nobody is on the way (two machines):

```text
C:\>TRACERT 10.18.0.2
The way to 10.18.0.2, at most 30 computers:
 1   13 ms   14 ms   12 ms  10.18.0.2
```

With the gateway switched on, the gateway is line 1, and the real computers of the Internet follow. A `*` stands for a computer that passes datagrams on and does not complain.

You can build a router yourself with three machines: A, a serial cable to B, and B in a network with C. A and B type `IPCONFIG /SERIAL ON`, B also `IPCONFIG /ROUTE ON`. C needs to know the way back: `IPCONFIG /VIA 10.18.0.1`, the address of B. Then on A:

```text
C:\>TRACERT 10.18.0.2
The way to 10.18.0.2, at most 30 computers:
 1   35 ms   35 ms   34 ms  10.18.1.2
 2   43 ms   45 ms   45 ms  10.18.0.2
```

Line 1 is B, which took the 1 away and complained. Try it without `/VIA` on C: the letters arrive, but no answer comes. What a router opens to others is in [network.md](../../hardware/network.md#a-router-between-the-cable-and-the-network). Read it before you leave the switch on.

## 5. Telephone calls: TCP

A postcard can get lost. Two cards can arrive in the wrong order. For a file or a web page that will not do. **TCP** makes a telephone call out of postcards: you call, the other side picks up, both can talk, and in the end both say goodbye. What one side says arrives complete and in order, or both learn that the line is broken.

A server is short. `UPPERD` sends every line back in capital letters:

```c
int listener = tcp_listen(7000);
while (times-- > 0 && tcp_accept(listener, &t, -1) == 1) {
    printf("%s has called from port %d\n", inet_text(t.ip, text), t.port);
    while (tcp_gets(&t, line, 200) == 1 && *line) {
        for (int i = 0; line[i]; i++) {
            line[i] = toupper(line[i]);
        }
        tcp_puts(&t, line);
        tcp_puts(&t, "\r\n");
    }
    tcp_close(&t);
}
```

The client, `UPPER1`, connects with `tcp_connect(&t, ip, 7000, 5000)`, and prints the **state** of the connection now and then:

```text
H:\>upperd 2 &
H:\>upper1 localhost three trits
127.0.0.1 has called from port 54863
ESTABLISHED
three -> THREE
trits -> TRITS
TIME_WAIT
TIME_WAIT
```

When nobody listens, `tcp_connect` says so at once: `nobody listens at that port`.

Three rules for your own programs:

1. **A line ends with `\r\n`** in almost all protocols of the Internet. `tcp_gets` takes both characters away.
2. **One write is not one read.** TCP carries a stream of bytes, not messages. What you write in one piece can arrive in three, and three pieces can arrive as one. Read until you have a whole line, or a number of bytes you know.
3. **Never believe the other side.** It can send a line of a million characters, a length that is wrong, or nothing at all. `tcp_gets` cuts a line that is too long, and `t.patience` says how many milliseconds a read waits.

### A web page by hand

The language of the web, HTTP, is lines of text over TCP. `WEBGET1` sends this and prints what comes:

```c
snprintf(request, 300, "GET %s HTTP/1.0\r\nHost: %s\r\n\r\n", argv[2], argv[1]);
tcp_puts(&t, request);
while ((count = tcp_read(&t, part, 500)) > 0) {
    printf("%.*s", count, part);
}
```

`HTTPD` is the server that comes with TernDOS. It shows one folder:

```text
H:\>httpd h:\web &
http://127.0.0.1/ shows H:\web. Everybody on the network can read what is in it.
Ctrl+C ends it.
H:\>webget1 localhost /
HTTP/1.0 200 OK
Server: TernDOS
Connection: close
Content-Type: text/html; charset=utf-8
Content-Length: 59

<h1>Hello</h1>
<p>This page comes from a ternary computer.
H:\>webget1 localhost /../secret.txt
HTTP/1.0 404 Not Found
...
```

(`HTTPD` also writes one line on the screen for each request, such as `127.0.0.1  200  GET / HTTP/1.0`; those lines are left out here.)

The last request tried to climb out of the folder with `..`. Each server has to think of that. The function that decides is `path_inside` in `os/lib/path.c`. It does not look for bad names. It lists what a good one is and refuses all others, because a list of bad things is never complete.

**A page that is made when somebody asks.** With `/P`, `HTTPD` also runs programs. `http://127.0.0.1/program/clock?ahead=6` starts `C:\WEB\PROGRAM\CLOCK.EXE` with two arguments, `GET` and `ahead=6`, and what the program writes is the page. The sample `WEBCLOCK.TCT` is such a program; its first lines tell what to type. Three rules keep this safe:

1. Only files that lie in `PROGRAM` itself can be started, by their name. No command line is put together from the address, so there is nothing a visitor could add to it.
2. A program has 10 seconds and 59,049 characters. After that `HTTPD` ends it and says so.
3. What a visitor has typed goes through `html()` before it is written into the page. Otherwise a name like `<h1>` would become part of the page. Try it: leave `html()` out and see.

**Who can come in?** `HTTPD` and `FTPD` show one folder to everybody on the network. `TELNETD` gives everybody a prompt, and with it the whole computer. None of the three asks for a password. Telnet and FTP carry everything readably, so whoever sits on the way can read along. They come from a time when everybody on the network knew each other. Start them when you need them, and end them with Ctrl+C. Do not use them with a password that matters.

## 6. Inside a datagram

**Boxes in boxes.** A web page travels in TCP segments, each in an IP datagram, each in a frame of the TERN-1:

| Layer | Adds | Bytes | Who does it |
|---|---|---|---|
| your program | the text | up to 536 | `WEBGET1` |
| TCP | ports, numbers, window, check sum | 20 | the library, `os/lib/inettcp.c` |
| IP | addresses, time to live, protocol, check sum | 20 | the kernel, `os/kernel/inet.c` |
| frame | stations, port 4, check tryte | 5 trytes | the kernel and the network chip |

536 + 20 + 20 = 576 bytes, which is the size every computer on the Internet has to accept. In the frame 7 bytes go into 4 trytes ([The binary world](binary.md)). So 576 bytes need 331 trytes with their end mark, and 359 have room.

There is no question "who has this address?" on this wire, as Ethernet needs it (ARP). The address says the station.

**The check sum.** The Internet adds all pairs of bytes as numbers from 0 to 65,535. What goes beyond is carried round to the front and added again. The check sum is what is missing to 65,535. `SUM16` does it by hand for the header of a datagram from 10.18.0.1 to 10.18.0.2:

```text
H:\>sum16
sum 55645, carried round 55645, check sum 9890 = bytes 38 162
whoever gets it adds everything: 65535, carried round 65535
```

Whoever gets the datagram adds everything, check sum included. If the result is not 65,535, something was changed on the way.

This sum is easy to calculate and not very sharp. If two pairs of bytes change places, it stays the same. It protects against accidents and not against people: whoever changes a datagram on purpose corrects the sum as well.

**32 bits in 18 trits.** TCP counts bytes with numbers from 0 to 4,294,967,295. A word of the TERN-1 ends at 193,710,244. The library keeps the first number of each side as two halves and counts everything else from there, with ordinary small numbers. After 50 million bytes it moves the starting point. The other side never notices.

## 7. The state machine of TCP

A connection is in one of eleven states ([RFC 793](https://www.rfc-editor.org/rfc/rfc793)). A segment can carry these flags: **SYN** (I begin, and this is my first number), **ACK** (I have everything before this number), **FIN** (I have nothing more to say), **RST** (there is no such connection).

**Beginning.** Three segments, the three-way handshake. The numbers here count from the first number of each side:

| Client | Segment | Server |
|---|---|---|
| CLOSED → SYN_SENT | SYN, number 0 → | LISTEN → SYN_RECEIVED |
| SYN_SENT → ESTABLISHED | ← SYN, number 0, ACK 1 | |
| | ACK 1 → | SYN_RECEIVED → ESTABLISHED |

Why three? Each side has to tell its first number **and** learn that the other one has got it. Two of the four messages fit into one segment.

The first number is not 0 in truth but drawn at random. Who can guess it can send segments into a connection he does not see. Here it comes from a SHA-256 of a secret, the addresses, the ports and the time.

**Ending.** Each direction ends for itself:

| Who ends first | Segment | The other side |
|---|---|---|
| ESTABLISHED → FIN_WAIT_1 | FIN → | ESTABLISHED → CLOSE_WAIT |
| FIN_WAIT_1 → FIN_WAIT_2 | ← ACK | may still send |
| FIN_WAIT_2 → TIME_WAIT | ← FIN | CLOSE_WAIT → LAST_ACK |
| | ACK → | LAST_ACK → CLOSED |

If both send their FIN at the same moment, both go from FIN_WAIT_1 to CLOSING and then to TIME_WAIT. That happened in the run of `UPPERD` above. `NETSTAT`, typed right after it, shows both ends of the connection:

```text
Kind   Port  Other side             State     Waiting  Program
TCP    7000  anybody                LISTEN          0      5 UPPERD
TCP   54863  127.0.0.1:7000         TIME_WAIT       0      - has ended
TCP    7000  127.0.0.1:54863        TIME_WAIT       0      - has ended
```

**Why TIME_WAIT?** The last ACK can get lost. Then the other side sends its FIN again, and somebody must be there to confirm it. Also, late segments of the old connection must not be taken for segments of a new one with the same ports. RFC 793 says four minutes; many systems wait one or two. Here it is 30 seconds. The program has ended long before that, so the kernel keeps this rest of the connection.

**A mistake to learn from.** The kernel draws the port of a client at random. In a test with 5,000 connections one after the other, 3 hung for 20 seconds and failed. The client had drawn a port again for which the server was still in TIME_WAIT. The new SYN has a random first number, and half of the time it looks older than the last connection, so the server takes it for a late one. Now the kernel does not give out the last 54 ports again, and the same test has no failure. A mistake that happens once in 1,700 times is still a mistake: when a test fails only now and then, look for the reason and do not just run it again.

**When a program crashes** it cannot say goodbye. The kernel sends a reset for it, and the other side gets `the other side has broken off`.

## 8. Losing nothing

The network may lose, double, delay and damage. TCP makes a reliable stream of it with three means.

**Confirm and repeat.** The receiver confirms with the number of the next byte it needs. What is not confirmed in time is sent again. But what is "in time"? Too early, and everything goes twice. Too late, and the line stands still. The library measures the round trip and smooths it, and the time it waits is

> smoothed round trip + 4 × usual difference from it

([RFC 6298](https://www.rfc-editor.org/rfc/rfc6298)), here at least 300 ms. Each time in a row that nothing comes, it waits twice as long. A segment that was sent twice is not measured: nobody knows which of the two the ACK is for (Karn's rule).

**The window.** The receiver says in each segment how much room it has, here at most 4,288 bytes, which is 8 segments. The sender may have only so much on its way. A fast sender cannot overrun a slow reader. If the window is closed, the sender asks with one byte now and then, because the message "there is room again" could be the one that gets lost.

**Pieces that come too early** are kept, in up to four places. Each one is answered at once with an ACK for what is missing. Three such equal ACKs tell the sender that a segment is lost although later ones arrive, and it repeats it without waiting for the clock.

## 9. How full is the network?

The window of the receiver says nothing about the wires between. In October 1986 the Internet collapsed for the first time: a line of 32,000 bits a second between two buildings in Berkeley carried only 40. Everybody repeated what was lost, and the repetitions filled the lines. Van Jacobson's cure of 1988 is in every TCP today: a second window, **congestion**, that the sender keeps for itself.

- **Slow start:** begin with a few segments. For each segment that is confirmed, one more may be on its way. So the window doubles every round trip.
- **Congestion avoidance:** above a threshold it grows by about one segment each round trip.
- **A loss means: too much.** Three equal ACKs: the threshold becomes half of what is on its way, and the window goes back to it. The clock has run out: the window becomes one segment, and slow start begins again.

`WATCH1` sends 40 pieces of 1,000 bytes to `SINK` and prints what TCP knows. Two machines, a good wire:

```text
a struct tcp has 9248 trytes
  piece  congestion  window  on its way  round trip  segments  repeated
      1        2145    4288        1000       45 ms         4         0
      2        2145    4288        2000       45 ms         6         0
      3        2681    3752        2464       46 ms         8         0
      4        4681    3288        1464       46 ms        10         0
      5        4681    3288        2464       46 ms        12         0
      6        7145    3824        1000       50 ms        14         0
     10        9681    3288        2464       54 ms        22         0
     20       18217    3824        2000       64 ms        43         0
     30       27217    3824        3000       71 ms        63         0
     40       37217    3824        3000       80 ms        83         0
40000 bytes in 1386 ms
```

The same with **one** segment lost, the 20th (from here on only some of the rows are shown):

```text
     10       10681    3288        1464       73 ms        22         0
     20        3139    3824        2000       71 ms        44         1
     30        4560    3288        2464       75 ms        64         1
     40        5629    3824        3000       79 ms        84         1
40000 bytes in 1349 ms
```

One segment was repeated, and it cost 20 ms, because the three equal ACKs came long before the clock. The congestion window falls and then grows slowly, by 107 to 142 bytes for each piece instead of 1,000.

And with **eight in a row** lost:

```text
     20        3080    3824        3000       72 ms        50         8
     40        5697    3824        3000       79 ms        90         8
40000 bytes in 3509 ms
```

Now nothing arrived behind the gap, so there were no equal ACKs. Only the clock could help, and it took two seconds more.

**What limits the speed here?** Not the congestion window, which is far larger than 4,288. At most one window can be on its way in each round trip: 4,288 bytes in 75 ms are about 57,000 bytes a second. Measured were 40,000 bytes in 1.329 s, about 30,000 a second. Part of the difference is that a `tcp_write` of 1,000 bytes makes one full segment and one of 464 bytes.

## 10. Strangers

A program that listens has to survive everything that comes. Some things the kernel and the library do, each with a test (`InetKernelTests`, `TcpAttackTests`, `ServerTests`):

| Attack | Answer |
|---|---|
| a length that is larger than what has arrived | each length is compared with the real one before anything is read |
| an ICMP message about an ICMP message, and so on | no answer is ever sent to an error |
| a false sender, such as 127.0.0.1 from outside | the address must fit the station, or the datagram is dropped |
| a reset with a guessed number, to break a connection of others | only the exact next number counts. Any other number in the window gets an ACK: "is that so?" ([RFC 5961](https://www.rfc-editor.org/rfc/rfc5961)) |
| an ACK for bytes that were never sent | is answered and otherwise ignored |
| an option in the header with the length 0, so that the reader never gets on | ends the reading of options |
| a name in a DNS answer that points at itself | pointers are never followed; the question is known already |
| a flood of datagrams for a program that does not read | at most 9 wait, fewer when room is short |

**What this TCP does not do.** It has no selective ACKs, no window scaling and no time stamps, which fast and long lines need. It does not put fragments together. It delays no ACKs. The congestion window also grows while the window of the receiver is the real limit, which RFC 7661 advises against. And it works only while the program is inside a function of the library: a program that calculates for a minute leaves the other side waiting.

## Exercises

1. Which address has station 13? Which numbers can stand at the end of an address in this street, and which of them are not a computer?
2. `PING 127.0.0.1` works without a cable. Why?
3. Write a program that asks `HEAR1` ten times and counts the answers. What must it do when no answer comes?
4. Change `UPPERD` so that it sends the line back in reverse. Try it with `TELNET localhost 7000`.
5. Two pairs of bytes in a datagram have changed places. Does the check sum of the Internet notice? Would CRC-32?
6. A server closes the connection first, again and again, for many clients. Where do the TIME_WAITs pile up? And where if the client closes first?
7. A round trip takes 200 ms and the window is 4,288 bytes. How long do 1,000,000 bytes take at least?
8. The congestion window is 536 bytes at the start of slow start. After how many round trips without a loss is it above 30,000?

**Answers**

1. 10.18.0.13. 0 to 255 can stand there. Stations are 1 to 13 and the gateway is 254. 255 means everybody, and the rest belongs to nobody.
2. It is the address of the computer itself. The kernel hands the datagram back without giving it to the network chip.
3. Stop waiting after some time (`udp_receive` returns `INET_TIMEOUT`) and ask again or count it as lost. A UDP datagram may get lost without a word.
4. Turn `line` around with two indexes that move towards each other, in place of the loop with `toupper`.
5. No: a sum does not depend on the order. CRC-32 does notice.
6. At the side that sends the first FIN: at the server in the first case. That is why busy servers like it when the client closes first.
7. 1,000,000 / 4,288 = 233.2, so 234 round trips of 0.2 s: about 47 seconds. Fast long lines need larger windows.
8. 536 × 2⁶ = 34,304: after 6.

## Where to go on

- The functions: [`inet.h` in the library reference](../../os/c-library.md#ineth); the system calls: [TCP/IP](../../os/system-calls.md#tcpip).
- The kernel's part: [kernel.md](../../os/kernel.md#tcpip-in-the-kernel). The contract with the gateway: [13-internet.md](../../spec/13-internet.md).
- The frames below: [network.md](../../hardware/network.md), which also shows another way to build a reliable stream.
- To read next: the RFCs named here. They are free, and RFC 793 is surprisingly readable.
