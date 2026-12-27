# Lab 6: A server of your own

**Kind:** Worksheet
**Level:** College.
**Time:** 120 minutes

Files: `code/store.c`, `code/tcpcall.c`, `code/silent.c`. Station 1 runs the server, station 2 the customers.

## 1. Read it

Open `store.c`.

1. How many names can it hold? ______ How long may a name be, and a word? ______
2. Which line makes `serve` end? ______ What does `serve` do when the customer simply goes away? ______

## 2. Try the rules

Start `STORE 6` on station 1. From station 2 with `TCPCALL 10.18.0.1 7000 ...` send:

3. `SET+a+b+c` then `GET+a`. What is stored? ______ Why? ______
4. A name of 12 letters: `SET+abcdefghijkl+x`. The answer: ______
5. `GET` with no name, and `HELLO`. The answers: ______ ______
6. `LIST` after three `SET`s. The output: ______

## 3. One silent customer

7. On station 2: `SILENT HOLD 10.18.0.1 12 &`, then `SILENT PROBE 10.18.0.1`. How many milliseconds until the greeting? ______ Why? ______
8. Which number in the library limits how long a silent customer can hold the server, and what is its value? ______ (See the slide; do not look it up in the source.)
9. Change `STORE` so that a customer who is silent for 3 seconds is let go. The library field is `t.patience` (milliseconds). Where do you set it, and to what? ______ Test it with `SILENT HOLD 10.18.0.1 12 &` and `SILENT PROBE`. Time until the greeting now: ______

## 4. A new command

10. Add `DEL name`: it removes the name and answers `OK`, or `NONE` when there is no such name. Write the lines. ______
11. Start your new `STORE` afresh and test: `SET+a+1`, `SET+b+2`, `DEL+a`, `DEL+a`, `LIST`. The output: ______
12. The server stores "b c" for `SET a b c`. Is that a fault or a feature? Say what a client has to do to store a word with a space in it, if you change nothing. ______

## Hand in

The sheet, your lines, and the test output.
