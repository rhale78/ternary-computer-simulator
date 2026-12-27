/* inettcp.c - TCP (inet.h): RFC 793 with what experience has added, RFC 5681 (congestion), 6298 (the clock), 6582 (several
 * losses at once) and 5961 (forged segments).
 *
 * Each side numbers its bytes. The SYN that opens the connection and the FIN that ends it have a number, too. The first
 * number is drawn at random and has 32 bits; here all numbers are counted from it, as ordinary ints: 0 is the SYN, 1 the
 * first byte. rebase() keeps them small.
 *
 *      what we send:      acked ......... next ......... end          and `high`, how far next has ever been
 *                         on its way      waits
 *      what we get:       taken ......... wanted ....... told
 *                         for the program  room, with pieces that came too early
 *
 * Byte number n lies at n % TCP_ROOM in its buffer. Nothing works in the background: step() sends what may be sent, waits
 * for a segment or for the alarm, and deals with it. Every function that has to wait calls it. */
#include <inet.h>
#include <binary.h>
#include <dos.h>
#include <string.h>
#include "internal.h"

#define HEAD       20
#define FIN        1
#define SYN        2
#define RST        4
#define PSH        8
#define ACK        16

#define FIRST_TIMEOUT 1000             /* milliseconds, until the first round trip has been measured */
#define SHORT_TIMEOUT 300
#define LONG_TIMEOUT  16000
#define TRIES      9                   /* the same segment without any answer: about a minute and a half */
#define PATIENCE   60000               /* what tcp_connect sets; programs may change it */
#define FAREWELL   5000                /* how long tcp_close waits for the FIN of the other side */
#define HANDSHAKE  5000                /* and tcp_accept for the end of the handshake */
#ifndef REBASE
#define REBASE     50000000            /* bytes, before the numbers are counted from a later one */
#endif
#define FAR        100000000           /* what is further away is not looked at closely */

const char *tcp_state(int state)
{
    static const char *names[] = { "CLOSED", "LISTEN", "SYN_SENT", "SYN_RECEIVED", "ESTABLISHED", "FIN_WAIT_1", "FIN_WAIT_2",
        "CLOSE_WAIT", "CLOSING", "LAST_ACK", "TIME_WAIT" };
    return state >= 0 && state <= TCP_TIME_WAIT ? names[state] : "?";
}

/* ---------------------------------------------------------------- numbers on the wire */

static int two(const char *p)
{
    return p[0] * 256 + p[1];
}

static void put_two(char *p, int n)
{
    p[0] = n / 256;
    p[1] = n % 256;
}

static void put_number(char *p, const int *first, int n)
{
    int low = first[0] + n % 65536;
    put_two(p + 2, low % 65536);
    put_two(p, (first[1] + n / 65536 + low / 65536) % 65536);
}

/* The distance from the first number, forward or backward, whichever is shorter; both ways not more than FAR. `near` is a
   number we are sure of. */
static int number(const char *p, const int *first, int near)
{
    int low = two(p + 2) - first[0] - near % 65536;
    int high = two(p) - first[1] - near / 65536;
    while (low < 0) {
        low += 65536;
        high--;
    }
    high = (high % 65536 + 65536) % 65536;
    if (high >= 32768) {
        high -= 65536;
    }
    return high > FAR / 65536 ? near + FAR : high < -FAR / 65536 ? near - FAR : near + high * 65536 + low;
}

/* After that many bytes all numbers of one direction are counted from a later one. A whole number of buffers, so that
   every byte stays where it is. */
static void move_first(int *first, int n)
{
    int low = first[0] + n % 65536;
    first[1] = (first[1] + n / 65536 + low / 65536) % 65536;
    first[0] = low % 65536;
}

static void rebase(struct tcp *t)
{
    if (t->acked > REBASE) {
        int n = t->acked - t->acked % TCP_ROOM;
        move_first(t->first, n);
        t->acked -= n;
        t->next -= n;
        t->high -= n;
        t->end -= n;
        t->window_ack -= n;
        t->recover -= n;
        t->timed -= t->timed ? n : 0;
    }
    if (t->taken > REBASE) {
        int n = t->taken - t->taken % TCP_ROOM;
        move_first(t->their_first, n);
        t->wanted -= n;
        t->taken -= n;
        t->told -= n;
        t->window_from -= n;
        if (t->fin_at >= 0) {
            t->fin_at -= n;
        }
        for (int i = 0; i < t->gaps; i++) {
            t->gap_from[i] -= n;
            t->gap_to[i] -= n;
        }
    }
}

/* Nobody should be able to guess it, or he could send segments into connections he does not see (RFC 6528). The random
   numbers of the machine alone would not do: who knows one can compute the next. */
static void draw_first(struct tcp *t)
{
    static int secret[9];
    static int drawn;
    struct binsha sha;
    char text[64];
    char digest[32];
    if (!drawn) {
        for (int i = 0; i < 9; i++) {
            secret[i] = dos_random();
        }
    }
    secret[drawn % 9] += dos_random() + dos_millis();
    drawn++;
    for (int i = 0; i < 64; i++) {
        text[i] = i < 54 ? (secret[i / 6] / (i % 6 < 3 ? 1 : 6561) >> i % 3 * 2) % 128 + 127 : t->ip[i % 4];
    }
    bin_sha256_start(&sha);
    bin_sha256(&sha, text, 64);
    bin_sha256_end(&sha, digest);
    t->first[0] = two(digest);
    t->first[1] = two(digest + 2);
}

/* ---------------------------------------------------------------- sending */

static void set_state(struct tcp *t, int state)
{
    t->state = state;
    dos_inetstate(t->handle, state);
}

static int fail(struct tcp *t, int error)
{
    if (t->error == 0) {
        t->error = error;
    }
    t->ticking = 0;
    return error;
}

static void set_alarm(struct tcp *t)
{
    t->ticking = 1;
    t->alarm = dos_millis() + t->timeout;
}

/* The room we have, but only in worthwhile pieces: a window that opens byte by byte makes the other side send bytes one
   by one. What was told once is never taken back. */
static int window_to_tell(struct tcp *t)
{
    int edge = t->taken + TCP_ROOM;
    if (edge - t->told >= INET_SEGMENT || t->told < t->wanted) {
        t->told = edge;
    }
    return t->told - t->wanted;
}

/* One segment with the bytes from number `from` on. It uses the room of the message that came last. */
static void transmit(struct tcp *t, int from, int count, int flags)
{
    char *b = t->m.data;
    int head = HEAD;
    int at = from % TCP_ROOM;
    int first = TCP_ROOM - at;
    int result;
    memset(b, 0, HEAD);
    put_number(b + 4, t->first, from);
    if (t->state != TCP_SYN_SENT) {
        put_number(b + 8, t->their_first, t->wanted);
        flags += ACK;
    }
    if (flags / SYN % 2) {
        b[20] = 2;                                   /* the only option we use: our segments have at most so many bytes */
        b[21] = 4;
        put_two(b + 22, INET_SEGMENT);
        head += 4;
    }
    b[12] = head / 4 * 16;
    b[13] = flags;
    put_two(b + 14, window_to_tell(t));
    if (count > 0) {
        first = count < first ? count : first;
        memcpy(b + head, t->out + at, first);
        memcpy(b + head + first, t->out, count - first);
    }
    t->m.ttl = 0;
    t->m.length = head + count;
    t->owed = 0;
    t->segments++;
    t->last_sent = dos_millis();
    result = dos_inetsend(t->handle, &t->m);
    if (result == E_INTR || result < 0 && t->state == TCP_SYN_SENT) {
        fail(t, result);                             /* later, an error is as good as a lost segment: the cable may come back */
    }
}

/* Only an ACK. Its number is the highest we have used, but not one that they would refuse because they have no room there. */
static void confirm(struct tcp *t)
{
    transmit(t, t->window < t->high - t->acked ? t->acked + t->window : t->high, 0, 0);
}

/* A reset for one single segment, whose numbers are in the message; the connection knows nothing of it. */
static void refuse(struct tcp *t)
{
    char *b = t->m.data;
    if (b[13] / RST % 2 || b[13] / ACK % 2 == 0) {
        return;
    }
    memcpy(b + 4, b + 8, 4);
    memset(b + 8, 0, 12);
    b[12] = 80;
    b[13] = RST;
    t->m.length = HEAD;
    dos_inetsend(t->handle, &t->m);
}

static int smaller(int a, int b)
{
    return a < b ? a : b;
}

static int larger(int a, int b)
{
    return a > b ? a : b;
}

/* Sends what waits, as far as both windows allow: that of the other side and that of the network. */
static void output(struct tcp *t)
{
    if (t->error || t->state == TCP_CLOSED || t->state == TCP_TIME_WAIT) {
        return;
    }
    if (t->state <= TCP_SYN_RECEIVED) {
        if (t->next == 0) {
            t->next = t->high = 1;
            t->timed = 1;
            t->timed_at = dos_millis();
            transmit(t, 0, 0, SYN);
            set_alarm(t);
        }
        return;
    }
    if (t->next == t->acked && dos_millis() - t->last_sent > t->timeout) {
        t->congestion = smaller(t->congestion, 4 * t->most);         /* after a pause nobody knows how full the network is */
    }
    while (t->next < t->end + t->ending) {
        int allowed = t->acked + smaller(t->window, t->congestion) - t->next;
        int waits = t->end - t->next;                /* -1 when only the FIN is sent again */
        int count = larger(smaller(smaller(waits, allowed), t->most), 0);
        int last = t->ending && count == larger(waits, 0) && (allowed > count || t->window == 0);
        if (count == 0 && !last) {
            break;
        }
        if (count < waits && count < t->most && t->next > t->acked) {
            break;                                   /* a small piece only because of the window: better wait for the next ACK */
        }
        if (t->timed == 0 && t->next == t->high) {
            t->timed = t->next + count + last;
            t->timed_at = dos_millis();
        }
        t->repeats += t->next < t->high;
        transmit(t, t->next, count, (last ? FIN : 0) + (count > 0 && count == waits ? PSH : 0));
        t->next += count + last;
        t->high = larger(t->high, t->next);
        if (!t->ticking) {
            set_alarm(t);
        }
    }
    if (!t->ticking && t->acked < t->end + t->ending) {
        set_alarm(t);                                /* the window is closed: ask now and then whether it still is */
    }
}

/* The oldest segment once more. */
static void repeat(struct tcp *t, int most)
{
    int waits = t->end - t->acked;
    int count = larger(smaller(waits, most), 0);
    int last = t->ending && count == waits;
    t->timed = 0;                                    /* an ACK could be for either of the two (Karn) */
    t->repeats++;
    transmit(t, t->acked, count, (last ? FIN : 0) + (count > 0 ? PSH : 0));
    t->next = larger(t->next, t->acked + count + last);
    t->high = larger(t->high, t->next);
}

/* No ACK in time. */
static void ring(struct tcp *t)
{
    if (++t->tries > TRIES) {
        fail(t, INET_TIMEOUT);
        return;
    }
    t->timed = 0;
    if (t->state <= TCP_SYN_RECEIVED) {
        t->next = 0;
        t->timeout = smaller(2 * t->timeout, LONG_TIMEOUT);
        t->repeats++;
        output(t);
        t->timed = 0;
        return;
    }
    t->timeout = smaller(2 * t->timeout, LONG_TIMEOUT);
    if (t->window == 0) {
        repeat(t, 1);                                /* one byte that they need not take, but must answer */
        if (t->acked < t->end) {
            t->next = t->acked;                      /* so it goes out again when there is room */
        }
    } else {
        t->threshold = larger((t->next - t->acked) / 2, 2 * t->most);
        t->congestion = t->most;
        t->again = 0;
        t->recover = t->high;
        t->next = t->acked;                          /* everything from there again, slowly at first */
        output(t);
    }
    set_alarm(t);
}

/* ---------------------------------------------------------------- receiving */

/* Smoothed as in RFC 6298: the timeout is the usual round trip and four times how much it varies. */
static void measure(struct tcp *t, int took)
{
    if (t->round_trip == 0) {
        t->round_trip = larger(took, 1);
        t->variation = took / 2;
    } else {
        int off = took - t->round_trip;
        t->variation += ((off < 0 ? -off : off) - t->variation) / 4;
        t->round_trip = larger(t->round_trip + off / 8, 1);
    }
}

static void usual_timeout(struct tcp *t)
{
    if (t->round_trip) {
        t->timeout = smaller(larger(t->round_trip + larger(4 * t->variation, 20), SHORT_TIMEOUT), LONG_TIMEOUT);
    }
}

/* They confirm everything before `ack`, and have room for `window` bytes behind it. */
static void hear_ack(struct tcp *t, int from, int ack, int window, int count)
{
    int usable = window == t->window;
    if (ack >= t->acked && (t->window_from < from || t->window_from == from && t->window_ack <= ack)) {
        t->window = window;
        t->window_from = from;
        t->window_ack = ack;
    }
    if (ack > t->acked) {
        int fresh = ack - t->acked;
        t->acked = ack;
        t->next = larger(t->next, ack);
        t->tries = 0;
        if (t->timed && ack >= t->timed) {
            measure(t, dos_millis() - t->timed_at);
            t->timed = 0;
        }
        usual_timeout(t);
        if (t->again >= 3 && ack < t->recover) {
            t->hole = 1;                             /* more than one was lost: the next one at once */
            t->congestion = larger(t->congestion - fresh + t->most, t->most);
        } else if (t->again >= 3) {
            t->congestion = t->threshold;
            t->again = 0;
        } else {
            t->again = 0;
            t->congestion += t->congestion < t->threshold ? smaller(fresh, t->most)          /* twice as much every round trip */
                           : larger(t->most * t->most / t->congestion, 1);                   /* one segment more every round trip */
            t->congestion = smaller(t->congestion, 65535);
        }
        if (t->ending && ack > t->end) {
            t->ended = 1;
        }
        t->ticking = 0;
        if (t->next > t->acked) {
            set_alarm(t);
        }
    } else if (ack == t->acked) {
        t->tries = 0;                                /* they are alive, only without room */
        if (count == 0 && usable && window && t->next > t->acked && ++t->again == 3 && t->acked >= t->recover) {
            t->threshold = larger((t->next - t->acked) / 2, 2 * t->most);
            t->recover = t->high;
            t->congestion = t->threshold + 3 * t->most;
            t->hole = 1;                             /* three later ones have arrived there, so this one is lost */
        } else if (t->again > 3) {
            t->congestion += t->most;                /* one more has left the network */
        }
    }
}

static void store(struct tcp *t, int at, const char *from, int count)
{
    int place = at % TCP_ROOM;
    int first = smaller(count, TCP_ROOM - place);
    memcpy(t->in + place, from, first);
    memcpy(t->in, from + first, count - first);
}

/* Remembers a piece that came too early. When there are too many, this one has to come again. */
static int keep_piece(struct tcp *t, int from, int to)
{
    int k = 0;
    for (int i = 0; i < t->gaps; i++) {              /* it swallows all that it touches */
        if (t->gap_to[i] >= from && t->gap_from[i] <= to) {
            from = smaller(from, t->gap_from[i]);
            to = larger(to, t->gap_to[i]);
        } else {
            t->gap_from[k] = t->gap_from[i];
            t->gap_to[k++] = t->gap_to[i];
        }
    }
    t->gaps = k;
    if (k == TCP_GAPS) {
        return 0;
    }
    t->gap_from[k] = from;
    t->gap_to[k] = to;
    t->gaps++;
    return 1;
}

/* Bytes from number `from` on, cut to what fits. */
static void hear_data(struct tcp *t, int from, const char *data, int count)
{
    int to = smaller(from + count, larger(t->told, t->wanted));
    if (from < t->wanted) {
        data += t->wanted - from;
        from = t->wanted;
    }
    if (from >= to) {
        return;
    }
    if (from > t->wanted) {
        t->late++;
        if (keep_piece(t, from, to)) {
            store(t, from, data, to - from);
        }
        return;
    }
    store(t, from, data, to - from);
    t->wanted = to;
    for (int i = 0; i < t->gaps; ) {                 /* does it close a gap? */
        if (t->gap_from[i] <= t->wanted) {
            t->wanted = larger(t->wanted, t->gap_to[i]);
            t->gaps--;
            t->gap_from[i] = t->gap_from[t->gaps];
            t->gap_to[i] = t->gap_to[t->gaps];
            i = 0;
        } else {
            i++;
        }
    }
}

/* Their stream is complete, FIN included. */
static void hear_end(struct tcp *t)
{
    t->wanted = t->fin_at + 1;
    t->gaps = 0;
    if (t->state == TCP_ESTABLISHED || t->state == TCP_SYN_RECEIVED) {
        set_state(t, TCP_CLOSE_WAIT);
    } else if (t->state == TCP_FIN_WAIT_1) {
        set_state(t, t->ended ? TCP_TIME_WAIT : TCP_CLOSING);
    } else if (t->state == TCP_FIN_WAIT_2) {
        set_state(t, TCP_TIME_WAIT);
    }
}

/* The size of segments that the other side takes: an option in its SYN. */
static int read_size(const char *b, int head)
{
    int at = HEAD;
    int size = INET_SEGMENT;                         /* what everybody takes who says nothing */
    while (at < head && b[at] != 0) {
        if (b[at] == 1) {
            at++;
            continue;
        }
        if (at + 1 >= head || b[at + 1] < 2 || at + b[at + 1] > head) {
            break;                                   /* a length that leads nowhere */
        }
        if (b[at] == 2 && b[at + 1] == 4) {
            size = two(b + at + 2);
        }
        at += b[at + 1];
    }
    return larger(smaller(size, INET_SEGMENT), 64);
}

static void begin_numbers(struct tcp *t, const char *b)
{
    t->their_first[1] = two(b + 4);
    t->their_first[0] = two(b + 6);
    t->wanted = t->taken = 1;
    t->told = 1 + TCP_ROOM;                          /* as our SYN says */
    t->window = two(b + 14);
    t->window_from = t->window_ack = 0;
    t->most = read_size(b, b[12] / 16 * 4);
    t->congestion = 4 * t->most;
}

/* This computer or a neighbour. All others are behind the gateway, which also sends a reset when its list does not allow a
   connection. */
static int is_near(const char *ip)
{
    return ip[0] == 127 || ip[0] == 10 && ip[1] == 18 && ip[2] == 0 || inet_on_line(ip);
}

/* An answer to our SYN. */
static void hear_first(struct tcp *t)
{
    const char *b = t->m.data;
    int flags = b[13];
    int with_ack = flags / ACK % 2;
    if (with_ack && number(b + 8, t->first, t->acked) != 1) {
        refuse(t);                                   /* it belongs to a connection that is long over */
        return;
    }
    if (flags / RST % 2) {
        if (with_ack) {
            set_state(t, TCP_CLOSED);
            fail(t, is_near(t->ip) ? INET_REFUSED : INET_SHUT);
        }
        return;
    }
    if (flags / SYN % 2 == 0) {
        return;
    }
    begin_numbers(t, b);
    if (with_ack) {
        int window = t->window;
        set_state(t, TCP_ESTABLISHED);
        hear_ack(t, 0, 1, window, 0);
        t->owed = 1;
    } else {                                         /* both have called at the same moment */
        set_state(t, TCP_SYN_RECEIVED);
        t->next = 0;
        output(t);
    }
}

/* One segment, whole and with a right check sum; the kernel has looked at that. */
static void hear(struct tcp *t)
{
    const char *b = t->m.data;
    int flags = b[13];
    int head = b[12] / 16 * 4;
    int count = t->m.length - head;
    int fin = flags % 2;
    int from;
    int ack;
    int room;
    if (t->state == TCP_SYN_SENT) {
        hear_first(t);
        return;
    }
    from = number(b + 4, t->their_first, t->wanted);
    room = larger(t->told - t->wanted, 0);
    if (flags / SYN % 2 && t->state == TCP_SYN_RECEIVED && from == 0) {
        t->next = 0;                                 /* it has not heard our answer */
        t->repeats++;
        output(t);
        t->timed = 0;
        return;
    }
    if (from + count + fin < t->wanted || from > t->wanted + room || from == t->wanted + room && room && count) {
        if (flags / RST % 2 == 0) {
            confirm(t);                              /* an old one, or one from nowhere: say where we are */
        }
        return;
    }
    if (flags / RST % 2) {
        if (from == t->wanted) {
            fail(t, t->state == TCP_SYN_RECEIVED ? INET_REFUSED : INET_RESET);
            set_state(t, TCP_CLOSED);
        } else {
            confirm(t);                              /* perhaps a guess. If it is meant, the next one will hit */
        }
        return;
    }
    if (flags / SYN % 2) {
        confirm(t);
        return;
    }
    if (flags / ACK % 2 == 0) {
        return;
    }
    ack = number(b + 8, t->first, t->acked);
    if (t->state == TCP_SYN_RECEIVED) {
        if (ack != 1) {
            refuse(t);
            return;
        }
        set_state(t, TCP_ESTABLISHED);
    }
    if (ack > t->high) {
        confirm(t);                                  /* we have not sent that yet */
        return;
    }
    if (from <= t->wanted) {
        hear_ack(t, from, ack, two(b + 14), count + fin);
    } else {
        hear_ack(t, t->window_from, larger(ack, t->acked), t->window, 1);
    }
    if (t->ended) {
        if (t->state == TCP_FIN_WAIT_1) {
            set_state(t, TCP_FIN_WAIT_2);
        } else if (t->state == TCP_CLOSING) {
            set_state(t, TCP_TIME_WAIT);
        } else if (t->state == TCP_LAST_ACK) {
            set_state(t, TCP_CLOSED);
            return;
        }
    }
    if (count + fin == 0) {
        return;
    }
    if (fin && t->fin_at < 0 && from + count >= t->wanted) {
        t->fin_at = from + count;
    }
    if (t->fin_at < 0 || t->wanted <= t->fin_at) {
        int before = t->wanted;
        int limit = t->fin_at < 0 ? from + count : smaller(from + count, t->fin_at);
        hear_data(t, from, b + head, limit - from);
        if (t->fin_at >= 0 && t->wanted >= t->fin_at) {
            hear_end(t);
        }
        if (t->wanted == before || t->gaps) {
            confirm(t);                              /* at once: three of these tell them that something was lost */
            return;
        }
    }
    t->owed = 1;
}

/* A router or the other computer says that a segment did not arrive. Anybody can claim that, so it only counts while we
   have no connection yet; later the clock decides (RFC 5927). */
static void hear_trouble(struct tcp *t)
{
    const char *quote = t->m.data;
    int place = number(quote + quote[0] % 16 * 4 + 4, t->first, t->acked);
    if (t->state == TCP_SYN_SENT && place == 0 && t->m.error / 256 != 12) {
        fail(t, __inet_reason(t->m.error));
        set_state(t, TCP_CLOSED);
    }
}

/* Sends, then waits for one thing to happen, at most so many milliseconds. 1: something has happened, 0: not, or an error. */
static int step(struct tcp *t, int milliseconds)
{
    int wait = milliseconds;
    int result;
    int heard = 0;
    rebase(t);
    output(t);
    if (t->error) {
        return t->error;
    }
    if (t->ticking) {
        int left = t->alarm - dos_millis();
        left = left > 0 ? left : 0;
        wait = wait < 0 || left < wait ? left : wait;
    }
    /* All that is there, then one ACK for all of it. */
    while ((result = dos_inetrecv(t->handle, &t->m, heard ? 0 : wait)) == 1) {
        if (t->m.error) {
            hear_trouble(t);
        } else {
            hear(t);
        }
        if (t->hole && t->error == 0) {
            t->hole = 0;
            repeat(t, t->most);
            set_alarm(t);
        }
        heard = 1;
        if (t->error || t->state == TCP_CLOSED) {
            break;
        }
    }
    if (result < 0) {
        fail(t, result);
    }
    if (t->error == 0 && t->ticking && t->alarm - dos_millis() <= 0) {
        ring(t);
        heard = 1;
    }
    if (t->error == 0) {
        output(t);
        if (t->owed) {
            confirm(t);
        }
    }
    return t->error ? t->error : heard;
}

/* step() until the time is over. 0 then. `until` counts only when `milliseconds` is not negative. */
static int step_until(struct tcp *t, int milliseconds, int until)
{
    int left = -1;
    if (milliseconds >= 0) {
        left = until - dos_millis();
        if (left <= 0) {
            return 0;
        }
    }
    if (inet_break) {
        if (inet_break()) {
            fail(t, E_INTR);
            return E_INTR;
        }
        left = left < 0 || left > 100 ? 100 : left;
    }
    left = step(t, left);
    return left < 0 ? left : 1;
}

/* ---------------------------------------------------------------- opening and closing */

static int begin(struct tcp *t, int handle, const char *ip, int port, int state)
{
    memset(t, 0, (int)&((struct tcp *)0)->out);
    t->handle = handle;
    memcpy(t->ip, ip, 4);
    t->port = port;
    t->patience = PATIENCE;
    t->timeout = FIRST_TIMEOUT;
    t->end = 1;
    t->fin_at = -1;
    t->most = INET_SEGMENT;
    t->congestion = 4 * INET_SEGMENT;
    t->threshold = 65535;
    draw_first(t);
    set_state(t, state);
    return 0;
}

int tcp_connect(struct tcp *t, const char *ip, int port, int milliseconds)
{
    int until;
    int handle = dos_inetopen(INET_TCP, 0, ip, port);
    if (handle < 0) {
        t->state = TCP_CLOSED;
        t->error = E_BADHANDLE;
        return handle;
    }
    begin(t, handle, ip, port, TCP_SYN_SENT);
    until = dos_millis() + milliseconds;
    while (t->error == 0 && t->state < TCP_ESTABLISHED) {
        int result = step_until(t, milliseconds, until);
        if (result == 0) {
            fail(t, INET_TIMEOUT);
        }
    }
    if (t->error) {
        int why = t->error;
        dos_close(handle);
        t->state = TCP_CLOSED;
        t->error = E_BADHANDLE;
        return why;
    }
    return 0;
}

int tcp_listen(int port)
{
    int handle = dos_inetopen(INET_TCP, port, NULL, 0);
    if (handle >= 0) {
        dos_inetstate(handle, TCP_LISTEN);
    }
    return handle;
}

int tcp_accept(int listener, struct tcp *t, int milliseconds)
{
    int until = dos_millis() + milliseconds;
    while (1) {
        int left = until - dos_millis();
        int result = dos_inetrecv(listener, &t->m, milliseconds < 0 ? -1 : left > 0 ? left : 0);
        int handle;
        if (result <= 0) {
            return result;
        }
        if (t->m.error) {
            continue;
        }
        handle = dos_inetopen(INET_TCP, two(t->m.data + 2), t->m.ip, t->m.port);
        if (handle == E_EXISTS) {
            continue;                                /* the SYN has come twice */
        }
        if (handle < 0) {
            return handle;
        }
        begin(t, handle, t->m.ip, t->m.port, TCP_SYN_RECEIVED);
        begin_numbers(t, t->m.data);
        left = dos_millis() + HANDSHAKE;
        while (t->state == TCP_SYN_RECEIVED && step_until(t, HANDSHAKE, left) > 0) {
        }
        if (t->state >= TCP_ESTABLISHED && t->error == 0) {
            return 1;
        }
        result = t->error;
        dos_close(handle);                           /* it has thought better of it, or was never there */
        t->state = TCP_CLOSED;
        t->error = E_BADHANDLE;
        if (result == E_INTR) {
            return result;
        }
    }
}

int tcp_flush(struct tcp *t)
{
    int until = dos_millis() + t->patience;
    while (t->error == 0 && t->acked < t->end) {
        if (step_until(t, t->patience, until) == 0) {
            return INET_TIMEOUT;
        }
    }
    return t->error;
}

/* Our side has nothing more to say. */
static void say_end(struct tcp *t)
{
    if (!t->ending) {
        t->ending = 1;
        set_state(t, t->state == TCP_CLOSE_WAIT ? TCP_LAST_ACK : TCP_FIN_WAIT_1);
    }
}

int tcp_end(struct tcp *t)
{
    int until = dos_millis() + t->patience;
    if (t->error || t->state == TCP_CLOSED) {
        return t->error;
    }
    say_end(t);
    while (!t->ended && t->error == 0) {
        if (step_until(t, t->patience, until) == 0) {
            return INET_TIMEOUT;
        }
    }
    return t->ended ? 0 : t->error;
}

/* The other side may take its time to end, but what it still sends is for nobody: then it gets a reset, as RFC 1122 wants. */
int tcp_close(struct tcp *t)
{
    int result;
    int until;
    int seen;
    if (t->state == TCP_CLOSED && t->error == E_BADHANDLE) {
        return E_BADHANDLE;
    }
    result = tcp_end(t);
    until = dos_millis() + FAREWELL;
    seen = t->wanted;
    while (t->error == 0 && t->state == TCP_FIN_WAIT_2 && t->wanted == seen && step_until(t, FAREWELL, until) > 0) {
    }
    dos_close(t->handle);                            /* the kernel sends the reset, or remembers a TIME_WAIT */
    t->state = TCP_CLOSED;
    t->error = E_BADHANDLE;
    return result;
}

void tcp_abort(struct tcp *t)
{
    if (t->error != E_BADHANDLE) {
        dos_close(t->handle);
        t->state = TCP_CLOSED;
        t->error = E_BADHANDLE;
    }
}

/* ---------------------------------------------------------------- reading and writing */

/* Bytes that can be read now. */
static int ready(struct tcp *t)
{
    return (t->fin_at >= 0 && t->wanted > t->fin_at ? t->fin_at : t->wanted) - t->taken;
}

int tcp_wait(struct tcp *t, int milliseconds)
{
    int until = dos_millis() + milliseconds;
    if (t->error == 0) {
        step(t, 0);
    }
    while (ready(t) == 0 && t->error == 0 && (t->fin_at < 0 || t->wanted <= t->fin_at)) {
        if (step_until(t, milliseconds, until) == 0) {
            return 0;
        }
    }
    return 1;
}

int tcp_read(struct tcp *t, void *to, int most)
{
    int count;
    int first;
    if (t->error == E_BADHANDLE) {
        return E_BADHANDLE;
    }
    if (ready(t) == 0 && !tcp_wait(t, t->patience)) {
        return INET_TIMEOUT;
    }
    count = ready(t);
    if (count == 0) {
        return t->error;                             /* 0: their stream has ended */
    }
    count = smaller(count, most);
    first = smaller(count, TCP_ROOM - t->taken % TCP_ROOM);
    memcpy(to, t->in + t->taken % TCP_ROOM, first);
    memcpy((char *)to + first, t->in, count - first);
    t->taken += count;
    if (t->error == 0 && t->told - t->wanted < 2 * INET_SEGMENT && t->taken + TCP_ROOM - t->told >= 2 * INET_SEGMENT
        && (t->fin_at < 0 || t->wanted <= t->fin_at)) {
        confirm(t);                                  /* they are waiting for room */
    }
    return count;
}

int tcp_write(struct tcp *t, const void *from, int count)
{
    const char *p = from;
    int left = count;
    int until = dos_millis() + t->patience;
    if (t->error || t->ending || t->state == TCP_CLOSED) {
        return t->error ? t->error : E_INVALID;
    }
    for (int i = 0; i < count; i++) {
        if (p[i] < 0 || p[i] > 255) {
            return E_INVALID;
        }
    }
    while (1) {
        int before = t->acked;
        int part;
        int result;
        while ((part = smaller(left, TCP_ROOM - (t->end - t->acked))) > 0) {
            int place = t->end % TCP_ROOM;
            part = smaller(part, TCP_ROOM - place);
            memcpy(t->out + place, p, part);
            t->end += part;
            p += part;
            left -= part;
        }
        output(t);
        if (left == 0 && t->next >= t->end) {
            break;
        }
        result = step_until(t, t->patience, until);
        if (result < 0) {
            return result;
        }
        if (result == 0) {
            return INET_TIMEOUT;
        }
        if (t->acked > before) {
            until = dos_millis() + t->patience;      /* it goes on */
        }
    }
    return t->error ? t->error : count;
}

int tcp_puts(struct tcp *t, const char *text)
{
    return tcp_write(t, text, strlen(text));
}

int tcp_gets(struct tcp *t, char *line, int size)
{
    int length = 0;
    char c;
    int result;
    while ((result = tcp_read(t, &c, 1)) > 0 && c != '\n') {
        if (length < size - 1) {
            line[length++] = c;
        }
    }
    if (length > 0 && line[length - 1] == '\r') {
        length--;
    }
    line[length] = 0;
    return result < 0 ? result : result > 0 || length > 0;
}
