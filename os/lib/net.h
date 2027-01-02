/* net.h - the network for programs: finding computers, and streams. The datagrams below are the dos_net... calls of dos.h.

   A datagram may get lost, and two may overtake each other. A stream repairs that: what one side writes comes out at
   the other side complete and in order, or both learn that it did not. It works with small blocks, of which three may be
   under way before the first one is confirmed. net.c shows how. */
#ifndef NET_H
#define NET_H

#include <sys.h>

#define STREAM_BLOCK 243                         /* so many trytes in one block can everybody take */
#define STREAM_LARGE 354                         /* and so many a computer since 2027-01-01: a datagram is full then */
#define STREAM_SMALL 528                         /* most characters in one block when all of them lie between -364 and 364 */
#define STREAM_WINDOW 3                          /* most blocks under way in one direction. A power of three */
#define STREAM_BYTES 420                         /* most bytes in one block of stream_write_bytes */

struct stream {
    int  station;                                /* the other side */
    int  port;
    int  repeats;                                /* blocks that had to be sent again */

    /* the rest is for net.c */
    int  handle;                                 /* our port */
    int  own_handle;                             /* stream_open made it, so stream_close closes it */
    int  id;                                     /* both sides put it in every block of this conversation */
    int  sending;                                /* number of the block that goes out next */
    int  waiting;                                /* so many before it are not confirmed yet */
    int  block;                                  /* most trytes in a block that both sides can take */
    int  fast;                                   /* both know the packing and the sum of words */
    int  wait;                                   /* milliseconds, the patience of the clock, */
    int  runs;                                   /* 0: it begins with the next look at the time */
    int  alarm;                                  /* when it rings */
    int  tries;                                  /* and how often it has rung since the last ACK */
    int  hurried;                                /* they were sent again because the other side has asked for them */
    int  silent;                                 /* the block that went out last wants no ACK */
    int  refused;                                /* a block came while data was full */
    int  expected;                               /* number of the block that must come in next */
    int  ended;                                  /* we have said that nothing more comes from us */
    int  finished;                               /* the other side has said it */
    int  error;                                  /* once something is broken, it stays broken */
    int  have;                                   /* characters in the block that came last, and how many of them were read */
    int  taken;
    int  packed;                                 /* they lie in it three in two trytes, */
    int  loosened;                               /* or are in data already */
    char data[STREAM_SMALL];
    int  loose_have;                             /* the same for stream_read_bytes: what is unpacked already */
    int  loose_taken;
    char loose[STREAM_BYTES + 27];
    struct netmsg *in;                           /* where the next datagram goes, */
    struct netmsg *held;                         /* and the block that came last */
    struct netmsg room[2];
    struct netmsg out[STREAM_WINDOW];            /* block n is in n % STREAM_WINDOW until it is confirmed */
};

/* Errors: E_FAILED the other side does not answer (any more) or has broken off, E_NOTFOUND no program there has the port open,
   E_DENIED it is busy with somebody else, E_INTR this program is being ended. */
int  stream_open(struct stream *s, int station, int port);               /* 0, or an error */
int  stream_accept(struct stream *s, int handle, int milliseconds);      /* waits for a stream_open: 1, 0 nobody came */
/* Returns count, or an error, also one of an earlier write. Then the last blocks are still under way: they are looked after
   by every later call for this stream. Who wants to do something else for a long time calls stream_flush first. */
int  stream_write(struct stream *s, const void *from, int count);
int  stream_flush(struct stream *s);             /* waits until the other side has everything: 0, or an error */
int  stream_puts(struct stream *s, const char *text);
int  stream_read(struct stream *s, void *to, int most);  /* waits for at least one tryte; 0: the other side has ended */
/* The same for files and messages of bytes: 7 bytes travel in 4 trytes. It spares the wire and costs time. Other trytes arrive
   as well, but save nothing. Both sides must use these two for the same part of the conversation; stream_read_bytes gives
   E_DAMAGED for what the other one cannot have written. */
int  stream_write_bytes(struct stream *s, const void *from, int count);
int  stream_read_bytes(struct stream *s, void *to, int most);
int  stream_gets(struct stream *s, char *line, int size);        /* one line without its end: 1, or 0 when there is none */
int  stream_end(struct stream *s);               /* waits like stream_flush; nothing more to write; reading goes on */
void stream_abort(struct stream *s);             /* the other side gets an error instead of an end */
void stream_close(struct stream *s);

/* A computer that has answered. */
struct netstation {
    int  station;
    char name[17];                               /* "" when it has none */
};
int  net_look(struct netstation *found, int milliseconds);       /* room for NET_STATIONS; returns how many, in order */
int  net_find(const char *who);                  /* "2" or "ANNA": the station, E_NOTFOUND, E_FAILED without a cable */
int  net_plugged(void);                          /* our station number; 0 and a message when there is no cable */

#endif
