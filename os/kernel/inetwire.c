/* inetwire.c - IPv4 datagrams as bytes: packing, check sums, and looking whether a datagram is what it says.
 *
 * Bytes are loose, one in each tryte. Everything that arrives was written by somebody else, so no length in it is believed
 * before it has been compared with what has really come. docs/spec/13-internet.md is the contract, and
 * tests/shared/inet-cases.json has examples of everything. */
#include "inetwire.h"

#define CODES 19683
#define END   16384         /* marks of the packing `bytes`, docs/spec/09-packed-text.md */

/* ---------------------------------------------------------------- 7 bytes in 4 trytes */

/* Takes `n` trytes of a group, the others count as 0. Returns 0 when one of them is a mark or damaged. */
static int take_group(char *to, char *from, int n)
{
    int p[4];
    for (int i = 0; i < 4; i++) {
        int code = i >= n ? 1 : from[i] < 0 ? from[i] + CODES : from[i];
        if (code == 0 || code > END) {
            return 0;
        }
        p[i] = code - 1;
    }
    to[0] = p[0] / 64;
    to[1] = p[0] % 64 * 4 + p[1] / 4096;
    to[2] = p[1] / 16 % 256;
    to[3] = p[1] % 16 * 16 + p[2] / 1024;
    to[4] = p[2] / 4 % 256;
    to[5] = p[2] % 4 * 64 + p[3] / 256;
    to[6] = p[3] % 256;
    return 1;
}

/* The bytes of a frame. `to` needs ROOM trytes. Returns how many there are, or -1 when this is no such packing. */
int wire_unpack(char *to, char *from, int count)
{
    char *start = to;
    int rest;                                   /* bytes in the last group, when it is not a whole one */
    int half;                                   /* and its trytes */
    if (count < 1) {
        return -1;
    }
    rest = from[count - 1] < 0 ? from[count - 1] + CODES : from[count - 1];
    if (rest != 0) {
        rest -= END;
        if (rest < 1 || rest > 6) {
            return -1;                          /* the end is missing */
        }
    }
    half = (8 * rest + 13) / 14;
    count -= 1 + half;
    if (count < 0 || count % 4) {
        return -1;
    }
    for (; count > 0; count -= 4) {
        if (!take_group(to, from, 4)) {
            return -1;
        }
        to += 7;
        from += 4;
    }
    if (rest) {
        if (!take_group(to, from, half)) {
            return -1;
        }
        for (int i = rest; i < 7; i++) {
            if (to[i]) {
                return -1;                      /* something stands behind the end */
            }
        }
    }
    return to - start + rest;
}

/* The way back. `to` needs 4 trytes for every 7 bytes that have begun, and one for the end; behind `from` up to 6 trytes
   must be free, they are cleared. Returns the number of trytes. */
int wire_pack(char *to, char *from, int count)
{
    char *start = to;
    for (int i = 0; i < 6; i++) {
        from[count + i] = 0;
    }
    while (count > 0) {
        to[0] = 1 + from[0] * 64 + from[1] / 4; /* codes above 9841 become negative trytes by themselves */
        to[1] = 1 + from[1] % 4 * 4096 + from[2] * 16 + from[3] / 16;
        to[2] = 1 + from[3] % 16 * 1024 + from[4] * 4 + from[5] / 64;
        to[3] = 1 + from[5] % 64 * 256 + from[6];
        if (count < 7) {
            to += (8 * count + 13) / 14;
            *to++ = END + count;
            return to - start;
        }
        to += 4;
        from += 7;
        count -= 7;
    }
    *to++ = 0;
    return to - start;
}

/* ---------------------------------------------------------------- numbers of two bytes, and the check sum */

int wire_get(char *p)
{
    return p[0] * 256 + p[1];
}

void wire_put(char *p, int value)
{
    p[0] = value / 256;
    p[1] = value % 256;
}

/* Adds pairs of bytes. The carry waits until wire_fold(): 5,000 bytes fit into a word before that. */
int wire_sum(int sum, char *p, int count)
{
    int high = 0;
    char *end = p + count - 1;
    while (p < end) {
        high += p[0];
        sum += p[1];
        p += 2;
    }
    if (p == end) {
        high += *p;
    }
    return sum + high * 256;
}

/* What runs over at the top comes in again at the bottom; then every bit is turned round. 0 when the sum in it is right. */
int wire_fold(int sum)
{
    while (sum > 65535) {
        sum = sum % 65536 + sum / 65536;
    }
    return 65535 - sum;
}

/* UDP and TCP also add the addresses, so that a datagram for somebody else is noticed. */
static int body_sum(char *from, char *to, int protocol, char *body, int length)
{
    int sum = 0;
    if (protocol != P_ICMP) {
        sum = wire_sum(wire_sum(protocol + length, from, 4), to, 4);
    }
    return wire_fold(wire_sum(sum, body, length));
}

/* ---------------------------------------------------------------- reading */

static int read_body(struct heard *h)
{
    char *b = h->body;
    int n = h->length;
    if (h->protocol == P_ICMP) {
        return n < 8 ? WIRE_LENGTH : body_sum(h->from, h->to, P_ICMP, b, n) ? WIRE_SUM : WIRE_GOOD;
    }
    if (h->protocol == P_UDP) {
        if (n < 8 || wire_get(b + 4) < 8 || wire_get(b + 4) > n) {
            return WIRE_LENGTH;
        }
        h->length = n = wire_get(b + 4);
        if (wire_get(b + 6) == 0) {
            return WIRE_GOOD;                   /* the sender has not made a sum */
        }
        return body_sum(h->from, h->to, P_UDP, b, n) ? WIRE_SUM : WIRE_GOOD;
    }
    if (h->protocol == P_TCP) {
        if (n < 20 || b[12] / 16 < 5 || b[12] / 16 * 4 > n) {
            return WIRE_LENGTH;
        }
        return body_sum(h->from, h->to, P_TCP, b, n) ? WIRE_SUM : WIRE_GOOD;
    }
    return WIRE_GOOD;
}

int wire_read(char *d, int count, struct heard *h)
{
    int head;
    int total;
    int result;
    if (count < 1) {
        return WIRE_LENGTH;
    }
    if (d[0] / 16 != 4) {
        return WIRE_VERSION;
    }
    if (count < IPHEAD) {
        return WIRE_LENGTH;
    }
    head = d[0] % 16 * 4;
    total = wire_get(d + 2);
    if (head < IPHEAD || total < head || total > count) {
        return WIRE_LENGTH;
    }
    if (wire_fold(wire_sum(0, d, head))) {
        return WIRE_SUM;
    }
    if (wire_get(d + 6) % 16384) {              /* more is to come, or this is not the beginning */
        return WIRE_FRAGMENT;
    }
    h->ttl = d[8];
    h->protocol = d[9];
    h->from = d + 12;
    h->to = d + 16;
    h->body = d + head;
    h->length = total - head;
    result = read_body(h);
    return result == WIRE_GOOD && total > MTU ? WIRE_LONG : result;
}

/* ---------------------------------------------------------------- writing */

/* The header in front of `length` bytes. */
void wire_head(char *d, char *from, char *to, int protocol, int ttl, int id, int length)
{
    d[0] = 69;                                  /* version 4, 5 words of 4 bytes */
    d[1] = 0;
    wire_put(d + 2, IPHEAD + length);
    wire_put(d + 4, id);
    wire_put(d + 6, 16384);                     /* must not be cut */
    d[8] = ttl;
    d[9] = protocol;
    wire_put(d + 10, 0);
    for (int i = 0; i < 4; i++) {
        d[12 + i] = from[i];
        d[16 + i] = to[i];
    }
    wire_put(d + 10, wire_fold(wire_sum(0, d, IPHEAD)));
}

/* Puts the check sum into an ICMP, UDP or TCP part. */
void wire_seal(char *from, char *to, int protocol, char *body, int length)
{
    int at = protocol == P_ICMP ? 2 : protocol == P_UDP ? 6 : 16;
    int sum;
    wire_put(body + at, 0);
    sum = body_sum(from, to, protocol, body, length);
    wire_put(body + at, sum == 0 && protocol == P_UDP ? 65535 : sum);       /* 0 would mean: no sum */
}

/* ---------------------------------------------------------------- addresses */

static int in_our_net(char *a)
{
    return a[0] == 10 && a[1] == 18 && a[2] == 0;
}

/* `own` is our station number, 0 without a cable. */
int wire_way(char *to, int own)
{
    if (to[0] == 127) {
        return WAY_SELF;
    }
    if (to[0] == 255 && to[1] == 255 && to[2] == 255 && to[3] == 255) {
        return 0;
    }
    if (to[0] == 0 || to[0] >= 224) {
        return WAY_NOWHERE;
    }
    if (!in_our_net(to)) {
        return GATEWAY;
    }
    if (to[3] == own && own > 0) {
        return WAY_SELF;
    }
    return to[3] == 255 ? 0 : to[3] == 254 ? GATEWAY : to[3] >= 1 && to[3] < GATEWAY ? to[3] : WAY_NOWHERE;
}

/* May a datagram that this station has sent have this source address? */
int wire_fits(char *from, int station)
{
    if (in_our_net(from)) {
        return from[3] == (station == GATEWAY ? 254 : station);
    }
    return station == GATEWAY && from[0] != 0 && from[0] != 127 && from[0] < 224;
}
