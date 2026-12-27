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

#define HEAD     5
#define NUMBERS  6561                      /* blocks are counted modulo this, a multiple of STREAM_WINDOW */
#define FIRST_WAIT 500                     /* milliseconds until all is sent again; twice as long every time ... */
#define LONG_WAIT  4000                    /* ... up to this */
#define TRIES    8
#define PATIENCE 60000                     /* how long a reader waits for the next block */
#define QUEUE_UP 100                       /* how often to knock at a busy door, every 200 ms */

/* ---------------------------------------------------------------- one block */

/* The chips check every frame on the wire. This check goes from program to program, so it also covers the way through
   the memory of both. Multiplying by a number without the factor three loses nothing, so the order counts as well. */
static int check_of(const struct netmsg *m)
{
    int check = m->length;
    for (int i = 0; i < m->length; i++) {
        if (i < 3 || i >= HEAD) {
            check = (check + m->data[i]) * 797161 + 1;
        }
    }
    return check;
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

/* A message without data. It uses the room of the one that came last, so that one must have been dealt with. */
static int say(struct stream *s, int kind, int number)
{
    return send(s, &s->in, kind, number, 0);
}

static int is_whole(const struct netmsg *m)
{
    int check = check_of(m);
    return m->length >= HEAD && m->length <= HEAD + STREAM_BLOCK && m->data[3] == (char)check && m->data[4] == (char)(check >> 9);
}

/* An answer to somebody we are not talking with. His station, port and id are still in the message. */
static void turn_away(struct stream *s, int kind)
{
    post(s->handle, &s->in, kind, 0, 0);
}

/* How far b is behind a, round the circle of the numbers. */
static int after(int a, int b)
{
    return (a - b + NUMBERS) % NUMBERS;
}

/* ---------------------------------------------------------------- the window */

static void set_clock(struct stream *s, int wait)
{
    s->wait = wait;
    s->alarm = dos_millis() + wait;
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

/* A block of the other side. Returns 1 when it is the next one and there is room for it. */
static int hear_block(struct stream *s)
{
    struct netmsg *m = &s->in;
    int ahead = after(m->data[2], s->expected);
    if (ahead > NUMBERS / 2) {
        say(s, ACK, after(s->expected, 1));              /* we have it already. Perhaps our ACK was lost */
    } else if (s->have != s->taken) {
        s->refused = 1;                                  /* stream_read asks for it when there is room */
    } else if (ahead) {
        say(s, MISSING, s->expected);
    } else {
        s->have = m->length - HEAD;
        s->taken = 0;
        memcpy(s->data, m->data + HEAD, s->have);
        s->finished = m->data[0] == END;
        say(s, ACK, s->expected);
        s->expected = (s->expected + 1) % NUMBERS;
        return 1;
    }
    return 0;
}

/* Deals with the next datagram and returns its kind when it matters to the caller, 0 after that many milliseconds,
   or an error. Whatever a block needs is done here, so it does not matter whether we are reading or writing just now. */
static int next_event(struct stream *s, int milliseconds)
{
    int until = dos_millis() + milliseconds;
    while (1) {
        struct netmsg *m = &s->in;
        int now = dos_millis();
        int left = until - now;
        int result = 0;
        int kind;
        if (s->waiting) {
            if (now >= s->alarm) {
                result = ring(s);
            }
            if (s->alarm - now < left) {
                left = s->alarm - now;
            }
        }
        if (result >= 0) {
            result = dos_netrecv(s->handle, m, left > 0 ? left : 0);
        }
        if (result < 0) {
            return s->error = result;
        }
        if (result == 0) {
            if (dos_millis() >= until) {
                return 0;
            }
            continue;
        }
        result = m->station == s->station && m->port == s->port;
        if (result && m->length == 0) {
            return s->error = E_NOTFOUND;  /* the kernel there says that nobody has this port */
        }
        if (!is_whole(m)) {
            continue;                      /* as good as lost */
        }
        kind = m->data[0];
        if (!result || m->data[1] != s->id) {
            if (kind == OPEN) {
                turn_away(s, BUSY);
            }
        } else if (kind == OPEN) {
            say(s, OPENED, 0);             /* it did not hear our first answer */
        } else if (kind == GONE) {
            return s->error = E_FAILED;
        } else if (kind == ACK) {
            hear_ack(s, m->data[2]);
            return ACK;
        } else if (kind == MISSING) {
            if (hear_missing(s, m->data[2]) < 0) {
                return s->error = E_FAILED;
            }
        } else if (kind == DATA || kind == END) {
            if (hear_block(s)) {
                return kind;
            }
        } else {
            return kind;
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

/* Sends a block as soon as there is room in the window. */
static int transmit(struct stream *s, int kind, const char *data, int count)
{
    struct netmsg *m = &s->out[s->sending % STREAM_WINDOW];
    int result = wait_for(s, STREAM_WINDOW - 1);
    if (result < 0) {
        return result;
    }
    memcpy(m->data + HEAD, data, count);
    result = send(s, m, kind, s->sending, count);
    if (result < 0) {
        return s->error = result;
    }
    s->sending = (s->sending + 1) % NUMBERS;
    if (s->waiting++ == 0) {
        s->tries = s->hurried = 0;
        set_clock(s, FIRST_WAIT);
    }
    return 0;
}

/* ---------------------------------------------------------------- the ends of a stream */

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
}

int stream_open(struct stream *s, int station, int port)
{
    int busy = 0;
    int silent = 0;
    int handle = dos_netopen(0);
    if (handle < 0) {
        return handle;
    }
    begin(s, handle, station, port, dos_random() % 9841);
    while (silent < TRIES && busy < QUEUE_UP && s->error == 0) {
        int event = say(s, OPEN, 0);
        if (event >= 0) {
            event = next_event(s, FIRST_WAIT);
        }
        if (event == OPENED) {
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
    s->handle = handle;
    while (1) {
        int left = until - dos_millis();
        int result = dos_netrecv(handle, &s->in, milliseconds < 0 ? -1 : left > 0 ? left : 0);
        if (result <= 0) {
            return result;
        }
        if (!is_whole(&s->in)) {
            continue;
        }
        if (s->in.data[0] == OPEN) {
            begin(s, handle, s->in.station, s->in.port, s->in.data[1]);
            result = say(s, OPENED, 0);
            return result < 0 ? result : 1;
        }
        if (s->in.data[0] == DATA || s->in.data[0] == END) {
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
        int part = count - done < STREAM_BLOCK ? count - done : STREAM_BLOCK;
        transmit(s, DATA, (const char *)from + done, part);
        done += part;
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
            say(s, MISSING, s->expected);  /* now there is room for the block that we did not take */
        }
        event = next_event(s, PATIENCE);
        if (event == 0) {
            return s->error = E_FAILED;
        }
    }
    if (most > s->have - s->taken) {
        most = s->have - s->taken;
    }
    memcpy(to, s->data + s->taken, most);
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
