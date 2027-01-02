# 12. Working with the binary world

The TERN-1 counts in trits, almost everything it can meet counts in bytes. This contract says how the two exchange files, numbers and messages without losing anything unnoticed. Status: contract of 25 December 2026; what is not built yet is marked **(later)**.

## The rule

Nothing is cut silently. A conversion either gives back exactly what went in, or it says what does not fit and leaves the target as it was. Rounding (reals) and replacing characters happen only when asked for, and are counted.

## Two directions

| | What it is | Form | Cost |
|---|---|---|---|
| **Bytes in the ternary machine** | working form | *loose*: one byte (0 to 255) per tryte | 57 % of a tryte is used |
| | storing and sending | *packed*: packing `bytes` of [09](09-packed-text.md), 7 bytes in 4 trytes | 98 % |
| **Trytes in the binary world** | simple | *raw*: little-endian int16 per tryte, the form of `.EXE`, `.PIC`, `.PAK` on drive H (`TryteFile`) | 89 % |
| | general, checked | *trits in bytes*, file type `.TRB`, below | 99 % |

### Trits in bytes

Five trits t0 (lowest) to t4 make one byte: `121 + t0 + 3·t1 + 9·t2 + 27·t3 + 81·t4`, 0 to 242. The values 243 to 255 never occur, so damage is often seen at once. The trytes of a file are one row of trits, the first tryte first, its lowest trit first. So 5 trytes are 45 trits are exactly 9 bytes. At the end missing trits are 0.

A `.TRB` file, all numbers little-endian:

| Offset | Bytes | |
|---|---|---|
| 0 | 4 | `TRB1` |
| 4 | 1 | kind: 0 trytes of any sort, 1 text (one character per tryte), 2 loose bytes, 3 program. Only a hint |
| 5 | 3 | 0 |
| 8 | 4 | number of trytes, at most 107,616,802, so that the length of the file still fits into a word of the machine |
| 12 | 4 | CRC-32 (the usual one of ZIP and PNG) of all data bytes behind the head |
| 16 | | data, ⌈9 · trytes / 5⌉ bytes |

The head can be read with twenty lines of any language; the book shows it in Python. A reader refuses a wrong CRC, a byte above 242, a length that does not fit, trits other than 0 behind the end, a kind above 3, and other values than 0 in the bytes 5 to 7.

The writer sets the kind by looking at the trytes: 3 when there are at least 27 and they begin with the head of a program (`T`, `X`, 1, 0), else 1 when all are characters (printable ones, tab, line feed, carriage return, form feed), else 2 when all are 0 to 255, else 0.

## Files: drive H and COPY

`COPY` takes the DOS switches, which did nothing so far. A switch is about the side that is on H; when both are, `/A` and `/B` are about both and `/T` about the new file:

| Switch | From H | To H |
|---|---|---|
| none | `.TRB` is unpacked. `.EXE .PIC .PAK` raw. Otherwise: bytes when the file has a known byte type, or holds a 0 byte or is no valid UTF-8; else text | as before, by the name; what does not fit is refused, and the message names `/T` |
| `/A` | text, UTF-8 | text |
| `/B` | loose bytes, whatever the name | loose bytes |
| `/T` | trits in bytes, whatever the name | trits in bytes; the name gets `.TRB` behind it unless it has it. It is refused when it gets longer than 16 characters |

When a `.TRB` file goes from H into a folder of C and is unpacked, its name loses the `.TRB`: `COPY /T A.DAT H:` and `COPY H:A.DAT.TRB` are there and back again. A file that H knows to be bytes stays bytes when it is copied from H to H, whatever its name.

The bridge finds out what a file holds when an old file is opened, also for changing it: first the name, then the content. It looks at the first 64 KB, and when they are text, at all the rest, because a text is held in memory anyway. A text with the mark of UTF-16 stays a text. The known byte types are `.BIN .DAT .BMP .PNG .WAV .ZIP .GZ .TAR .JPG .GIF .PDF`.

A program can ask for a form and learns which one it got: `dos_open(path, mode + O_TEXT)`, `O_BYTES`, `O_TRITS`, and `dos_form(handle)` (system call 92). The bridge needs no new port: request 1 takes `mode + 9 · form`, and request 15 tells the form ([02](02-machine.md), k=7). Existing programs that open files the old way see no difference, except that a file of unknown type which is no text now comes as bytes instead of damaged text. A damaged `.TRB` file is not opened: `E_DAMAGED`, -16.

Two limits. A file of bytes that comes to C forgets that it was bytes; when it goes back to H under a name of unknown type, it needs `/B`, or it becomes a text of the characters 0 to 255 (nothing is lost, but the bytes are others). And characters above 9,841 in a text on H become `?` when the bridge reads it, as before; `CONVERT` counts them.

## `binary.h`

A *byte buffer* is loose bytes. Numbers up to 8 bytes long go to and from `int` or the wide numbers of `wide.h`. (32 bits do not fit into a word of 18 trits, which ends at 193,710,244; two words hold every 32-bit number, three every 64-bit one.)

| Group | What |
|---|---|
| Whole numbers | read and write 1 to 8 bytes, signed (two's complement) or not, little or big end first; an answer that says whether it fitted |
| Reals | IEEE half, single, double to and from `float`, nearest value; NaN, infinity and overflow are told apart. The exact way between a double and a wide number with an exponent of ten or three for programs that need more digits |
| Arithmetic modulo 2³² | add, subtract, multiply, and, or, exclusive or, not, shifts, rotations, on numbers of two words, for algorithms made for binary machines |
| Text | UTF-8, UTF-16 (both ends), Latin-1, code page 437, to and from trytes; characters above 9,841 are counted and replaced only when the caller agrees |
| Sums | CRC-32, the 16-bit sum of the Internet protocols, SHA-256 |
| Writing out | hexadecimal, base 64 |
| Packing | bytes to and from `bytes` packing, trytes to and from trits in bytes, in pieces of any length |

## Programs

- `CONVERT from to /FROM:form /TO:form`, forms: `TEXT` (trytes, one character each), `TRYTES` (as they are), `UTF8`, `UTF16`, `UTF16BE`, `LATIN1`, `CP437`, `BYTES` (loose), `PACKED`, `TRITS` (`.TRB`), `HEX`, `BASE64`. `/E:CRLF` and `/E:LF` for the ends of lines. Without `/FROM` it looks at the content and says what it took it for; hexadecimal and base 64 are texts like others and never guessed. Without `/TO` the ending of the new name decides: `.TRB`, `.HEX`, `.B64`, `.TXT`, and `.EXE .PIC .PAK` for trytes; all others are bytes. `/R` writes a `?` for what cannot be taken over and counts it.
  UTF-16 is written with its mark, and reading either sort follows the mark. `HEX` has 64 characters in a line, `BASE64` 76. On drive H a text is UTF-8. `PACKED` is only the packing `bytes`, without marks for repeated groups: a few trytes could stand for millions of bytes.
- `HASH files` prints CRC-32 and SHA-256 of the bytes (on H those of the host file, whatever its name), `/T` of the trytes in `.TRB` form. The host's own tools print the same.
- `DUMP /X` shows bytes in hexadecimal with their characters, `/I16 /U16 /I32 /F32 /F64` as numbers, `/BE` the big end first. Trytes that are no bytes show as `**` and are counted.
- On the host: `tern convert from to --from form --to form`, the same forms. In the web page's file view: a file can be fetched and stored as text, bytes or `.TRB`. Without a choice the name decides, as in `COPY`; a file of drive C that does not fit its name comes as `.TRB`, and a `.TRB` file is unpacked on its way to drive C and loses that ending. The server does the work ([server.md](../simulator/server.md)), so the page has no codec of its own.

## Network

- `stream_write_bytes` and `stream_read_bytes` carry loose bytes as `bytes` packing: 7 bytes in 4 trytes instead of 7. Both sides must use them for the same part of a conversation.
  What is written goes in portions. Each is one tryte n from 1 to 242 and n trytes of packing with its end mark, which is at most 420 bytes. A portion that holds other trytes goes as it is, behind the tryte -n. So any content arrives, and nobody has to read a file twice to find out whether it holds only bytes. A reader takes an n that is 0 or larger, a packing that is damaged or empty, and an end in the middle of a portion as `E_DAMAGED`, and ends the conversation.
- `NET COPY` used them from 2026-12-25 to 2026-12-31 for every file when the other station knew them. Since 2027-01-01 it sends files as they are, with `GET` and `PUT`: the wire is idle most of the time, and this packing took longer than it saved. The stream itself puts three characters of six trits into a word where that helps ([network.md](../hardware/network.md)). `NET SHARE` still answers the older form. It asked for `GET path B`; a station that knows the form answers `OK size B`, an old one just `OK size`. For the other way there is the word `PUTB`.
- Numbers in protocols: `binary.h` with the big end first is the byte order of the Internet.

## The road to TCP/IP **(later)**

Not part of this work; other things in networking come first. What is decided so far, so that nothing here stands in its way:

- A datagram on the wire of the TERN-1 carries 359 trytes, which has room for 626 packed bytes and their end. Every IPv4 host must accept datagrams of 576 bytes, so such a datagram fits into one frame without being cut in pieces.
- Between machines of the simulated network everything works without the real one. The order, each stage usable by itself:

| Stage | Protocols | Programs |
|---|---|---|
| 1 | IPv4 with addresses made from station numbers, ICMP | `PING` with addresses, `TRACERT` (interesting as soon as a gateway or a second network is in between), `IPCONFIG` |
| 2 | UDP, a small name service, TCP with the existing stream protocol as the model | `NETSTAT`, sockets in `net.h` |
| 3 | Telnet, FTP | `TELNET` and a server that gives a prompt, `FTP` and a server for one shared folder, read only unless said otherwise |
| 4 | HTTP/1.1 | `BROWSE`, a reader for HTML: headings, paragraphs, lists, tables, links, forms, pictures in PNG, GIF and BMP, no scripts and no style sheets, for the prompt and for WIN; a small web server |

- Telnet and FTP send passwords readably. That is part of what they teach; the programs say so. There is no encryption in this version (`docs/COMPLIANCE.md`), so no real password belongs here.
- **Decided by the owner on 25 December 2026: programs in the machine may reach the real Internet.** They do so through a gateway on the host, a station of the simulated network. It is off after installation and switched on by the user on the host's own page, never by a program in the machine or by a computer that only watches. Proposed limits: only connections that begin in the machine; a list of addresses the user allows; the host itself and the private addresses of the home network only when they are listed one by one, checked after the name is resolved and for every connection; a limit on connections and speed; a log the user can see.
- **Also decided by the owner that day: the machine runs its own TCP/IP and has its own address.** TCP, UDP, ICMP and IPv4 are programs and kernel parts of the TERN-1; the gateway sees IP datagrams and nothing else. Two ways to the outside:
  - *Translation (first).* The simulated network is a private one (proposed 10.18.0.0/16, station n is 10.18.0.n, the gateway 10.18.0.254). The gateway ends each TCP connection of the machine in a small stack of its own in C# and opens an ordinary connection of the host for it, passes UDP on, and turns echo requests with their time to live into the host's own ping, so `PING` and `TRACERT` show real routes. It needs no driver and no administrator. Computers outside cannot begin a connection, except to ports the user forwards.
  - *An address of its own in the home network (later, only if wanted).* That needs a network driver on the host (a TAP device or a capture driver), installed with administrator rights for the whole computer. Nobody installs one without asking the owner first. The same IP datagrams go out there, so nothing in the machine changes.
- **The way below IP can be exchanged** (asked for by the owner): the network controller U16, a serial line from one ternary computer to another (datagrams with a mark between them, as in SLIP), and a loopback. Everything above works without the host's network, between simulated machines alone, and a machine with a gateway can pass datagrams on for one that has only a serial cable.
- The machine speaks plain TCP. `BROWSE` reads pages with `http` only, and says so when a page has `https`.
- The gateway makes this app one that talks to other computers for the user: `docs/COMPLIANCE.md` gets a dated entry before it is switched on for the first time.

## Tests

One file of cases, `tests/shared/binary-cases.json`, is read by the C# tests and the tests in the machine: bytes and their trits in bytes, whole numbers at every edge, reals with their nearest neighbours, texts with broken UTF-8, the sums of known strings. Round trips with random content in every form. Damaged `.TRB` files of all kinds are refused.
