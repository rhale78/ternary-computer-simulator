# Quiz 3: weeks 5 and 6

**Kind:** Exam
**Level:** College.
**Time:** 15 minutes
**Points:** 8

1. TCP is different from UDP in that it... (1 point)
   - a) is faster
   - b) numbers the bytes, confirms them and sends again
   - c) has no ports
   - d) works without IP
2. In the handshake the client sends first... (1 point)
   - a) FIN
   - b) SYN
   - c) ACK
   - d) data
3. The state of the side that closed first, after the end, is... (1 point)
   - a) LISTEN
   - b) ESTABLISHED
   - c) TIME_WAIT
   - d) SYN_SENT
4. Three writes of 5, 5 and 7 bytes can be read as... (1 point)
   - a) always 3 reads
   - b) always 1 read
   - c) any number of reads: there are no messages in TCP
   - d) never fewer than 3
5. A server for one customer at a time, with a patience of 60 seconds, is held up by... (1 point)
   - a) a customer that is silent
   - b) a customer that sends too much
   - c) a customer that says QUIT
   - d) nothing
6. The best way to end a message in a protocol made of lines is... (1 point)
   - a) a line end
   - b) hoping the read gets it all
   - c) a closed connection
   - d) a timer
7. `tcp_gets` cuts a line that is too long. Why is that good? (1 point)
   - a) it keeps the program from writing past its buffer
   - b) it makes lines shorter
   - c) it saves power
   - d) it is not good
8. Which numbers in a received message may a server believe? (1 point)
   - a) lengths, if they are small
   - b) none: it checks each against what it reserved
   - c) all of them
   - d) the ones with the right sum
