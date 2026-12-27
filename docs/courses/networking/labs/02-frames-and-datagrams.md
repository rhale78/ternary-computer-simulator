# Lab 2: Frames and datagrams

**Kind:** Worksheet
**Level:** College.
**Time:** 120 minutes

Files: `code/dgecho.c`, `code/dgsay.c`, `code/dgflood.c`, `code/dgcount.c`, `code/frames.c`. Compile each on the machine where it runs (`cc name.c`).

## 1. Echo

On station 1 start `DGECHO` (it waits at port 100). On station 2 type `DGSAY 1 100 hello`.

1. The answer: ______ What did `DGECHO` do to the letters? ______
2. On station 1: which port number did the sender have? ______ Do it three times. Does the port change? ______ Why? ______
3. `DGSAY 1 101 anyone`. How many trytes has the answer? ______ Who sent it, and why is it empty? ______
4. `DGSAY 7 100 hello`. What happens, and why does it take longer than 3? ______

## 2. Everybody

Start `DGECHO` again on station 1 and type `DGSAY 0 100 hi-all` on station 2.

5. What did station 1 do? ______ Who is "station 0"? ______
6. Suppose a third computer had been on the wire: would it also have heard `hi-all`? ______ Say why, or say what you could not test. ______
7. Stop `DGECHO` with `DGSAY 1 100 stop`.

## 3. Lose some

On station 1: `DGCOUNT 8` (it does not look at its port for 8 seconds). During those seconds, on station 2: `DGFLOOD 1 100 20`. Afterwards `FRAMES` on both.

8. What did `DGCOUNT` say? ______ ______
9. How many frames did station 2 send? ______ How many of those did station 1 count as lost? ______
10. Did station 2 know? What did `DGFLOOD` say? ______
11. Repeat with `DGFLOOD 1 100 5`. What do you expect, and what happens? ______
12. Where were the datagrams lost, and in which order did the survivors come (first numbers or last)? ______ Look at the diagram of the lesson.

## 4. Think

13. A program wants "each datagram arrives". Name two things it has to add itself. ______
14. The kernel answers a datagram to a closed port with an empty datagram. Why must it **not** answer an empty datagram that way? ______

## Hand in

The sheet and the output of `DGCOUNT`.
