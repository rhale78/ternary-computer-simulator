/* serial.c - OPEN "COM1:9600,N,8,1": the serial port as a file. Reading and writing never sleep in the kernel for long, so
   that Ctrl+C is heard while the other side is silent. */
#include "basic.h"

#define USUAL_RATE 81                  /* cycles for one trit: the speed of LINK, and of COPY to COM1 */
#define CYCLES     5000000             /* in a second */
#define IN_QUEUE   2187                /* of the kernel */
#define OUT_QUEUE  729

static int port = -1;                  /* the handle, -1: not open */
static char came[243];                 /* fetched from the kernel ... */
static int came_at;                    /* ... and read up to here */
static int came_count;
static int after_return;               /* a line has ended with CHR$(13): a CHR$(10) that follows belongs to it */
static struct text *pending;           /* what PRINT # has collected */
static int pending_at;                 /* and how much of it is sent */
static int most_unsent;                /* half a second of it: closing the port waits until all is sent */
static struct serialinfo before;       /* what was lost when we looked last */

int is_port(const char *name)
{
    return strnicmp(name, "COM", 3) == 0 && isdigit(name[3]) && (name[4] == ':' || name[3] == '1' && name[4] == 0);
}

/* --- the options --- */

/* 1 when the number is there and not above the limit, or when there is none */
static int is_number(const char *text, int limit)
{
    return text[strspn(text, "0123456789")] == 0 && strlen(text) < 9 && atoi(text) <= limit;
}

static int rate_of(const char *text)
{
    int speed = atoi(text);
    if (*text == 0) {
        return USUAL_RATE;
    }
    if (!is_number(text, 185000) || speed < 600) {
        fail("The speed of COM1 goes from 600 to 185000. COM1: alone means 61728");
    }
    return (CYCLES + speed / 2) / speed;
}

/* Behind the four that have their places. What is about wires that this port does not have may only say "do not look at it". */
static void other_option(const char *text)
{
    static const char wires[] = "CD CS DS OP";
    const char *value = text + 2;
    char kind[3];
    if (*text == 0 || strcmp(text, "RS") == 0 || strcmp(text, "BIN") == 0 || strcmp(text, "LF") == 0) {
        return;
    }
    strlcpy(kind, text, sizeof(kind));
    if (strlen(kind) == 2 && isdigit(*value) || *value == 0) {
        if (strstr(wires, kind)) {
            if (!is_number(value, 0)) {
                failf("COM1 has no such wire: %s can only be 0", kind);
            }
            return;
        }
        if (strcmp(kind, "RB") == 0 || strcmp(kind, "TB") == 0) {
            int places = *kind == 'R' ? IN_QUEUE : OUT_QUEUE;
            if (!is_number(value, places)) {
                failf("The queue of COM1 for %s has %d places", kind, places);
            }
            return;
        }
    }
    failf("COM1 does not know the option %s", text);
}

/* COM1:speed,parity,data,stop,... Returns the cycles for one trit. */
static int read_options(const char *p)
{
    int rate = USUAL_RATE;
    for (int i = 0; *p; i++) {
        char word[15];
        int length = 0;
        for (; *p && *p != ','; p++) {
            if (*p != ' ' && length < sizeof(word) - 1) {
                word[length++] = toupper(*p);
            }
        }
        word[length] = 0;
        p += *p == ',';
        if (i == 0) {
            rate = rate_of(word);
        } else if (i > 3) {
            other_option(word);
        } else if (*word && i == 1 && strcmp(word, "N")) {
            fail("COM1 checks each character by itself: the parity can only be N");
        } else if (*word && i == 2 && strcmp(word, "8")) {
            fail("COM1 sends whole trytes: the number of data bits can only be 8");
        } else if (*word && i == 3 && strcmp(word, "1")) {
            fail("COM1 has one stop trit: the number of stop bits can only be 1");
        }
    }
    return rate;
}

/* --- open and close --- */

void port_open(const char *name)
{
    int rate;
    int result;
    if (name[3] != '1') {
        fail("There is only one serial port, COM1");
    }
    rate = read_options(name[4] ? name + 5 : "");
    if (port >= 0) {
        fail("COM1 is open already");
    }
    result = dos_open("COM1", O_RDWR);
    if (result == E_DENIED) {
        fail("COM1 is in use by another program or by IPCONFIG /SERIAL");
    }
    if (result < 0) {
        failf("I cannot open COM1: %s", strerror(result));
    }
    port = result;
    dos_serialset(port, rate, 0);
    dos_serialinfo(&before);
    came_at = came_count = after_return = 0;
    most_unsent = CYCLES / 2 / (12 * rate);
    if (most_unsent > OUT_QUEUE) {
        most_unsent = OUT_QUEUE;
    }
}

/* What a stopped PRINT # had not sent is forgotten. */
void port_close(void)
{
    text_drop(pending);
    pending = NULL;
    pending_at = 0;
    if (port >= 0) {
        dos_close(port);
        port = -1;
    }
}

/* --- reading --- */

static void look_for_losses(void)
{
    struct serialinfo info;
    int full;
    int damaged;
    dos_serialinfo(&info);
    full = info.full - before.full;
    damaged = info.damaged + info.lost - before.damaged - before.lost;
    before = info;
    if (full) {
        fail("COM1: more has come than its queue can hold. Some characters are lost");
    }
    if (damaged) {
        fail("COM1: a character has arrived damaged. Have both sides the same speed?");
    }
}

/* Is there a character? Waits so many milliseconds for one. */
static int ready(int milliseconds)
{
    for (;;) {
        if (came_at == came_count) {
            look_for_losses();
            came_at = 0;
            came_count = dos_serialrecv(port, came, sizeof(came), milliseconds);
            if (came_count <= 0) {
                came_count = 0;
                return 0;
            }
        }
        if (!after_return) {
            return 1;
        }
        after_return = 0;
        if (came[came_at] != '\n') {
            return 1;
        }
        came_at++;
    }
}

/* The next character. In a text, both CHR$(13) and CHR$(13) + CHR$(10) are the end of a line. */
int port_get(int in_text)
{
    int c;
    while (!ready(0)) {
        pause_ms(0);                   /* Ctrl+C */
        if (ready(20)) {
            break;
        }
    }
    c = came[came_at++];
    if (in_text && c == '\r') {
        after_return = 1;
        c = '\n';
    }
    return c;
}

/* The one that was just read, unless it was the end of a line */
void port_unget(void)
{
    came_at--;
}

int port_waiting(void)
{
    struct serialinfo info;
    if (!ready(0)) {
        return 0;
    }
    dos_serialinfo(&info);
    return came_count - came_at + info.waiting;
}

/* --- writing --- */

int port_room(void)
{
    struct serialinfo info;
    dos_serialinfo(&info);
    return info.unsent < most_unsent ? most_unsent - info.unsent : 0;
}

void port_put(const char *text, int length)
{
    pending = text_join(pending, text_from(text, length));
}

/* At the end of PRINT #. Ctrl+C may interrupt it; then CONT calls it again, and it goes on where it was. */
void port_send(void)
{
    while (pending) {
        int part = port_room();
        int left = pending->length - pending_at;
        if (part == 0) {
            pause_ms(10);
            continue;
        }
        part = part < left ? part : left;
        if (dos_write(port, pending->at + pending_at, part) != part) {
            fail("I cannot write into this file");
        }
        pending_at += part;
        if (part == left) {
            text_drop(pending);
            pending = NULL;
            pending_at = 0;
        }
    }
}
