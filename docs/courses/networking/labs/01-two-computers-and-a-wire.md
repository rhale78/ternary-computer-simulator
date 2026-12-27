# Lab 1: Two computers and a wire

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes

Files: `code/frames.c`. Two copies of TernarySim run on this computer, each with its own browser tab. Work in pairs: one student on each copy, or one student who switches tabs.

## 1. Put the two machines on one wire

1. Start the first copy as the guide says ([Start](../../../guide/start.md)). Start the second copy on **another port** and with **its own data folder** (the server options `--port` and `--data` of [the server page](../../../simulator/server.md)). The first copy cannot share its folder with the second.
2. In the first copy open **Settings**, **Network**, and choose **Be the switch**. The page tells you the port that the other copy needs.
3. In the second copy choose **Plug in**, enter that port, press **Plug in**. The page now says which station it is.
4. In both copies copy `frames.c` into the shared folder (drive `H:`), switch the machine on, and compile it: `cc frames.c`.

Leave the internet gateway **off**. Nothing in this course needs it.

1. Which copy is station 1? ______ Which number has the other? ______
2. What does the **Network** part of Settings show about the other copy and the counters? (Read the two lines under the choice.) ______

## 2. Look at the network

On both machines type `NET NAME` with a name of your own (ANNA, BERT). Then `NET`.

3. The output of `NET` on station 2: ______
4. What does the line "Frames: ... sent, ... received" count? ______

## 3. Count the cost of a ping

On station 2 type `FRAMES`. Then `PING 1 4`. Then `FRAMES` again.

5. Frames sent and received before: ______ ______ after: ______ ______
6. Four pings made how many frames each way? ______
7. The time of each ping (4 ms or so). How long does the wire need for a frame of 85 trytes (the book says)? ______ Why is the ping slower? ______

Now `PING ANNA 1` (in place of ANNA type the name you gave station 1) and `FRAMES`.

8. How many frames did it add each way? ______ Why one more than a ping by number? ______

## 4. What is not there

9. On station 2 type `PING 7 1`. What happens? ______ Station 7 does not exist: how does the output differ from a station that is there? ______
10. Look at the table of the frame in [network.md](../../../hardware/network.md#the-frame). Which tryte holds the station it comes from? ______ Who writes it? ______ What follows from that for a program that wants to pretend to be another station? ______

## Hand in

The sheet, and the two outputs of `FRAMES` around the ping.
