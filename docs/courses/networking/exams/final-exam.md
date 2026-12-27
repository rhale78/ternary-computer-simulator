# Final exam: networking

**Kind:** Exam
**Level:** College.
**Time:** 120 minutes
**Points:** 100

You may use your lab sheets and the pages named in the course. No machine.

1. A frame has four parts. Name them and say who makes each. (4 points)

   ______

2. Station 2 sends 20 numbered datagrams to a port on station 1 whose program does not read for a while. (8 points)
   - a) How many are there to be read afterwards, and which? ______
   - b) What did the sender hear about the others? ______
   - c) Name the three places where a datagram can be lost, in the order it meets them. ______

3. `PING ANNA 1` made more frames than `PING 1 1`. Explain, and say what a program can do to avoid the extra cost. (6 points)

   ______

4. An IP datagram travels inside a datagram inside a frame. Draw the three headers in order, and say what each adds. (8 points)

   ______

5. The header words are `4500 0073 0000 4000 4011 0000 c0a8 0001 c0a8 00c7`. Explain how the check sum is made, say what `IPSUM` printed, and what a receiver does with a header whose sum is wrong. (8 points)

   ______

6. Why does `sum >> 16` not work as in C on a binary machine? What is written instead? (4 points)

   ______

7. A UDP datagram goes to a port nobody has, and one goes to a station that does not exist. Compare what the sender sees, and say why. (8 points)

   ______

8. Draw the handshake of a TCP call and name the states of both sides from the start to the end. (8 points)

   ______

9. Twenty datagrams lost eleven; 3,000 bytes over TCP lost none. Say what TCP does that makes the difference, in three points. (6 points)

   ______

10. Three writes of 5, 5 and 7 bytes were read in 3 reads once, and 20 writes in 1 read another time. Say what that means for the design of a protocol, and give two ways to mark where a message ends. (8 points)

    ______

11. `STORE` serves one customer at a time. (8 points)
    - a) What happens to a second customer while the first is silent? ______
    - b) Name the number that limits it, and write the one line that makes it 3 seconds. ______
    - c) Name two numbers from outside that `STORE` checks before it copies. ______

12. Write the request that fetches `/about.htm` from a web server by hand, and describe the parts of the answer. Say what `Content-Length` and `HEAD` are for. (6 points)

    ______

13. Say why a request for `/../secret.txt` gives the same answer as a page that does not exist, and why `path_inside` lists what is good. (6 points)

    ______

14. `FTPD` says "any password will do", and `TELNETD` gives a prompt. Say three things that somebody on the wire could do, one thing that could be done without encryption, and what that would not protect against. (6 points)

    ______

15. Binary comparison. Give one place in this course where the ternary machine pays a price for speaking the Internet, one place where it saves a trouble that binary programmers have, and one place where it makes no difference. (6 points)

    ______
