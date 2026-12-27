# Quiz 2: weeks 3 and 4

**Kind:** Exam
**Level:** College.
**Time:** 15 minutes
**Points:** 8

1. Which address is station 5 of the network? (1 point)
   - a) 10.18.0.5
   - b) 127.0.0.5
   - c) 10.18.5.0
   - d) 5.0.0.10
2. What is 127.0.0.1? (1 point)
   - a) the gateway
   - b) this computer itself
   - c) everybody
   - d) station 127
3. An IP datagram travels as the data of a datagram of the TERN-1 from... (1 point)
   - a) port 80 to port 80
   - b) port 4 to port 4
   - c) port 1 to port 1
   - d) port 0 to port 0
4. A header sum is right when the words with the sum in them, added with their carries, give... (1 point)
   - a) ffff, which turned round is 0000
   - b) 1234
   - c) the length of the header
   - d) 0001
5. Why can `sum >> 16` not be used to cut the carry on the TERN-1? (1 point)
   - a) a shift here moves trits, not bits
   - b) `>>` is not in the language
   - c) sums are always small
   - d) it is too slow
6. A UDP datagram to a port that nobody has gets... (1 point)
   - a) nothing
   - b) a note back from the kernel: nobody listens
   - c) a reset
   - d) a retry
7. `NSLOOKUP example.org` printed `no answer`. A good explanation in this course: (1 point)
   - a) the gateway is off, so no name service answers
   - b) example.org does not exist
   - c) the name is too long
   - d) UDP is broken
8. Which is true of ICMP errors? (1 point)
   - a) they are answered with an ICMP error
   - b) they are never answered with an ICMP error
   - c) they are sent with TCP
   - d) they need a password
