/* link.h - what the parts of LINK know about each other.

   main.c      the command line and the page that LINK alone shows
   port.c      the serial port itself: single trytes, and the short messages both sides exchange
   check.c     LINK TEST and LINK ECHO
   chat.c      LINK CHAT
   send.c      LINK SEND
   receive.c   LINK RECEIVE

   2026-12-26: LINK used to talk to the chip with __in and __out, without asking the kernel. Now it opens COM1 like any
   other program (os/kernel/serial.c), so TCP/IP and it cannot be on the line at once, and what comes waits in the queue
   of the kernel instead of the three places of the chip. The messages are the same as before: both versions understand
   each other. */
#ifndef LINK_H
#define LINK_H

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>
#include <conio.h>

#define PORT_CLOCK    103                  /* kHz */

#define USUAL_RATE    81                   /* cycles per trit */
#define FRAME         12                   /* trits per character */

#define UNPLUGGED     -1                   /* what line_cable() returns */
#define LOOPBACK      0
#define CONNECTED     1

#define SILENT        -20000               /* no tryte has this value */
#define CANCELLED     -20001               /* Esc or Ctrl+C here */
#define DAMAGED       -20002               /* the chip has lost something, or the check was wrong */

/* The first tryte of a message. The second is a number, the third makes the sum of all three 0. */
#define SAY_ASK       9001                 /* sender: do you want block n? */
#define SAY_GO        9002                 /* receiver: yes, send it now */
#define SAY_OK        9003                 /* receiver: I have block n; the next one may follow at once */
#define SAY_AGAIN     9004                 /* receiver: block n was damaged */
#define SAY_STOP      9005                 /* either: it is over */
#define SAY_BYE       9006                 /* sender: I have heard your last OK */
#define SAY_HELLO     9007                 /* test: are you there, ECHO? */
#define SAY_BLOCK     9009                 /* not a message: number, length, data and a check word follow */

#define BLOCK         243                  /* most data trytes in a block */
#define NUMBERS       6561                 /* blocks are counted modulo this */
#define TICK          10                   /* milliseconds */
#define SECOND        5000000              /* cycles */
/* A machine without a speed limit can be a hundred times faster than the other one. So nobody who waits awake may lose
   patience quickly: what is long here may be a moment there. */
#define PATIENT       (8 * SECOND)
#define HOLD_ON       (SECOND / 2)         /* 2026-12-26, was 20 ms: in a block that is not given up there is never a gap this
                                              long, whatever else both computers do at the time */

/* port.c */
int  now(void);                            /* clock cycles; only differences mean something */
int  line_open(int in_chip);               /* nothing waiting, errors forgotten. 0: somebody else has the port, and it has said so */
int  line_user(char *name);                /* 1 when somebody has the port; name needs 18 trytes */
int  line_cable(void);
int  line_waiting(void);                   /* 1 when line_get() has something at once */
void line_put(int tryte);                  /* goes out with line_push(), or when somebody listens */
void line_push(void);
void line_send(const char *data, int count);
int  line_get(int cycles);                 /* waits that long at most; SILENT, also after Esc; DAMAGED after a loss */
extern int line_wanted;                    /* so many are still to come. line_get() waits for them together, or 10 ms */
int  line_errors(int *lost);               /* damaged ones since the last time, and lost ones */
void line_flush(void);                     /* throws away what comes until it is quiet */
void line_say(int word, int number);
int  line_hear(int *number, int ticks);    /* the next message, asleep in between; SILENT, CANCELLED */
int  line_second(int word, int *number);   /* the rest of a message whose first tryte is there; 0 when damaged */
int  line_ready(const char *command);      /* 1 when a cable is plugged in; else says what is missing */
int  cancelled(void);
int  check_step(int check, int tryte);

int  link_test(int in_chip);
int  link_echo(void);
int  link_chat(void);
int  link_send(const char *path);
int  link_receive(const char *folder);

#endif
