# Lab 4: UDP, ICMP and names

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes

Files: `code/udphear.c`, `code/udpsay.c`.

## 1. A postcard

On station 1 run `UDPHEAR`. On station 2 compile and run `UDPSAY 10.18.0.1 4000 hello`.

1. The answer: ______ What port did the answer come from? ______
2. Run it twice more. What does `UDPHEAR` show for the sender's port each time? ______ Is it the same? ______ Why does the sender not need a fixed one? ______
3. `UDPSAY 10.18.0.1 4001 hello`. The answer: ______ Who said it? ______
4. `UDPSAY 10.18.0.7 4000 hello`. The answer: ______ How long did you wait? ______ Why is this not the same as 3? ______

## 2. Names

5. `NSLOOKUP ANNA` (the name of your station 1): ______
6. `NSLOOKUP nobody`: ______ Name two different things that could be wrong. ______
7. `NSLOOKUP example.org`. Output: ______ The gateway is off. What does that mean for DNS? ______
8. `FRAMES`, then `PING nobody 1`, then `FRAMES`. How many frames did the unknown name cost, sent and received? ______ Compare with `PING ANNA 1` of lab 1. Can you explain the difference or the likeness? Say what you think and what you would read to find out (the function `collect` in `os/lib/net.c`). ______

## 3. ICMP

9. Name the three kinds of ICMP message that you have seen or caused in this lab or in lab 3. ______
10. Which of the three tells you "the program is not there", which "the computer is not there"? ______ Which of the two comes back, which does not? ______
11. Why must an ICMP error never be answered with an ICMP error? ______ Which rule of week 2 is the same? ______

## 4. Change the program

12. Change `UDPHEAR` so that it answers with the text it received, in capitals. Which lines change? ______ Write them. ______
13. Change `UDPSAY` so that it waits one second instead of three. Which number? ______ What does the output look like for station 7 now? ______

## Hand in

The sheet and the changed lines.
