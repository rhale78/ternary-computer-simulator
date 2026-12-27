# The serial port (U15) and the cable

The TERN-1 can talk to another computer over a serial port. Inside the machine a tryte moves on nine wires at once. Over a distance wires cost money, so the serial port sends the nine trits one after another over a single wire, and a second wire brings the answer. This page describes the chip (U15), the line code it puts on the wire, its five registers, its timing and its errors. It then shows how the simulator joins two running copies of TernarySim with a cable, and describes `LINK`, the TernDOS program that uses the port.

Every statement comes from the source: `src/TernarySim.Machine/Devices/SerialPort.cs` and `SerialCable.cs` (the device the fast engine runs), `src/TernarySim.Hardware/Board/SerialChip.cs` (the circuit), `src/TernarySim.Server/Link/` and `web/src/link/` (the cable between two copies) and `os/bin/link/` (`LINK`). Numbers marked "measured" were printed by a program running on the machine. The older specification is in `docs/spec/02-machine.md` (k=10), `05-circuits.md` and `06-web.md`; where this page differs from it, the page says so.

## Summary

| | |
|---|---|
| Chip | U15, port base 90, five registers |
| Wires | TX out, RX in, and SENSE (what is plugged in). Three levels each: -, 0, + |
| Character | 12 trit times: start, nine data trits, check trit, stop |
| Trit time | RATE clock cycles, 81 after reset |
| Speed | 5 MHz / 81 = about 61,700 trits a second, 5,144 trytes a second |
| Queue | 3 received trytes, one holding register for sending |
| Interrupt | line 5, only if switched on |
| Socket | J9, the only part of the chip that is not made of gates |

## The line code

The wire has three levels. At rest it is at 0. A character is 12 trit times long:

| Slot | Trit | Value |
|---|---|---|
| 0 | start | always +, the rising edge the receiver looks for |
| 1 to 9 | data | the nine trits of the tryte, lowest first |
| 10 | check | chosen so that the sum of the nine data trits and the check trit is 0 modulo 3 |
| 11 | stop | always 0, so the wire is at rest again |

Between two characters the wire may rest for any time, or the next character may follow at once. The code in `SerialCable.Frame` builds the twelve trits as one number: `1 + 3 · data + 59049 · check`.

### One character, drawn

The tryte 5 is `1TT` in balanced ternary (9 - 3 - 1). Its trits, lowest first, are `T T 1 0 0 0 0 0 0`. The sum of the data trits is -1, so the check trit is +1 (`-1 + 1 = 0`). Each column is one trit time:

```
slot    S   d0  d1  d2  d3  d4  d5  d6  d7  d8  C   stop
trit    +   T   T   +   0   0   0   0   0   0   +   0

  +     ##          ##                          ##
  0                         ##  ##  ##  ##  ##  ##      ##
  -         ##  ##
```

Each `##` marks the level of its column: start on the `+` row, d0 and d1 on the `-` row, d2 on the `+` row, d3 to d8 on the `0` row, the check trit on the `+` row, the stop trit on the `0` row. After 12 trit times the wire is at rest.

As one number, `SerialCable.Frame(5)` is `1 + 15 + 59049 = 59,065`. The wire itself was not captured while the machine ran; the drawing follows from the code.

### What the third level buys

The chip's own description (`SerialChip.cs`, module `SerialPort`) gives the arithmetic. Nine trits have 19,683 values, more than 14 bits (16,384). A binary line that sends 14 bits with a start, a parity and a stop bit takes 17 bit times. This line takes 12 trit times. A line can only change its level so often; within that limit three levels say 1.58 times as much per change as two. The price is distance: with the same voltages at the ends, the middle level leaves half as much room for noise between neighbours.

A cut wire is at 0 for ever, and nobody can take that for a character, because a character begins with +. A wire cannot tell a cut cable from a cable at rest, so a third wire, SENSE, says what is plugged in.

## Registers

The chip answers to ports 90 to 94. In TernDOS C a program reads them with `__in(port)` and writes them with `__out(port, value)`. Since 2026-12-26 the kernel has a driver for the port (`os/kernel/serial.c`): ordinary programs open the device `COM1` ([system-calls.md](../os/system-calls.md#the-serial-port)), and only the driver, DIAG and bare programs touch the ports.

| Port | Name | Read | Write |
|---|---|---|---|
| 90 | DATA | the oldest received tryte, which leaves the queue; 0 when the queue is empty | a tryte for the sender (it goes into the holding register) |
| 91 | STATUS | received trytes waiting (0 to 3) + 9 · sender + 27 · sense | nothing |
| 92 | RATE | clock cycles per trit | the new rate |
| 93 | CONTROL | trit 0 (interrupt) + 3 · trit 1 (loopback) | trit 0 +: interrupt on. Trit 1 +: loopback on. Any other value: off |
| 94 | ERRORS | wrong check trits + 27 · lost trytes; reading sets both to 0 | nothing |

Meaning of the STATUS parts:

| Part | Value | Meaning |
|---|---|---|
| sender | + | the sender is at rest and the holding register is free |
| | 0 | a character is going out, but the holding register is free |
| | - | the holding register is full as well |
| sense | - | nothing in the socket |
| | 0 | a loopback plug |
| | + | a cable to a running computer |

Measured on the machine, with nothing plugged in: STATUS at rest reads -18 (`0 + 9 · 1 + 27 · -1`); RATE reads 81 after reset; after writing 3 to CONTROL (loopback in the chip) CONTROL reads 3. Right after a write to DATA STATUS reads -27 (sender 0, sense -). With a character waiting it reads -17.

A write to DATA while the holding register is full replaces the tryte in it. In a run that wrote 5, 6 and 7 one after another, the second write read back STATUS -36 (the register was full) and the third write replaced the 6; the receiver got 5 and 7 and nothing else.

ERRORS has two counters. Each stops at 13 and starts again from 0 once the register has been read. `LINK` shows them as `errors % 27` damaged and `errors / 27` lost. The values are balanced, so a count up to 13 fits in its place.

## Parts of the chip

```mermaid
flowchart LR
    CPU[processor ports 90 to 94] --> A[access: decodes the register]
    A --> S[settings: RATE, interrupt, loopback]
    A --> TX[sender: holding register, shift register]
    TX -->|LINE| L{loopback?}
    L -- off --> J9[J9 socket: TX]
    L -- on --> RX
    J9 --> RX[receiver: sync, middle sampling, check sum]
    RX --> Q[queue of 3 trytes]
    Q --> A
    RX -->|bad check| E1[wrong-check counter]
    Q -->|full| E2[lost counter]
    S -->|RATE| TX
    S -->|RATE| RX
    Q -->|any, if interrupt on| IRQ[line 5]
```

The module `SerialPort` in `SerialChip.cs` contains these parts. The names in the table are the ones in the source.

| Part | Source function | What it does |
|---|---|---|
| access | `CreateAccess` | The two lowest address trits name the register (0 DATA, 1 STATUS, 2 RATE, 3 CONTROL, 4 ERRORS). Two reads change something, DATA and ERRORS, so they take effect only in the cycle where READY is +. |
| settings | `CreateSettings` | RATE (nine trits, 81 after reset) and the two switches, both off after reset. |
| sender | `CreateSender` | The holding register HOLD, an 11-trit shift register, a rate counter and a trit counter. The lowest trit of the shift register is the wire. |
| receiver | `CreateReceiver` | Two flip-flops that bring the line in step with the clock, the edge finder, a rate counter, a trit counter, a 10-trit shift register for the samples and a one-trit running sum. |
| queue | `CreateQueue` | Three places for received trytes and a counter of them. |
| error counters | `CreateErrorCounter` | Two counters of three trits that stop at 13. |
| rate counter | `CreateRateCounter` | Counts down from RATE and gives a tick; the receiver can make it count two at a time, for the half trit. |
| check | `CreateCheck` | A tree of SUM gates that adds the nine data trits. |
| J9 (macro `SerialSocket`) | `SerialChip.Socket` | The edge of the simulated machine: ports TX, RATE, RX and SENSE. It plays the characters from the other computer on RX and writes down what it hears on TX. |

### The sender

The processor writes a tryte into HOLD. As soon as the wire is free, the start trit, the nine data trits and the check trit move together into the shift register. Every RATE cycles the register moves down one place and a 0 follows from above. After eleven moves only zeros are left; the first of them is the stop trit. If HOLD is full when the last trit of a character ends, the next character is loaded at that moment, so characters can follow each other without a gap. The program has twelve trit times to bring the next tryte.

### The receiver

The receiver has no clock wire. It looks for a rising edge: the line is now + and one cycle earlier it was not +. From there it only counts. After half a trit time it is in the middle of the start trit; then every RATE cycles it is in the middle of the next trit. If the first look finds no + any more, it was a disturbance and the receiver goes back to waiting. The chip's own description gives the margin: looking at the middle, the two clocks may differ by about 4 percent over twelve trits.

The running sum starts at -, so the start trit brings it to 0, and after a character without error it is 0 again. The check is made when the stop trit is sampled. A character is kept only if the sum is 0 and the stop trit is 0. Otherwise the wrong-check counter goes up by one and the tryte is not put into the queue. A good tryte that finds the queue full is dropped and the lost counter goes up.

### The queue and the interrupt

The queue has three places. The fourth good tryte that arrives before the program has read one is lost. The interrupt line 5 is held while the queue holds a tryte and trit 0 of CONTROL is +. The TernDOS kernel uses it while a program has `COM1` open.

The interrupt controller sees the line one cycle after it rises, on both engines. `OutsideEventTests` lets characters, frames and pulled cables arrive at random moments while the processor sleeps or divides: a sleeping processor enters the handler in the same cycle on the fast engine and on gates, and a dividing one reads the same values.

### Loopback

With trit 1 of CONTROL set, the sender talks to the receiver inside the chip and the outgoing wire rests at 0. A program can test everything but the socket and the cable this way. `LINK TEST CHIP` does exactly this.

## Timing

| What | Value | Source |
|---|---|---|
| clock | 5 MHz (port 103 reads it in kHz) | `os/bin/link/link.h` |
| trit time after reset | 81 cycles | `SerialPort.DefaultRate` |
| character | 12 trits, 972 cycles at 81 | `SerialCable.FrameTrits` |
| speed | 61,728 trits and 5,144 trytes a second | `LINK` prints 5144 |
| three trytes | about 2,900 cycles | `link.h`, `docs/spec/02-machine.md` |
| RATE range | 2 to 9841 cycles, from the chip's description | `CreateSettings` |

Measured: in loopback inside the chip, a tryte written to DATA was readable after about 998 cycles (a loop that polled STATUS and a few instructions are included; 12 · 81 is 972). `LINK TEST CHIP`, which sends 729 trytes round the chip, reported:

```
C:\>LINK TEST CHIP
Sending 729 trytes round inside the chip
729 came back, 0 wrong, 0 lost
The chip counted 0 damaged and 0 lost trytes
5141 trytes per second; the wire can carry 5144
C:\>
```

A new RATE counts from the next trit on. A character that is just going out still arrives; a character that is just coming in is spoiled. Change the rate while the line rests. The simulated far end of a cable reads the RATE of the chip, so it always speaks at the right speed. A real cable has no such wire: both ends would have to agree on a rate by hand, or both would see garbage.

Slower is for longer cables: a wire is charged through the resistance of the driver, so the longer it is, the longer a level takes to arrive.

### Two engines

The fast engine (`SerialPort.cs`) and the gate engine (`SerialChip.cs`) agree cycle by cycle, and they can hand the chip to each other in the middle of a character (`SerialState` holds every register). A read takes effect before the clock step of its cycle, a write after it. When nothing moves on the lines the fast engine skips the idle cycles in one step (`QuietCycles`).

## Errors

| What | Where it shows | When |
|---|---|---|
| wrong check | ERRORS, 0 to 13 | the sum is not 0, or the stop trit is not 0 |
| lost | ERRORS, 27 times 0 to 13 | a good tryte arrives while the queue is full |
| damaged on the cable | `SerialCable.Damaged` (server counts it as an error) | the machine put twelve trits on the wire that do not check, for example because loopback was switched on in the middle of a character |
| dropped on the cable | `SerialCable.Dropped` | more than 6,561 characters wait for the incoming wire |
| nothing plugged in | STATUS sense - | `LINK` says so and stops |

A reset cuts both directions short. What waits at the far end of the cable is forgotten, and so is what arrives while the machine is off (`SerialCable.Rest`).

## The cable between two copies of TernarySim

Two TernarySim programs on the same computer can be joined. The address is always `127.0.0.1`; the only thing the user chooses is the port number of the other copy. Nothing leaves the computer.

### Step by step

This part was not run: it needs two servers, which were not started for this page. The steps come from `start.ps1`, `ServerOptions.cs`, `web/src/link/SerialCable.tsx` and `SerialLink.cs`.

1. Start the first copy: `.\start.ps1` (port 5117).
2. Start the second copy on another port and with its own data folder, because each copy keeps a disk image and a database there: `dotnet run --project src/TernarySim.Server -- --port 5118 --data data2`. (The options are in `ServerOptions.Usage`: `--port`, `--data`, `--os`, `--web`, `--origin`, `--no-browser`.)
3. In the browser page of the first copy open the settings. The section "Serial cable" has the choice "In the serial socket": Nothing, Loopback plug, Cable.
4. Choose Cable. A field "Port of the other TernarySim" appears, with the number of the usual second copy already in it (the own port plus one). The text says which port this page has.
5. Enter the port of the second copy (5118) and press "Plug in". The page then shows "Calling port 5118." until the other side answers, and "Connected to port 5118." afterwards.
6. On the second page nothing needs to be done. When the first copy has connected, the second shows the cable as well ("Connected to port 5117, which plugged the cable in"), and its choice shows Cable.
7. Start `LINK` on both machines (below). `LINK` alone says "In the serial socket: a cable to another computer".
8. To pull the cable, choose Nothing or Loopback plug on either page. The other side is told and does not call again.

The page also shows how many characters were sent and received and how many were lost or damaged.

### What happens underneath

```mermaid
sequenceDiagram
    participant A as Copy A, port 5117
    participant B as Copy B, port 5118
    A->>B: WebSocket /ws/link, header X-TernarySim-Link: 5117, subprotocol ternarysim-link-1
    B-->>A: accepted, same subprotocol
    Note over A,B: sense wire of both chips goes to +
    A->>B: binary message: 1 to 729 trytes, 16 bits each
    B->>A: binary message
```

| Rule | Source |
|---|---|
| The side where the port was entered opens a WebSocket to `ws://127.0.0.1:port/ws/link` with the header `X-TernarySim-Link: <own port>` and the subprotocol `ternarysim-link-1`. | `SerialLink`, `LinkCaller`, `LinkHandshake` |
| A request with an `Origin` header is refused (403). Browsers always send one and cannot set the custom header, so no web page can plug itself in. | `LinkHandshake.Check` |
| The caller uses no proxy, no cookies and follows no redirect. It hangs up when the answer does not name the subprotocol, so another program at that port gets nothing. | `LinkCaller` |
| If both sides call each other, the call from the lower port stays. | `SerialLink.WhyOccupied` |
| A message is binary: trytes as 16-bit little-endian numbers. The server sends at most 729 trytes in one message. A message with a value outside -9841 to 9841, with an odd length or longer than 729 trytes ends the connection. | `LinkLine` |
| At most 6,561 characters (`SerialCable.Capacity`) wait for the machine. More are dropped and counted as errors. The same limit applies to what waits to be sent. | `SerialCable`, `LinkLine.Send` |
| If the other side goes away, the one that plugged in tries again after 1, 2, 4 and from then on every 5 seconds (3 seconds are allowed for each try). Close code 4000 means the user pulled the cable; then nobody tries again. | `LinkCaller`, `LinkLine` |
| A connection to a second partner is refused (409) while one is up; so is a call when the socket holds a loopback plug or a cable to another port. | `SerialLink.WhyOccupied` |
| The choice is kept in the settings of the database under the key `link/cable`. | `SerialLink` |
| The machine is told of new characters after each portion of cycles; a machine without a speed limit does not run ahead in large portions while a cable is plugged in, because the other side lives in real time. | `SerialLink.Collect`, `docs/spec/06-web.md` |

The web interface to this is `GET /api/link` and `PUT /api/link` (body `{ "kind": "none" | "loopback" | "cable", "port": n }`). The answer has the fields `kind`, `port`, `state` (`none`, `loopback`, `connecting`, `connected`), `partner`, `ownPort`, `sent`, `received`, `errors` and `note`. A port outside 1 to 65535, the machine's own port, or a cable without a port is refused.

Because the characters travel as whole trytes and not as trits, the cable between two simulators does not play the wire itself. At each end the `SerialCable` object plays a received character trit by trit on the incoming wire and records what the machine puts on the outgoing wire, with the same timing as the chip. A character that does not check (the machine put damaged trits on the wire) never leaves the machine.

## LINK

TCP/IP can use the line as well: `IPCONFIG /SERIAL ON` on both computers ([13-internet.md](../spec/13-internet.md#over-the-serial-line)). `LINK` and TCP/IP take turns: the port has one owner.

`LINK` (`C:\BIN\LINK.EXE`, source in `os/bin/link/`) is the TernDOS program for the port. It uses the device `COM1` (until 2026-12-26 it worked the chip by itself). `HELP LINK` shows `os/disk/HELP/LINK.TXT`.

| Command | What it does |
|---|---|
| `LINK` | shows what is in the socket, the speed, who has the port, and the trytes and errors since the start |
| `LINK TEST` | sends 729 trytes through the socket and compares what comes back. Needs the loopback plug, or `LINK ECHO` on the other side |
| `LINK TEST CHIP` | the same inside the chip (loopback switch), without the socket |
| `LINK ECHO` | sends back whatever arrives |
| `LINK CHAT` | the upper half of the screen is what you type, the lower half what the other side types |
| `LINK SEND file` | sends one file to `LINK RECEIVE` on the other side |
| `LINK RECEIVE [folder]` | takes one file, into the current directory or the one named. It replaces a file of that name only when it is complete. Until then the file is called `LINKPART` with the extension of the real one (`LINKPAR2` and so on if you have a file of that name). If the receiver is killed or the computer is switched off, the unfinished file stays; the next `LINK RECEIVE` into that directory removes it. It knows it by the system attribute, so a file of yours with such a name stays. On drive H this works when the simulation runs on Windows. Other systems have no such attribute, so there you must delete the file yourself |

Esc or Ctrl+C ends each of them, and the other side is told. `LINK` with an unknown word prints "LINK does not know that. Try HELP LINK" and returns 2.

What `LINK` prints with nothing plugged in (a run on a fresh disk):

```
C:\>LINK
In the serial socket: nothing
Speed: 81 cycles per trit, up to 5144 trytes per second
Since the start: 0 trytes received, 0 sent; errors: 0 damaged, 0 lost

LINK TEST              sends 729 trytes round and compares them
LINK ECHO              sends everything back, for LINK TEST on the other side
LINK CHAT              both sides type
LINK SEND file         sends a file to LINK RECEIVE
LINK RECEIVE [folder]  takes a file from LINK SEND
C:\>LINK TEST
Nothing is plugged into the serial socket. Choose the loopback plug or the cable
 in the settings
of the web page. LINK TEST CHIP tests the chip without the socket.
```

(The message is wrapped by the 80-column screen.) `LINK CHAT` and `LINK SEND` print a similar message when nothing is plugged in; `LINK SEND` with a missing file says "File not found" first. `LINK TEST` with the loopback plug, `LINK CHAT`, `LINK SEND` and `LINK RECEIVE` with a cable were not run for this page: the command `tern run` has no way to plug anything into the socket.

### The test

`LINK TEST` makes 729 pseudo-random trytes, sends them as fast as the chip takes them and collects what comes back in the meantime. Then it compares them. After a lost tryte everything is one place further on, so the comparison tries up to 27 places ahead before it counts a tryte as wrong. It prints how many came back, how many were wrong and how many were lost, what the chip counted, and the speed. With a cable it first sends up to three `HELLO` messages and waits for the answer of `LINK ECHO`. It returns 1 if anything is wrong or lost.

### The block protocol (SEND and RECEIVE)

Every message is three trytes long, and a block goes out in one piece. That comes from the time when `LINK` worked the chip by itself, which holds only three received trytes. Now the queue of the kernel holds 2,187, so `LINK` sleeps while it waits and other programs go on.

A message has three trytes: a word, a number, and a third that makes the sum of all three 0 (the lowest nine trits count). The words:

| Word | Value | From | Meaning |
|---|---|---|---|
| `SAY_ASK` | 9001 | sender | do you want block n? |
| `SAY_GO` | 9002 | receiver | yes, send it now |
| `SAY_OK` | 9003 | receiver | I have block n; the next one may follow at once |
| `SAY_AGAIN` | 9004 | receiver | block n was damaged |
| `SAY_STOP` | 9005 | either | it is over |
| `SAY_BYE` | 9006 | sender | I have heard your last OK |
| `SAY_HELLO` | 9007 | `LINK TEST` | are you there, ECHO? |
| `SAY_BLOCK` | 9009 | sender | not a message: a block follows |

A block is sent as: `SAY_BLOCK`, the block number, the length (at most 243), the data trytes, then two trytes of a check word. The check word starts at 0 and, for the number, the length and every data tryte in turn, becomes `(check + tryte) · 797161 + 1`. 797161 is `(3^13 - 1) / 2`, a number without the factor three, so multiplying by it loses nothing and one wrong tryte, or a changed order, always changes the result. The two check trytes are the lowest nine trits and the next nine of the word. Block numbers count modulo 6,561.

The course of one file:

1. The sender asks for block 0 (`ASK 0`) and waits 1 second (100 ticks of 10 ms). The receiver answers `GO 0`. The sender may repeat up to 10 times.
2. Block 0 holds the text `size name` (size in trytes, then the file name). The receiver keeps only the part of the name behind the last `\`, refuses an empty name, `.`, `..`, wildcards, a name longer than 16 characters or an extension longer than 8, a directory, and a read-only file of that name. It opens `LINKPART` plus the extension, gives it the system attribute and answers `OK 0`.
3. An `OK n` also asks for block n+1, so the sender sends the next block at once and waits up to 3 seconds for `OK`. A damaged block gets `AGAIN n` and is sent again. A late answer for an older block is skipped.
4. A block of length 0 ends the file. The receiver compares the size with the one in block 0; if equal it takes the system attribute away from `LINKPART`, gives it the real name with `dos_replace`, which puts it into the place of an old file in one step, answers `OK` and waits to hear `ASK` again in case the sender did not get the `OK`; the sender then says `BYE`.
5. Esc on either side sends `STOP`. A receiver that has heard nothing for 2,000 ticks (about 20 seconds) while a file is open gives up and deletes `LINKPART`. A side that restarts at block 0 while the receiver is in the middle of a file makes the receiver start again.

Messages when it ends: "Stopped. name was not sent.", "The other side has stopped.", "The other side is sending as well. One of you has to type LINK RECEIVE.", "The connection is gone.", "Nobody answers. Type LINK RECEIVE on the other computer, then try again.", "The other side does not answer any more.". On success: "Sent, n trytes per second" (with ", n blocks repeated" if any) and "Received".

SEND and RECEIVE were not run: they need a cable. The text above comes from `send.c`, `receive.c` and `port.c`.

### Chat

`LINK CHAT` sends every key as one tryte. Only characters below 9001 are sent or shown; Enter is sent as a line feed. It looks at the chip once every 10 ms, one key each time round. The bottom line says whether a cable, a loopback plug ("you are talking to yourself") or nothing is plugged in.

## Limits

| Limit | Value |
|---|---|
| characters waiting in the chip | 3 received trytes, 1 holding register |
| error counters | 13 each |
| tryte that can be sent | -9,841 to 9,841 (nine trits); the 12-trit frame is `SerialCable.FrameTrits` |
| characters waiting on the cable, each way | 6,561 |
| message between two copies | 729 trytes |
| block of `LINK SEND` | 243 data trytes |
| file name `LINK RECEIVE` accepts | 16 characters, extension 8 |
| two copies | one cable at a time, same computer only (127.0.0.1) |
| trytes waiting in the kernel, `COM1` | 2,187 received, 729 to send |
| the kernel must fetch a tryte within | 2,900 cycles at the usual rate. The longest time measured under load was 2,012 |
| what the driver costs | at full speed in one direction about half of the processor, in both about 85 % (measured) |
| RATE | 2 to 9841 (from the chip's description). other values were not tested |

## Where to read more

| You want | Read |
|---|---|
| the other chips, the bus and the port map | [board.md](board.md) |
| more than two computers, and whole messages instead of trytes | [network.md](network.md) |
| how fast the board can be clocked | [timing.md](timing.md) |
| trits and trytes | [ternary.md](ternary.md) |
| the register tables of every device | `docs/spec/02-machine.md` |
| the circuit list | `docs/spec/05-circuits.md` |
| the web interface of the cable | `docs/spec/06-web.md` |
| the shell that runs `LINK` | [shell.md](../os/shell.md) |
