# Lab 3: Addresses and IP

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes

Files: `code/ipsum.c`. Both machines on the wire; the gateway off.

## 1. Whose address is it?

On both stations type `IPCONFIG`.

1. Addresses of station 1 and 2: ______ ______ Mask: ______
2. How many houses has the street 10.18.0.0/24 (as a number of host bits and as a count)? ______ How many of them can be stations here? ______
3. What is at 10.18.0.254? ______ Is it on? ______ How can you tell without trying? ______
4. What does `PING 127.0.0.1 2` do? Is a cable needed? ______

## 2. The way

5. `TRACERT 10.18.0.1` from station 2. How many hops, how long? ______
6. `TRACERT 127.0.0.1`. How many hops? ______ Why does the time look the same as in 5? ______ (Think about who answers.)
7. `PING 10.18.0.7 1`. The output: ______ Why no error message? ______ (Week 4 shows a case where an error does come back.)

## 3. The check sum

Compile `IPSUM`. Run it on the header words (hex) `4500 0073 0000 4000 4011 0000 c0a8 0001 c0a8 00c7`.

8. The three lines of output: ______ ______ ______
9. Now put the sum into the sixth word and run it again. The last line: ______ What does that tell you about a header whose sum is right? ______
10. Change one word, for example `0073` to `0074`, with the right sum from step 8 still in place. The last line: ______ What would a receiver do with this header? ______
11. Open `ipsum.c`. The line `sum = sum % 65536 + sum / 65536;` could be written `(sum & 65535) + (sum >> 16)` on a binary machine. Why not here? ______ What would `sum >> 16` do on the TERN-1? (Look up the shift operators in [Tern C](../../../toolchain/tern-c.md).) ______

## 4. Frame or datagram

12. An IP datagram travels from port 4 to port 4 inside a datagram of the TERN-1, and that inside a frame. Write the three headers in the order they appear on the wire, first to last. ______
13. How many bytes of an IP datagram fit in a datagram of 359 trytes, if 7 bytes take 4 trytes? ______ How does that compare with the 576 bytes that the spec allows? ______ Give your arithmetic.

## Hand in

The sheet.
