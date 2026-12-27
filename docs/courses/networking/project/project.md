# Project: a protocol of your own

**Kind:** Worksheet
**Level:** College.
**Time:** about 12 hours, over weeks 5 to 8

You design a small protocol, write a server and a client in Tern C, and show that it works between two machines. You hand in the programs, a test log from the machines, and a short report.

## Choose one theme

| Theme | What you build |
|---|---|
| **Notice board** | clients `POST` short notes, `READ` the last five; the server keeps them in memory, with limits |
| **Counter** | `COUNT name` adds one and answers the number; `TOP` lists the three highest; several names |
| **File drop** | a client sends a short text file with a length in front; the server keeps it under a name and gives it back on request |
| **Chat room over TCP** | the server serves one customer after another and keeps the last messages; a client says and reads |

You may propose a theme of the same size; ask first and write the agreement in the report.

## Rules for every theme

1. The protocol is lines (or a length, then bytes). Write it on one page: every command, every answer, every error.
2. The server checks **every** number and length from outside against what it reserved, and never writes past a buffer.
3. A silent or slow customer must not hold the server for ever: set `t.patience`.
4. Test on **two** machines. Nothing may need the real Internet or the gateway.
5. Say in the report what an attacker on the wire could read and do. You do not have to defend against it, but you must know.

## The report (three to five pages)

1. **The protocol:** the page of rule 1.
2. **The programs:** how each is built, with the key lines.
3. **The tests:** every command you tried with the output pasted from the machine, including at least three wrong inputs and what the server answered.
4. **A measurement:** the time of one call, or how many customers per minute, with the method.
5. **What it does not do:** limits and known faults, honestly.
6. **Clear text:** what is readable on the wire, and one thing you could do about it.
7. **Comparison with a binary machine:** which parts of your protocol are the same on a binary computer, and what your programs had to do differently on this one (numbers, bytes, `&` and `>>`).

## Hand in

The report, the C files, a `.BAT` file that runs the tests, and the test log.

## Grading

See the [rubric](rubric.md).
