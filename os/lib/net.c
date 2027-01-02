/* net.c - streams on top of datagrams, and who is there.
 *
 * Every datagram of a stream begins with five trytes:
 *
 *      [0] kind   [1] id of the conversation   [2] number of the block   [3] [4] check
 *
 * The client says OPEN, the server OPENED. From then on both may send blocks, DATA, each with the next number. The
 * receiver takes them only in this order. It answers with ACK and a number: everything up to this one is here. END is a
 * block without data that is the last one.
 *
 * The sender does not wait after every block. STREAM_WINDOW of them may be under way, and it keeps a copy of each:
 *
 *      ... 4 5 6 | 7 8 9 | 10 ...           waiting = 3, sending = 10
 *      confirmed   under    10 has to wait until ACK 7 comes; an ACK 9 confirms all three at once
 *                  way
 *
 * When something is lost, all blocks that are under way go out again ("go back n"). There are two reasons to do it:
 *
 *      MISSING 7   the receiver has got 8 or 9 while it waits for 7. It has thrown them away
 *      the clock   nothing was confirmed for a while: the last block was lost, or the ACK, the sender cannot know
 *
 * So the receiver needs no room for blocks that come too early, and what it has already is easy to see from the number: it
 * throws it away and says once more how far it is. Whoever does not read sends no ACK. That holds the sender back.
 *
 * How large a block may be they tell each other at the beginning: the number in OPEN is what the client can take, the one in
 * OPENED what both can. 0 comes from a computer before 2027-01-01, and means 243 trytes.
 *
 * 355 says: 354, and I know more. When both do, the kind is the lowest three trits of its tryte, and above it stand
 *
 *      1 * 27      the check is the sum of words, which is faster
 *      n * 81      1 to 6: the data is small characters, three in two trytes, and n - 1 at the end are none
 *      1 * 729     no ACK for this one, another block follows at once
 *
 * A character from -364 to 364 has only six trits that are not 0, so three of them fill a word. That is any text in most
 * languages of Europe, and any byte. Nobody has to say so: every block is packed when it can be, and when it helps.
 *
 * Before 2026-12-26 only one block was under way. Such a computer is served all the same: it confirms the blocks one by
 * one, never says MISSING, and as a sender it is a window of one. */
#include <net.h>
#include <dos.h>
#include <binary.h>
#include <stdio.h>
#include <string.h>
#include <stdlib.h>
#include <ctype.h>

#define OPEN     1
#define OPENED   2
#define BUSY     3                         /* the answer to OPEN while somebody else is served */
#define DATA     4
#define END      5
#define ACK      6
#define GONE     7                         /* this conversation does not exist, or no longer */
#define MISSING  8                         /* a later block has come than the one with this number */

#define KNOWS    355                       /* STREAM_LARGE and the rest of what is described above */
#define HEAD     5
#define FAST     27
#define PACKED   81
#define QUIET    729
#define NUMBERS  6561                      /* blocks are counted modulo this, a multiple of STREAM_WINDOW */
#define FIRST_WAIT 500                     /* milliseconds until all is sent again; twice as long every time ... */
#define LONG_WAIT  4000                    /* ... up to this */
#define TRIES    8
#define PATIENCE 60000                     /* how long a reader waits for the next block */
#define QUEUE_UP 100                       /* how often to knock at a busy door, every 200 ms */

/* ---------------------------------------------------------------- one block */

/* The chips check every frame on the wire. This check goes from program to program, so it also covers the way through
   the memory of both. Multiplying by a number without the factor three loses nothing, so the order counts as well. */
int __net_check(int check, const char *data, int count);       /* check = (check + tryte) * 797161 + 1 for each: netcheck.asm */

/* The same for two computers that both know it: a and b are where the two sums begin. */
int  __net_sum(int a, int b, const char *data, int count);
int  __net_pack(char *to, const char *from, int groups);       /* 4 trytes for every 6; 0 when one is too large */
void __net_unpack(char *to, const char *from, int groups);

/* Everything but the check itself. A message can be shorter than a head, when it is none of ours. */
static int check_of(const struct netmsg *m)
{
    if (m->length >= HEAD && m->data[0] >= FAST) {
        return __net_sum(m->data[0] + m->length * 19683, m->data[1] + m->data[2] * 19683, m->data + HEAD, m->length - HEAD);
    }
    int check = __net_check(m->length, m->data, m->length < 3 ? m->length : 3);
    return __net_check(check, m->data + HEAD, m->length - HEAD);
}

/* Station, port, id and data are in the message already. */
static int post(int handle, struct netmsg *m, int kind, int number, int count)
{
    int check;
    m->length = HEAD + count;
    m->data[0] = kind;
    m->data[2] = number;
    check = check_of(m);
    m->data[3] = check;                    /* the lowest nine trits, then the others */
    m->data[4] = check >> 9;
    return dos_netsend(handle, m);
}

static int send(struct stream *s, struct netmsg *m, int kind, int number, int count)
{
    m->station = s->station;
    m->port = s->port;
    m->data[1] = s->id;
    return post(s->handle, m, kind, number, count);
}

/* A message without data. 2027-01-01: it has room of its own; it used that of the one that came last. */
static int say(struct stream *s, int kind, int number)
{
    struct { int station; int port; int length; char data[HEAD + 1]; } small;
    return send(s, (struct netmsg *)&small, kind, number, 0);
}

/* The same between two that are talking already. */
static int reply(struct stream *s, int kind, int number)
{
    return say(s, s->fast ? kind + FAST : kind, number);
}

static int is_whole(const struct netmsg *m)
{
    int check = check_of(m);
    return m->length >= HEAD && m->length <= HEAD + STREAM_LARGE && m->data[3] == (char)check && m->data[4] == (char)(check >> 9);
}

/* An answer to somebody we are not talking with. His station, port and id are still in the message. */
static void turn_away(struct stream *s, int kind)
{
    post(s->handle, s->in, kind, 0, 0);
}

/* How far b is behind a, round the circle of the numbers. */
static int after(int a, int b)
{
    return (a - b + NUMBERS) % NUMBERS;
}

/* ---------------------------------------------------------------- the window */

/* Asking for the time is a system call, so that is left to next_event, which needs it anyway. */
static void set_clock(struct stream *s, int wait)
{
    s->wait = wait;
    s->runs = 0;
}

/* What the other side says about its blocks when a stream begins */
static void agree(struct stream *s, int can)
{
    s->block = can < STREAM_BLOCK ? STREAM_BLOCK : can < STREAM_LARGE ? can : STREAM_LARGE;
    s->fast = can >= KNOWS;
}

/* All that is under way once more, the oldest first. */
static int send_again(struct stream *s)
{
    int result = 0;
    for (int i = s->waiting; i > 0 && result >= 0; i--) {
        result = dos_netsend(s->handle, &s->out[after(s->sending, i) % STREAM_WINDOW]);
        s->repeats++;
    }
    return result;
}

static int ring(struct stream *s)
{
    if (++s->tries == TRIES) {
        return E_FAILED;
    }
    s->hurried = 0;
    set_clock(s, s->wait * 2 < LONG_WAIT ? s->wait * 2 : LONG_WAIT);
    return send_again(s);
}

/* The other side has everything up to this number. */
static void hear_ack(struct stream *s, int number)
{
    int left = after(s->sending, number) - 1;            /* so many have gone out after it */
    if (left >= 0 && left < s->waiting) {                /* otherwise it is an old one, or for a block we never sent */
        s->waiting = left;
        s->tries = s->hurried = 0;
        set_clock(s, FIRST_WAIT);
    }
}

/* It has said so for every later block, but once is enough: a second copy of everything would only bring more such answers. */
static int hear_missing(struct stream *s, int number)
{
    hear_ack(s, after(number, 1));                       /* it has everything before this one */
    if (s->waiting == 0 || s->hurried || after(s->sending, number) != s->waiting) {
        return 0;
    }
    s->hurried = 1;
    set_clock(s, s->wait);
    return send_again(s);
}

/* A block of the other side. Returns 1 when it is the next one and there is room for it. It stays where it is until it
   has been read, and the next datagram goes to the other place. */
static int hear_block(struct stream *s, int kind, int flags)
{
    struct netmsg *m = s->in;
    int ahead = after(m->data[2], s->expected);
    if (ahead > NUMBERS / 2) {
        reply(s, ACK, after(s->expected, 1));            /* we have it already. Perhaps our ACK was lost */
    } else if (s->have != s->taken) {
        s->refused = 1;                                  /* stream_read asks for it when there is room */
    } else if (ahead) {
        reply(s, MISSING, s->expected);
    } else {
        int spare = flags % QUIET / PACKED;              /* and 1 */
        s->have = m->length - HEAD;
        s->packed = spare > 0;
        if (spare) {
            if (spare > 6 || s->have % 4 || s->have == 0) {
                s->have = s->taken = 0;
                return 0;                                /* nobody has written that */
            }
            s->have = s->have / 2 * 3 - (spare - 1);
        }
        s->taken = s->loosened = 0;
        s->in = s->held;
        s->held = m;
        s->finished = kind == END;
        if (flags < QUIET) {
            reply(s, ACK, s->expected);
        }
        s->expected = (s->expected + 1) % NUMBERS;
        return 1;
    }
    return 0;
}

/* Deals with the datagram in s->in. Returns its kind when it matters to the caller, 0 when it does not, or an error. */
static int hear(struct stream *s)
{
    struct netmsg *m = s->in;
    int ours = m->station == s->station && m->port == s->port;
    int flags;
    int kind;
    if (ours && m->length == 0) {
        return s->error = E_NOTFOUND;      /* the kernel there says that nobody has this port */
    }
    if (!is_whole(m)) {
        return 0;                          /* as good as lost */
    }
    flags = m->data[0] < FAST ? 0 : m->data[0];
    kind = m->data[0] - flags / FAST * FAST;
    if (!ours || m->data[1] != s->id) {
        if (kind == OPEN) {
            turn_away(s, BUSY);
        }
        return 0;
    }
    switch (kind) {
    case OPEN:
        say(s, OPENED, s->fast ? KNOWS : s->block);     /* it did not hear our first answer */
        return 0;
    case GONE:
        return s->error = E_FAILED;
    case ACK:
        hear_ack(s, m->data[2]);
        return ACK;
    case MISSING:
        return hear_missing(s, m->data[2]) < 0 ? s->error = E_FAILED : 0;
    case DATA:
    case END:
        return hear_block(s, kind, flags) ? kind : 0;
    }
    return kind > 0 ? kind : 0;
}

/* Waits for the next datagram that matters and returns its kind, 0 after that many milliseconds, or an error. Whatever a
   block needs is done here, so it does not matter whether we are reading or writing just now.

   Asking for the time is a system call, about 600 cycles, and most of the time the next datagram is there at once. So the
   first half second goes by without a clock: the patience of dos_netrecv measures it. The time is looked at after that, or
   when something has come that did not matter. */
static int next_event(struct stream *s, int milliseconds)
{
    int until = 0;
    int timed = 0;                         /* until is known */
    while (1) {
        int left = milliseconds < FIRST_WAIT ? milliseconds : FIRST_WAIT;
        int now = 0;
        int begins;                        /* the clock does so with this wait */
        int result;
        if (timed || s->waiting && s->runs) {
            now = dos_millis();
            if (!timed) {
                until = now + milliseconds;
                timed = 1;
            }
            left = until - now;
            if (left <= 0) {
                return 0;
            }
        }
        if (s->waiting && s->runs && now - s->alarm >= 0) {   /* the difference: dos_millis starts again from below after 53.8 hours */
            result = ring(s);
            if (result < 0) {
                return s->error = result;
            }
        }
        begins = s->waiting && !s->runs;
        if (begins) {
            s->runs = 1;
            if (s->wait < left) {
                left = s->wait;
            }
        } else if (s->waiting && s->alarm - now < left) {
            left = s->alarm - now;
        }
        result = dos_netrecv(s->handle, s->in, left);
        if (result < 0) {
            return s->error = result;
        }
        if (result > 0) {
            result = hear(s);
            if (begins && s->waiting && s->runs) {
                s->alarm = dos_millis() + s->wait;            /* nothing was confirmed, or it would stand still again */
            }
            if (result) {
                return result;
            }
            left = 0;
        } else if (begins) {
            s->alarm = dos_millis() + s->wait - left;         /* now, when that was all of it */
        }
        if (!timed) {
            until = dos_millis() + milliseconds - left;
            timed = 1;
        }
    }
}

/* Waits until not more than so many blocks are under way. */
static int wait_for(struct stream *s, int most)
{
    while (s->waiting > most && s->error == 0) {
        next_event(s, LONG_WAIT);
    }
    return s->error;
}

/* Puts as many small characters as there is room for into a block, three in two trytes. Returns how many, or 0 when they are not
   small. The first ones tell that at once for nearly all programs and pictures. */
static int squeeze(char *to, const char *from, int count, int *spare)
{
    int groups;
    int rest;
    if (count > STREAM_SMALL) {
        count = STREAM_SMALL;
    }
    groups = count / 6;
    rest = count % 6;
    if (!__net_pack(to, from, 3) || !__net_pack(to, from, groups)) {
        return 0;
    }
    *spare = 0;
    if (rest) {
        char last[6];
        memset(last, 0, 6);
        memcpy(last, from + groups * 6, rest);
        if (!__net_pack(to + groups * 4, last, 1)) {
            return 0;
        }
        *spare = 6 - rest;
    }
    return count;
}

/* Sends a block as soon as there is room in the window, and returns how much of the data is in it, or an error. */
static int transmit(struct stream *s, int kind, const char *data, int count)
{
    struct netmsg *m = &s->out[s->sending % STREAM_WINDOW];
    int part = 0;
    int length;
    int spare;
    int result = wait_for(s, STREAM_WINDOW - 1);
    if (result < 0) {
        return result;
    }
    if (s->fast) {
        kind += FAST;
        if (count > s->block) {                          /* otherwise it is one block anyway */
            part = squeeze(m->data + HEAD, data, count, &spare);
        }
    }
    if (part) {
        length = (part + spare) / 3 * 2;
        kind += (spare + 1) * PACKED;
    } else {
        length = part = count < s->block ? count : s->block;
        memcpy(m->data + HEAD, data, part);
    }
    s->silent = s->fast && part < count && !s->silent;     /* every second block of a long row */
    if (s->silent) {
        kind += QUIET;
    }
    result = send(s, m, kind, s->sending, length);
    if (result < 0) {
        return s->error = result;
    }
    s->sending = (s->sending + 1) % NUMBERS;
    if (s->waiting++ == 0) {
        s->tries = s->hurried = 0;
        set_clock(s, FIRST_WAIT);
    }
    return part;
}

/* ---------------------------------------------------------------- the ends of a stream */

static void make_room(struct stream *s)
{
    s->in = &s->room[0];
    s->held = &s->room[1];
}

static void begin(struct stream *s, int handle, int station, int port, int id)
{
    s->handle = handle;
    s->station = station;
    s->port = port;
    s->id = id;
    s->repeats = s->own_handle = s->sending = s->expected = 0;
    s->waiting = s->tries = s->hurried = s->refused = 0;
    s->ended = s->finished = s->error = s->have = s->taken = 0;
    s->loose_have = s->loose_taken = 0;
    s->silent = 0;
    s->block = STREAM_BLOCK;
    s->fast = 0;
}

int stream_open(struct stream *s, int station, int port)
{
    int busy = 0;
    int silent = 0;
    int handle = dos_netopen(0);
    if (handle < 0) {
        return handle;
    }
    make_room(s);
    begin(s, handle, station, port, dos_random() % 9841);
    while (silent < TRIES && busy < QUEUE_UP && s->error == 0) {
        int event = say(s, OPEN, KNOWS);
        if (event >= 0) {
            event = next_event(s, FIRST_WAIT);
        }
        if (event == OPENED) {
            agree(s, s->in->data[2]);
            s->own_handle = 1;
            return 0;
        }
        if (event == BUSY) {
            busy++;
            dos_sleep(200);
        } else if (event == 0) {
            silent++;
        } else if (event < 0) {
            s->error = event;
        }
    }
    dos_close(handle);
    return s->error ? s->error : busy == QUEUE_UP ? E_DENIED : E_FAILED;
}

int stream_accept(struct stream *s, int handle, int milliseconds)
{
    int until = dos_millis() + milliseconds;
    make_room(s);
    s->handle = handle;
    while (1) {
        int left = until - dos_millis();
        int result = dos_netrecv(handle, s->in, milliseconds < 0 ? -1 : left > 0 ? left : 0);
        if (result <= 0) {
            return result;
        }
        if (!is_whole(s->in)) {
            continue;
        }
        if (s->in->data[0] == OPEN) {
            begin(s, handle, s->in->station, s->in->port, s->in->data[1]);
            agree(s, s->in->data[2]);
            result = say(s, OPENED, s->fast ? KNOWS : s->block);
            return result < 0 ? result : 1;
        }
        if (s->in->data[0] > 0 && (s->in->data[0] % FAST == DATA || s->in->data[0] % FAST == END)) {
            turn_away(s, GONE);            /* from a conversation that is over */
        }
    }
}

/* The number of an END counts like any other, so the reader knows that nothing is missing before it. */
int stream_end(struct stream *s)
{
    int result;
    if (s->error || s->ended) {
        return s->error;
    }
    s->ended = 1;
    transmit(s, END, NULL, 0);
    result = wait_for(s, 0);
    s->waiting = 0;
    s->error = 0;                          /* what has already arrived can still be read */
    s->finished = s->finished || result < 0;
    return result;
}

void stream_abort(struct stream *s)
{
    if (s->error == 0) {
        say(s, GONE, 0);
        s->error = E_FAILED;
    }
}

void stream_close(struct stream *s)
{
    stream_end(s);
    if (s->own_handle) {
        dos_close(s->handle);
        s->own_handle = 0;
    }
    s->error = E_BADHANDLE;
}

/* ---------------------------------------------------------------- reading and writing */

int stream_write(struct stream *s, const void *from, int count)
{
    int done = 0;
    if (s->ended) {
        return E_INVALID;
    }
    while (done < count && s->error == 0) {
        int part = transmit(s, DATA, (const char *)from + done, count - done);
        if (part > 0) {
            done += part;
        }
    }
    return s->error ? s->error : done;
}

int stream_flush(struct stream *s)
{
    return wait_for(s, 0);
}

int stream_puts(struct stream *s, const char *text)
{
    return stream_write(s, text, strlen(text));
}

/* The next characters of the block that is held. Packed ones go straight to the reader when he takes all of them. */
static void take_out(struct stream *s, char *to, int count)
{
    const char *from = s->held->data + HEAD;
    if (s->packed) {
        if (!s->loosened) {
            int groups = s->have / 6;
            int whole = count == s->have;
            char *all = whole ? to : s->data;
            if (groups) {
                __net_unpack(all, from, groups);
            }
            if (s->have % 6) {
                char last[6];
                __net_unpack(last, from + groups * 4, 1);
                memcpy(all + groups * 6, last, s->have % 6);
            }
            s->loosened = 1;
            if (whole) {
                return;
            }
        }
        from = s->data;
    }
    memcpy(to, from + s->taken, count);
}

int stream_read(struct stream *s, void *to, int most)
{
    while (s->have == s->taken) {
        int event;
        if (s->error) {
            return s->error;
        }
        if (s->finished) {
            return 0;
        }
        if (s->refused) {
            s->refused = 0;
            reply(s, MISSING, s->expected);  /* now there is room for the block that we did not take */
        }
        event = next_event(s, PATIENCE);
        if (event == 0) {
            return s->error = E_FAILED;
        }
    }
    if (most > s->have - s->taken) {
        most = s->have - s->taken;
    }
    take_out(s, to, most);
    s->taken += most;
    return most;
}

/* Bytes go in portions, each in one block: a tryte that tells how many trytes follow, then the bytes in the packing
   PACK_BYTES of pack.h with its end mark. A portion with a value that is no byte goes as it is, and its number is negative. */
#define PORTION (STREAM_BLOCK - 1)

int stream_write_bytes(struct stream *s, const void *from, int count)
{
    const char *p = from;
    char portion[STREAM_BLOCK + 9];
    struct bincode code;
    int done = 0;
    while (done < count) {
        int part = count - done < STREAM_BYTES ? count - done : STREAM_BYTES;
        int length = 0;
        int result;
        while (length < part && p[length] >= 0 && p[length] <= 255) {
            length++;
        }
        if (length == part) {
            bin_code_start(&code, CODE_PACK);
            length = bin_code(&code, portion + 1, p, part);
            length += bin_code_end(&code, portion + 1 + length);
            portion[0] = length;
        } else {
            length = part = part < PORTION ? part : PORTION;
            memcpy(portion + 1, p, part);
            portion[0] = -part;
        }
        result = stream_write(s, portion, length + 1);
        if (result < 0) {
            return result;
        }
        done += part;
        p += part;
    }
    return s->error ? s->error : s->ended ? E_INVALID : done;
}

/* Reads exactly so many trytes. */
static int read_exactly(struct stream *s, char *to, int count)
{
    while (count > 0) {
        int part = stream_read(s, to, count);
        if (part <= 0) {
            return part;
        }
        to += part;
        count -= part;
    }
    return 1;
}

static int damaged(struct stream *s)
{
    stream_abort(s);                       /* so that the other side does not wait */
    s->have = s->taken = 0;                /* nobody knows what the rest means */
    return s->error = E_DAMAGED;
}

int stream_read_bytes(struct stream *s, void *to, int most)
{
    if (s->loose_have == s->loose_taken) {
        char portion[PORTION];
        struct bincode code;
        char head;
        int length;
        int bytes;
        int result = read_exactly(s, &head, 1);
        if (result <= 0) {
            return result;
        }
        length = head < 0 ? -head : head;
        if (length > PORTION) {
            return damaged(s);
        }
        result = read_exactly(s, portion, length);
        if (result < 0) {
            return result;
        }
        bytes = result ? length : 0;
        if (head < 0) {
            memcpy(s->loose, portion, bytes);
        } else if (bytes) {
            bin_code_start(&code, CODE_UNPACK);
            bytes = bin_code(&code, s->loose, portion, length);      /* room: 60 groups of 7 and what bin_code_room adds */
            result = bytes < 0 ? -1 : bin_code_end(&code, s->loose + bytes);
            bytes = result < 0 ? 0 : bytes + result;
        }
        if (bytes == 0) {
            return damaged(s);
        }
        s->loose_have = bytes;
        s->loose_taken = 0;
    }
    if (most > s->loose_have - s->loose_taken) {
        most = s->loose_have - s->loose_taken;
    }
    memcpy(to, s->loose + s->loose_taken, most);
    s->loose_taken += most;
    return most;
}

int stream_gets(struct stream *s, char *line, int size)
{
    int length = 0;
    char c;
    int result;
    while ((result = stream_read(s, &c, 1)) > 0 && c != '\n') {
        if (length < size - 1) {
            line[length++] = c;
        }
    }
    line[length] = 0;
    return result < 0 ? result : result > 0 || length > 0;
}

/* ---------------------------------------------------------------- who is there */

/* A name comes from another computer: only what can be shown, and never too long. */
static void copy_name(char *name, const struct netmsg *m)
{
    int length = m->length - 1 < 16 ? m->length - 1 : 16;
    for (int i = 0; i < length; i++) {
        int c = m->data[1 + i];
        name[i] = c > ' ' && c != 127 ? c : '?';
    }
    name[length] = 0;
}

static int ask_all(int handle)
{
    struct netmsg *m = malloc(sizeof(struct netmsg));
    int result = E_NOMEM;
    if (m) {
        m->station = 0;
        m->port = NET_KERNEL;
        m->length = 1;
        m->data[0] = NET_WHO;
        result = dos_netsend(handle, m);
        free(m);
    }
    return result;
}

/* Asks everybody and collects the answers. The question goes out twice, because it can get lost like any other.
   With a name it returns the station of that name as soon as it has answered. */
static int collect(struct netstation *found, int milliseconds, const char *name)
{
    struct netmsg *m = malloc(sizeof(struct netmsg));
    int count = 0;
    int handle = dos_netopen(0);
    int start = dos_millis();
    int asked = 0;
    int result = handle;
    if (m == NULL) {
        result = E_NOMEM;
    }
    while (result >= 0) {
        int gone = dos_millis() - start;
        struct netstation new;
        int place = 0;
        if (gone >= milliseconds) {
            break;
        }
        if (asked == 0 || asked == 1 && gone >= milliseconds / 2) {
            asked++;
            result = ask_all(handle);
            continue;
        }
        result = dos_netrecv(handle, m, asked == 1 ? milliseconds / 2 - gone : milliseconds - gone);
        if (result <= 0 || m->length < 1 || m->data[0] != NET_IAM) {
            continue;
        }
        new.station = m->station;
        copy_name(new.name, m);
        if (name) {
            if (stricmp(name, new.name) == 0) {
                count = new.station;
                break;
            }
            continue;
        }
        while (place < count && found[place].station < new.station) {
            place++;
        }
        if (place < count && found[place].station == new.station || count == NET_STATIONS) {
            continue;
        }
        memmove(&found[place + 1], &found[place], (count - place) * sizeof(struct netstation));
        found[place] = new;
        count++;
    }
    if (handle >= 0) {
        dos_close(handle);
    }
    free(m);
    return result < 0 ? result : count;
}

int net_look(struct netstation *found, int milliseconds)
{
    return collect(found, milliseconds, NULL);
}

int net_find(const char *who)
{
    struct netinfo info;
    dos_netinfo(&info);
    if (isdigit(*who)) {
        char *end;
        int station = strtol(who, &end, 10);
        return *end == 0 && station >= 1 && station <= NET_STATIONS ? station : E_NOTFOUND;
    }
    if (info.station == 0) {
        return E_FAILED;
    }
    if (*who && stricmp(who, info.name) == 0) {
        return info.station;
    }
    if (*who) {
        int station = collect(NULL, 2000, who);
        if (station != 0) {
            return station;
        }
    }
    return E_NOTFOUND;
}

int net_plugged(void)
{
    struct netinfo info;
    dos_netinfo(&info);
    if (info.station == 0) {
        fprintf(stderr, "Nothing is plugged into the network socket. Choose the network in the settings of the web page.\n");
    }
    return info.station;
}
