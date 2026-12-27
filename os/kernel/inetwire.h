/* inetwire.h - reading and writing IPv4 datagrams. No other part of the kernel is needed for that, so it can be tested alone. */
#ifndef INETWIRE_H
#define INETWIRE_H

#define MTU        576      /* the longest datagram, header included */
#define IPHEAD     20
#define ROOM       640      /* what the 359 trytes of a frame can unpack to, 626, and two groups more */

#define P_ICMP     1
#define P_TCP      6
#define P_UDP      17

#define T_FIN      1        /* flags in the 14th byte of a TCP header */
#define T_SYN      2
#define T_RST      4
#define T_PSH      8
#define T_ACK      16

/* What wire_read() says */
#define WIRE_GOOD     0
#define WIRE_LENGTH   1     /* a length that cannot be true */
#define WIRE_VERSION  2
#define WIRE_SUM      3
#define WIRE_FRAGMENT 4
#define WIRE_LONG     5     /* everything is right, but it is longer than MTU */

/* Where a datagram has to go: the number of a station, 0 for everybody, or one of these */
#define WAY_SELF    -1
#define WAY_NOWHERE -2
#define GATEWAY     14

struct heard {              /* a datagram that has been read */
    char *from, *to;        /* the addresses, 4 bytes each */
    int protocol, ttl;
    char *body;             /* the ICMP, UDP or TCP part */
    int length;             /* and its length; what stands behind it is not meant */
};

int  wire_unpack(char *to, char *from, int count);
int  wire_pack(char *to, char *from, int count);
int  wire_sum(int sum, char *p, int count);
int  wire_fold(int sum);
int  wire_read(char *d, int count, struct heard *h);
void wire_head(char *d, char *from, char *to, int protocol, int ttl, int id, int length);
void wire_seal(char *from, char *to, int protocol, char *body, int length);
int  wire_get(char *p);
void wire_put(char *p, int value);
int  wire_way(char *to, int own);
int  wire_fits(char *from, int station);

#endif
