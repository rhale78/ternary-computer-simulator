# Lab 5: TCP, a telephone call

**Kind:** Worksheet
**Level:** College.
**Time:** 120 minutes

Files: `code/store.c`, `code/tcpcall.c`, `code/burst.c`, `code/burstsink.c`.

## 1. A call

On station 1: `STORE 2 &` (it takes two customers; the `&` leaves the prompt free for `NETSTAT`). On station 2: `TCPCALL 10.18.0.1 7000 SET+color+blue GET+color GET+size LIST QUIT`.

1. The output of `TCPCALL`: ______
2. In the output the state is shown twice. What are the two states? ______ Which are missing between them, and why can a program not show them? ______
3. On station 1 type `NETSTAT` while `STORE` waits. What does the line say? ______
4. On station 2 `NETSTAT` after the call. What state does the connection have? ______ And on station 1? ______ What does that state say about who closed first? ______

## 2. Lost and kept

Compile `burstsink.c` (station 1) and `burst.c` (station 2). On station 1 run `BURSTSINK`. On station 2: `BURST SEND 10.18.0.1 300`.

5. How many bytes did the sink read in all? ______ In how many reads? ______
6. The sink read nothing for the first three seconds. Where were the bytes meanwhile? ______ What would have happened to the sender with far more bytes than fit there? ______
7. Compare with lab 2 part 3: 20 datagrams, ___ arrived. Why can TCP keep everything and UDP not? ______

## 3. Not messages

8. On station 1 `BURST SERVE`; on station 2 `BURST READ 10.18.0.1`. How many writes did the server make, how many reads came? ______ ______
9. Repeat with `BURST SEND 10.18.0.1 20` and `BURSTSINK`. How many reads for 20 writes? ______ Did you get the same numbers as your neighbour? ______ Why? ______
10. A client wants to send "temperature 21" as one message. Write down two ways to make the end of the message known to the server. ______

## 4. A closer look

11. `tcp_close` returns 0 "when everything has arrived there". `tcp_abort` breaks off. When would a program use `tcp_abort`? ______
12. TIME_WAIT keeps the port busy for a while. What goes wrong if the last ACK is lost and there is no TIME_WAIT? ______

## Hand in

The sheet and the output of the call.
