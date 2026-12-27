# Tercet 8: the machine: time, files, keys, pins and the network

**Level:** College.
**You need:** chapters [1](1-first-steps.md) to [6](6-classes-roles-choices.md). It uses `every`, `after`, `on` and `when`, which [chapter 7](7-programs-that-watch.md) explains in full; here they are used the simple way.
**You will have:** programs that wait, that look at files, keys, pins and the network, and that notice when something *outside* of them changes. Also what Python needs for the same, and what it does not give you.

Every program was run on the machine, every Python program with Python 3.12. Programs that need a person at the keyboard were run with typed keys. Programs that need an outside signal (a switch on a pin, a second computer on the network) cannot be shown here with their effects; the section says so.

## 1. Time

`every 100 ms` runs its block again and again. `after 400 ms do ...` runs once. Units are `ms`, `s`, `min` and `h`. A name behind `as` lets the block end itself (`erase beat`).

```tercet
var n = 0
every 100 ms as beat
    n += 1
    write n, ""
    if n = 3 then erase beat
end every
after 400 ms do say "over"
```

```text
1 2 3 over
```

The numbers came with a tenth of a second between them, and "over" at 400 ms, after the third. `wait 300 ms` waits; `wait until done` waits for a condition. `wait until x or 2 s` gives `yes` when the condition came, and `no` when the time ran out. **Reactions go on while the program waits.**

```tercet
say "start"
wait 300 ms
say "300 ms later"
var done = no
after 200 ms do done = yes
wait until done
say "done is", done
let ok = wait until no or 200 ms
say "the second wait gave", ok
```

```text
start
300 ms later
done is yes
the second wait gave no
```

(`after 200 ms do done = yes` ran while the main line waited.) In Python the same needs a loop for time (`asyncio` or a thread), and `await` in front of every wait:

```python
import asyncio

async def main():
    n = 0
    async def beat():
        nonlocal n
        while n < 3:
            await asyncio.sleep(0.1)
            n += 1
            print(n, end=" ", flush=True)
    task = asyncio.create_task(beat())
    await asyncio.sleep(0.4)
    print("over")
    await task

asyncio.run(main())
```

```text
1 2 3 over
```

`at "12:30" do say "lunch"` runs each day at that time. `every` does not make up for rounds that it missed; one that is late is not run twice.

## 2. Values of the machine

Tercet has names for things of the machine, and they can be read and **watched** like any other variable. A few of them:

```tercet
say "the clock is set:", clock.year > 2000, clock.month >= 1 and clock.month <= 12
say "memory free:", memory.free > 100_000, "disk:", disk("C:").free > 0
say "screen:", screen.cols, "by", screen.rows
say "programs running:", programs.count > 0, program("EDIT").running
```

```text
the clock is set: yes yes
memory free: yes disk: yes
screen: 80 by 25
programs running: yes no
```

| Name | Gives |
|---|---|
| `clock.year .month .day .hour .minute .second .weekday` | the time of the computer |
| `screen.cols`, `screen.rows` | the size of the text screen |
| `memory.free`, `disk("C:").free` | free memory, free space of a disk |
| `program("EDIT").running`, `programs.count` | which programs run |
| `file("A.TXT").exists .size .time .text` | a file |
| `folder("C:\\IN").files` | the names of the files of a folder |
| `network.plugged` | whether a cable is in the plug |
| `serial.plugged`, `serial.errors` | whether a cable is in the serial port; how many characters were damaged or lost |
| `mouse.x .y .button` | the mouse, in cells |
| `pin[3]` | one of the pins of the board |

How soon a change is noticed differs: pins at once, files every half second, memory every second. The table with all of them is in [the contract](../../../spec/10-tercet.md#the-system). None of these names is reserved: a program that makes its own `file` has that one.

## 3. Files

`save(name, text)` writes a whole file, `append(name, text)` adds to the end, `delete(name)` removes it. `file(name).text` is the text of a file, or `nothing`; a missing file is `nothing` or `no`, **never an error**. Files are texts, unless you ask for [bytes](#bytes).

```tercet
save("NOTE.TXT", "first line\n")
append("NOTE.TXT", "second line\n")
say file("NOTE.TXT").exists, file("NOTE.TXT").size
say file("NOTE.TXT").text
say file("NOPE.TXT").exists, file("NOPE.TXT").text
delete("NOTE.TXT")
say file("NOTE.TXT").exists
```

```text
yes 23
first line
second line

no nothing
no
```

```python
import os

with open("NOTE.TXT", "w") as f:
    f.write("first line\n")
with open("NOTE.TXT", "a") as f:
    f.write("second line\n")
print(os.path.exists("NOTE.TXT"), os.path.getsize("NOTE.TXT"))
print(open("NOTE.TXT").read())
print(os.path.exists("NOPE.TXT"))
try:
    open("NOPE.TXT").read()
except FileNotFoundError as e:
    print("FileNotFoundError:", e.strerror)
os.remove("NOTE.TXT")
print(os.path.exists("NOTE.TXT"))
```

```text
True 25
first line
second line

False
FileNotFoundError: No such file or directory
False
```

Python's way gives an error for a missing file (`FileNotFoundError`), and needs `open` and `with` for every access. Python is better with `pathlib` and the whole of `os`. What Tercet gives is a file you can **watch**:

```tercet
save("LOG.TXT", "")
on input(x) from file("LOG.TXT") every 100 ms
    say "a new line:", x.text
end on
when file("LOG.TXT").size > 10 do say "the log is getting long"
after 300 ms do append("LOG.TXT", "hello\n")
after 600 ms do append("LOG.TXT", "and a longer second line\n")
after 1200 ms do stop
```

```text
a new line: hello
a new line: and a longer second line
the log is getting long
```

The program wrote nothing at the start. 300 ms and 600 ms later two lines were added (by the program itself here, but it could be another program or the prompt: `ECHO text >> LOG.TXT`), and each time `on input(x) from file(...)` ran with the new line in `x.text`. The `when` ran once, when the size went over 10. The loop `every 100 ms` says how often to look. Python has no such thing in the standard library; the nearest is a loop that looks again and again:

```python
import os, threading, time

open("LOG.TXT", "w").close()
def add(delay, text):
    time.sleep(delay)
    with open("LOG.TXT", "a") as f:
        f.write(text)
threading.Thread(target=add, args=(0.3, "hello\n")).start()
threading.Thread(target=add, args=(0.6, "and a longer second line\n")).start()

seen = 0
long_said = False
start = time.time()
while time.time() - start < 1.2:
    with open("LOG.TXT") as f:
        lines = f.read().split("\n")[:-1]
    for line in lines[seen:]:
        print("a new line:", line)
    seen = len(lines)
    if not long_said and os.path.getsize("LOG.TXT") > 10:
        long_said = True
        print("the log is getting long")
    time.sleep(0.1)
os.remove("LOG.TXT")
```

```text
a new line: hello
a new line: and a longer second line
the log is getting long
```

The sample `DIARY.TCT` is this idea as a whole program: it waits for lines that another window writes, and ends on a key or on the line `bye`.

### Bytes

A file of another computer holds bytes. In Tercet they are a **list of int**, each 0 to 255. `file(name).bytes` reads them (or is `nothing` when there is no file), `save(name, list)` and `append(name, list)` write them, `bytes(number, form)` makes the bytes of a number, and `int_at` and `real_at` read one back. A form is a letter and a count: `u2` is two bytes without a sign, `s4` four with a sign, `r4` a real of 4 bytes (IEEE 754); `big` behind it puts the highest byte first.

```tercet
save("A.BIN", bytes(4660, "u2") + bytes(2.0, "r4 big") + [7, 255])
let data = file("A.BIN").bytes ?? []
say data
say data.int_at(0, "u2"), data.real_at(2, "r4 big"), data.int_at(6, "u1")
try
    say bytes(300, "u1")
catch e
    say e
end try
```

```text
[52, 18, 64, 0, 0, 0, 7, 255]
4660 2 7
300 does not fit u1
```

A number that does not fit is an error of the kind `number`: 300 does not fit one byte. The list has to be taken out of its `nothing` first, here with `?? []`. Python's way is the `struct` module:

```python
import struct

with open("A.BIN", "wb") as f:
    f.write(struct.pack("<H", 4660) + struct.pack(">f", 2.0) + bytes([7, 255]))
data = list(open("A.BIN", "rb").read())
print(data)
print(int.from_bytes(bytes(data[0:2]), "little"),
      struct.unpack(">f", bytes(data[2:6]))[0],
      data[6])
try:
    print(struct.pack("<B", 300))
except struct.error as e:
    print(e)
```

```text
[52, 18, 64, 0, 0, 0, 7, 255]
4660 2.0 7
'B' format requires 0 <= number <= 255
```

Python writes `2.0` where Tercet writes `2` (a real prints without a needless `.0`). Python's `struct` is richer: more forms, and it does not stop at 8 bytes. A real is base 3 inside the machine, so `2.0` is exact but `1.5` is not: its bytes are those of the nearest number the machine holds ([the contract](../../../spec/10-tercet.md#bytes)).

## 4. Keys

`on key(k)` runs for every key. `k` is the character itself, or a name: `up`, `down`, `left`, `right`, `enter`, `esc`, `tab`, `backspace`, `home`, `end`, `pgup`, `pgdn`, `ins`, `del`, `f1` to `f12`, `ctrl+s`, `alt+x`. The program stays running as long as it has a watch on keys; `stop` ends it.

```tercet
say "type letters; q ends"
on key(k)
    if k = "q" then stop
    say "you pressed", k
end on
```

```text
H:\>TCT /R KEYS.TCT
type letters; q ends
you pressed a
you pressed enter
you pressed b
you pressed enter
H:\>
H:\>
```

(Here the keys `a`, `b` and `q` were typed, each followed by Enter, so `enter` shows between the letters. A game would use `on key(k)` with `"left"` and `"right"` as in the sample `MOTHS.TCT`.)

Python has no key event in its standard library that works the same everywhere: on Windows `msvcrt.getch`, on Unix `termios` or `curses`, and for the mouse a third package. An `input()` call waits for a whole line.

## 5. Pins and the network

The board has pins; a program reads `pin[3]` and sets it with `pin[3] = 1`, which makes the pin an output. Levels are trits: -1, 0, +1.

```tercet
pin[3] = 1
say "pin 3 is", pin[3]
pin[3] = -1
say "pin 3 is", pin[3]
pin[3] = 0
say "pin 3 is", pin[3]
```

```text
pin 3 is 1
pin 3 is -1
pin 3 is 0
```

An outside change of a pin is noticed at once, and `on change(pin[1])` runs. This cannot be shown in a text: you need the view **Pins** of the web page (pin 1 is `A1` there), or a program that writes the other pin. The sample `LAMPS.TCT` reads a three-way switch at pin 1 and moves a lamp along three others, every 200 ms. Its place in the book is [the tour of the samples](../samples.md).

This is the **station network**: texts between machines on one cable, with the numbers of stations. TernDOS can also reach the internet with TCP/IP (addresses, names, telephone calls to a web server); that is told in [The Internet](../internet.md) and used from Tern C with `inet.h`. Tercet has no words for it in this edition.

The network sends texts to other stations. `send(text, station, port)` sends (station 0 is everybody); `on input(x) from network(5)` runs when a text comes in at port 5, with `x.station` and `x.text`. Without a cable, a send is a mistake that can be caught, and `network.plugged` says whether there is one:

```tercet
on input(x) from network(5) do say "station", x.station, "says", x.text
say "plugged:", network.plugged
try
    send("hello", 0, 5)
catch e
    say "no luck:", e
end try
stop
```

```text
plugged: no
no luck: there is no cable in the network plug
```

With a cable and another station that sends to port 5, the same program prints a line for each text that arrives. That cannot be shown from one machine in a text.

### The serial cable

Two computers can also be joined with a serial cable, without any network. Then there are no stations: what one sends, the other gets. A line ends with `\n`, and you have to send it yourself:

```tercet
on input(x) from serial do say "the other one says", x.text
on error(e) where e.kind = "serial" do say e.text
send_serial("hello\n")
```

Without a cable it says `there is no cable in the serial port`. The port belongs to one program at a time, so `LINK` cannot use it meanwhile. The sample `TALK.TCT` is a small chat for two: start it on both computers. It also shows a good habit: it takes signs out of the text that cannot be seen, because whoever sits at the other end could send some that clear your screen.

### Counters

The board has three counters that count without the processor. `start_counter(n, period, high)` starts one that counts cycles and begins again at each end, with its pin `+` for `high` of `period` cycles and `-` for the rest (a dimmer or a tone). `count_pulses(n, count)` counts the pulses at its input. `counter[n]` is how often the counter came to its end, and it is a value like `pin[n]`: you can watch it. The program must be `trusted`. A period of 250,000 cycles is 50 ms at 5 MHz:

```tercet
trusted
var ends = 0
on change(counter[0]) do ends += 1
start_counter(0, 250000, 125000)
wait 1 s
say "ends so far:", ends > 0
stop_counter(0)
stop
```

```text
ends so far: yes
```

(The program `CNT` printed `yes`; the real number of ends in one second is about 20, so it is not printed, and the text of the program only asks whether there was one.) Ends that come faster than 4,000 cycles apart (0.8 ms) can be partly lost when the program is busy. Python has no such thing: a counter chip is for C, assembly and Tercet.

## 6. Ends, errors and what a program wrote

`on exit do ...` runs once at the end of the program, **whatever ends it**: the last line, `stop` or a mistake. Only a program that is killed from outside does not run it. `on error(e)` among the lines of the program itself is its last word (see [chapter 5](5-functions-and-errors.md)):

```tercet
on exit do say "goodbye"
on error(e) do say "last word:", e.text
say "working"
fail "something broke"
say "never"
```

```text
working
last word: something broke
goodbye
```

`on idle` runs when the program is waiting and nothing else happens:

```tercet
var n = 0
on idle
    n += 1
    if n = 3 then stop
end on
on exit do say "idle ran", n, "times"
```

```text
idle ran 3 times
```

`on output(t) to screen` is told what **this program itself** wrote, after it was written, once for each statement. (What the reaction writes does not set it off again, and what other programs write cannot be overheard.) Here it keeps a log of the screen in a file:

```tercet
save("SCREEN.LOG", "")
on output(t) to screen do append("SCREEN.LOG", t + "\n")
say "one"
say "two", 2
stop
```

```text
one
two 2
```

The file, read by another program afterwards:

```tercet
say file("SCREEN.LOG").text
```

```text
one
two 2
```

`on output` also works `to file(name)`, `to network(port)`, `to pin[n]` and `to any`. `on interrupt(break)` runs for Ctrl+C, and a second Ctrl+C after two seconds ends a program whose reaction did not finish.

## 7. A word about cost

A program that watches the machine is not a slow program: small helper threads wait for the clock and the pins and only leave a note, and the program looks for the note at the end of each loop round, at a wait, and in a few other places. [Chapter 10](10-inside.md) has the measured numbers.

## Exercises

1. *(School)* Make a program that says `tick 1`, `tick 2`, `tick 3` every 200 ms, and then stops ticking, and one second after the start says "a second is over".
2. *(College)* Write a file `WORDS.TXT` with three words, one on each line, read it back, and say the words sorted.
3. *(College)* A program has `var n = 0`, a `when n >= 3` watch, an `every 100 ms` block that adds 1, and `after 600 ms do stop`. What does it print? How many times?
4. *(College)* Why does the loop of `filewatch.py` need a number (1.2 seconds) while the Tercet program ends with `stop` after 1200 ms?
5. *(Advanced)* The reference says that "what comes and goes between two looks is not seen". Name a file watch that would miss something, and what you could do about it.

**Answers**

**1.**

```tercet
var ticks = 0
every 200 ms as tick
    ticks += 1
    say "tick", ticks
    if ticks = 3 then erase tick
end every
after 1 s do say "a second is over"
```

```text
tick 1
tick 2
tick 3
a second is over
```

Python:

```python
import asyncio

async def main():
    ticks = 0
    async def tick():
        nonlocal ticks
        while ticks < 3:
            await asyncio.sleep(0.2)
            ticks += 1
            print("tick", ticks)
    task = asyncio.create_task(tick())
    await asyncio.sleep(1)
    print("a second is over")
    await task

asyncio.run(main())
```

```text
tick 1
tick 2
tick 3
a second is over
```

**2.**

```tercet
save("WORDS.TXT", "pear\nfig\napple\n")
let lines = file("WORDS.TXT").text ?? ""
let words = [w for w in lines.split("\n") where w.length > 0 sort by w]
say words.length, "words:", words.join(", ")
delete("WORDS.TXT")
```

```text
3 words: apple, fig, pear
```

`file(...).text` is a `text?`, so `?? ""` gives it a value when the file is missing.

**3.**

```tercet
var n = 0
when n >= 3 do say "n reached 3"
every 100 ms
    n += 1
end every
after 600 ms do stop
```

```text
n reached 3
```

Once. `when` runs when the condition **becomes** `yes`, not while it stays `yes`, so the `n` that goes on to 4, 5 and 6 does not run it again.

**4.** Both have to stop somewhere. The Tercet program has `after 1200 ms do stop`; the Python one has a loop with a condition on the clock. The difference is that in Python the loop is the program, and in Tercet it is a set of watches that the system looks after.

**5.** A file that is written and deleted within 500 ms (the default look) is never seen, and neither is a file that is changed twice with the same size in the same half second. The remedy is a shorter `every` (`every 100 ms`, as in `FILEWATCH`), or to have the program that writes tell with a message or an extra line, so that the order of events stays visible.

Next: [Tercet 9: windows and graphics](9-windows-and-graphics.md).
