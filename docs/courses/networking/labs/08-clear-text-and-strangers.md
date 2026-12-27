# Lab 8: Clear text and strangers

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes

Files: `code/tcpcall.c`, `code/dgecho.c`, `code/web/`. Both machines on the wire; the gateway off. The folder `H:\WEB` of lab 7 is on station 1.

## 1. A server that is honest

On station 1 type `FTPD H:\WEB &`. On station 2 run `TCPCALL 10.18.0.1 21 USER+ann PASS+secret1234 PWD QUIT`.

1. What does the server say after `USER ann`? ______
2. What does it say after `PASS secret1234`? ______ Is the password checked? ______
3. Who on the wire could read `secret1234`? ______ (Say who could and who could not, on this network and on a real one.)

## 2. A prompt for everybody

On station 1 type `TELNETD &`. On station 2: `TCPCALL 10.18.0.1 23 ver ver ver ver`.

4. What did the server say first? ______
5. Some of the replies are the version line of TernDOS. Which of the four? ______ Why does it come late? ______ (Think about week 5.)
6. What could a person do with this prompt on station 1? Name three things that are bad, using only what you saw. ______
7. End `TELNETD`: on station 1 find its number with `PS` and type `KILL` and the number. Check with `NETSTAT` that its port is closed. ______

## 3. Everybody

On station 1 run `DGECHO`. On station 2: `DGSAY 0 100 pw-is-1234`.

8. What did station 1 print? ______ Was the datagram for station 1? ______ What does that mean for a message that is "private"? ______

## 4. Design

Choose one of `HTTPD`, `FTPD`, `TELNETD`.

9. Write down three things an attacker on the same wire could do. ______
10. Name one thing that could be done without encryption to make it better (a password, a list of allowed stations, a time limit) and say what it would **not** protect against. ______
11. Name one thing that would need encryption and say why. ______ (The public version of this machine has none; do not write one.)
12. In the lesson of week 6 we said "check every length and number from outside". Name one place in this lab where a missing check would hurt. ______

## Hand in

The sheet.
