/* inet.h - TCP/IP for programs: addresses, names, single datagrams (UDP) and connections (TCP).

       static struct tcp t;
       char ip[4];
       if (inet_resolve("ANNA", ip) == 0 && tcp_connect(&t, ip, 80, 5000) == 0) {
           tcp_puts(&t, "GET / HTTP/1.0\r\n\r\n");
           while ((n = tcp_read(&t, buffer, 500)) > 0) { ... }
           tcp_close(&t);
       }

   Station n of the simulated network has the address 10.18.0.n, and 127.0.0.1 is this computer itself, also without a cable.
   An address is 4 bytes. All data are bytes, one in each tryte; anything else is refused with E_INVALID. */
#ifndef INET_H
#define INET_H

#include <sys.h>
#include <stdio.h>
#include <binary.h>

/* Errors, besides those of sys.h. inet_error() has words for all of them. */
#define INET_TIMEOUT     -41           /* no answer in time */
#define INET_REFUSED     -42           /* nobody listens at that port */
#define INET_RESET       -43           /* the other side has broken off */
#define INET_UNREACHABLE -44           /* there is no way to that address, or it does not exist */
#define INET_PROHIBITED  -45           /* the gateway does not allow it */
#define INET_SHUT        -47           /* the same, or nobody answers there: for TCP the gateway does not say which */
#define INET_NONAME      -46           /* nobody has that name */
const char *inet_error(int error);

/* --- addresses and names --- */
int   inet_address(const char *text, char *ip);  /* "10.18.0.2": 1, or 0 when that is no address */
char *inet_text(const char *ip, char *text);     /* the way back; text has room for 16 characters */
int   inet_own_to(char *ip, const char *to);     /* the address we have for somebody at to: on the network, the serial line or 127.0.0.1 */
int   inet_on_line(const char *ip);              /* is it one of those of the serial line, 10.18.1.0 to 10.18.1.3? */
int   inet_own(char *ip);                        /* our address: 1, or 0 and 127.0.0.1 when there is no cable */
int   inet_resolve(const char *name, char *ip);  /* an address, LOCALHOST, a station by number or name, or with a point in it
                                                    a name of the Internet, which the gateway looks up. 0 or an error */
int   inet_ask(const char *name, char *ip);      /* only the last of these */

/* A program that wants to end a waiting early sets this. It is asked about ten times a second while inet_ask() or a function
   for TCP waits; when it returns 1, that function ends with E_INTR, and a connection is broken then. */
extern int (*inet_break)(void);

int   inet_plugged(const char *ip);              /* 1, or 0 and a message on stderr: there is no cable, and ip needs one */

/* --- is it there? --- (ICMP) Sends INET_ECHO bytes to ip and waits for them to come back. handle comes from
   dos_inetopen(INET_ICMP, 0, NULL, 0), number is 0 to 65535 and different each time, ttl says how many computers may pass
   it on. The answer is the time in milliseconds, or an error; then m->error is what ICMP said (256 * type + code, 11 * 256:
   ttl was too small) or 0, and m->ip who said it. */
#define INET_ECHO 32
int   inet_echo(int handle, const char *ip, int number, int ttl, int milliseconds, struct inetmsg *m);

/* --- UDP --- One message is one datagram. It arrives whole or not at all, and nobody says which. */
int   udp_open(int port);                        /* 0: any. A handle, or an error; dos_close is the same as udp_close */
int   udp_send(int handle, const char *ip, int port, const void *data, int count);       /* at most INET_BLOCK bytes */
int   udp_receive(int handle, char *ip, int *port, void *to, int most, int milliseconds);
                                                 /* how many bytes; what does not fit is lost. An error may come from an earlier
                                                    udp_send, then ip and port are where that went. INET_TIMEOUT: nothing came */
void  udp_close(int handle);

/* --- TCP --- A connection: what one side writes comes out at the other one complete and in order, or both learn that it
   did not. The work is done inside these functions, so call one of them now and then while a connection is open;
   tcp_wait(t, 0) will do. A struct tcp is large: make it static or take it from malloc(). */
#define TCP_ROOM 4288                            /* bytes that may be on their way: 8 full segments */
#define TCP_GAPS 4

struct tcp {
    int  handle;
    int  state;                                  /* TCP_... of sys.h */
    char ip[4];                                  /* the other side */
    int  port;
    int  patience;                               /* you may set it: how long tcp_read and tcp_write wait, -1 for ever */
    int  error;                                  /* once something is broken, it stays broken */

    /* to look at: what the connection has done */
    int  segments;                               /* sent */
    int  repeats;                                /* and sent once more */
    int  late;                                   /* received before something that belongs in front of it */
    int  round_trip;                             /* milliseconds, smoothed; 0 while it is not known */

    /* the rest is for inettcp.c. Places in the stream are counted from the first number of each side. */
    int  first[2];                               /* our first number, as in binary.h: the lower half, then the upper one */
    int  acked, next, high, end;                 /* all before is confirmed; goes out next; highest so far; written by the program */
    int  ending, ended;                          /* our FIN is wanted; and confirmed */
    int  window, window_from, window_ack;        /* what the other side has room for, and which segment said so */
    int  most;                                   /* bytes in one segment */
    int  congestion, threshold, again, recover;  /* how much the network seems to bear */
    int  hole;                                   /* a lost segment has to go out at once */
    int  timeout, variation, ticking, alarm, tries;
    int  timed, timed_at;
    int  last_sent;

    int  their_first[2];
    int  wanted, taken, told;                    /* the next we need; the next the program reads; the end of the window we told */
    int  fin_at;                                 /* where their stream ends, or -1 */
    int  owed;                                   /* they are waiting for an ACK */
    int  gaps;                                   /* pieces that came too early: */
    int  gap_from[TCP_GAPS], gap_to[TCP_GAPS];
    char out[TCP_ROOM];
    char in[TCP_ROOM];
    struct inetmsg m;
};

int  tcp_connect(struct tcp *t, const char *ip, int port, int milliseconds);     /* 0 or an error */
int  tcp_listen(int port);                       /* a handle for tcp_accept and dos_close, or an error */
int  tcp_accept(int listener, struct tcp *t, int milliseconds);  /* 1: t is connected with somebody, 0: nobody came */
int  tcp_read(struct tcp *t, void *to, int most);        /* waits for at least one byte; 0: the other side has ended */
int  tcp_write(struct tcp *t, const void *from, int count);      /* count or an error. All was sent when it returns, but only
                                                    tcp_end tells whether it has arrived */
int  tcp_puts(struct tcp *t, const char *text);
int  tcp_gets(struct tcp *t, char *line, int size);      /* a line without its \r\n: 1, or 0 when there is none. What is longer
                                                    than size is cut */
int  tcp_wait(struct tcp *t, int milliseconds);  /* 1 as soon as tcp_read would not have to wait, 0 when the time is over */
int  tcp_flush(struct tcp *t);                   /* waits until all that was written has arrived: 0 or an error */
int  tcp_end(struct tcp *t);                     /* nothing more to write, and all has arrived; reading goes on */
int  tcp_close(struct tcp *t);                   /* ends in order: 0 when everything has arrived there */
void tcp_abort(struct tcp *t);                   /* breaks off: the other side gets an error instead of an end */
const char *tcp_state(int state);                /* "ESTABLISHED" */

/* --- files over a connection --- A file here has trytes, the Internet has bytes. */
#define INET_BYTES 0                             /* each tryte is a byte, or it cannot be sent: E_INVALID */
#define INET_TEXT  1                             /* characters, as UTF-8 */
#define INET_LINES 2                             /* the same, and lines end with \r\n on the way */
#define INET_TRYTES 3                            /* any tryte, as two bytes, the lower one first: as in an .EXE outside the machine */
int  inet_kind(const char *name);                /* INET_TEXT for .TXT .C .H .HTM and the like, INET_TRYTES for .LIB, else INET_BYTES */
int  inet_encode(char *to, const char *from, int count, int how);       /* bytes, at most 3 for each; or E_INVALID */
int  inet_measure(FILE *f, int how);             /* how many bytes tcp_put would send; then f is at its start again */
/* What comes from outside, in pieces of any length, into a file. */
struct inettake {
    struct bintext job;
    FILE *file;
    int  how;
    int  waiting;                                /* bytes of half a character, in held */
    int  cr;                                     /* a \r whose \n may still come */
    int  all;                                    /* trytes in the file */
    char held[500];
};
void inet_take_start(struct inettake *k, FILE *f, int how);
int  inet_take(struct inettake *k, const char *bytes, int count, int last);        /* 0, or an error; last 1: that was all */
int  tcp_put(struct tcp *t, FILE *f, int how);   /* sends the rest of f: how many bytes, or an error */
int  tcp_take(struct tcp *t, FILE *f, int how);  /* writes all that comes until the end into f: how many trytes, or an error */

#endif
