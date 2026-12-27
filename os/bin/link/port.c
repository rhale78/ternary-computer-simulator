/* port.c - the serial port, one tryte at a time, and messages of three. */
#include "link.h"

int cycles;                                /* for the assembly line below */
int line_wanted;

static int port = -1;                      /* the handle of COM1 */
static char came[BLOCK + 2];                     /* fetched from the kernel, but not asked for yet */
static int came_at, came_count;
static char going[81];                     /* and the other way round */
static int going_count;
static struct serialinfo before;           /* when line_errors() was asked last */

int now(void)
{
    asm("MFS A, CYC\n ST [cycles], A");
    return cycles;
}

int line_user(char *name)
{
    struct serialinfo info;
    struct procinfo p;
    dos_serialinfo(&info);
    strcpy(name, "another program");
    for (int i = 0; info.pid && dos_procinfo(i, &p) > 0; i++) {
        if (p.pid == info.pid) {
            strncpy(name, p.name, 17);
            name[17] = 0;
        }
    }
    return info.pid != 0;
}

int line_open(int in_chip)
{
    char name[18];
    port = dos_open("COM1", O_RDWR);
    if (port < 0) {
        if (line_user(name)) {
            fprintf(stderr, "The serial port is in use by %s.%s\n", name,
                    strcmp(name, "TCPIP") ? "" : " IPCONFIG /SERIAL OFF ends that.");
        } else {
            perror("COM1");
        }
        return 0;
    }
    dos_serialset(port, USUAL_RATE, in_chip);
    line_flush();
    line_errors(NULL);
    return 1;
}

int line_cable(void)
{
    struct serialinfo info;
    dos_serialinfo(&info);
    return info.plug;
}

int line_errors(int *lost)
{
    struct serialinfo info;
    int damaged;
    dos_serialinfo(&info);
    damaged = info.damaged - before.damaged;
    if (lost) {
        *lost = info.lost + info.full - before.lost - before.full;
    }
    before = info;
    return damaged;
}

void line_push(void)
{
    if (going_count) {
        dos_write(port, going, going_count);
        going_count = 0;
    }
}

void line_put(int tryte)
{
    going[going_count++] = tryte;
    if (going_count == sizeof(going)) {
        line_push();
    }
}

void line_send(const char *data, int count)
{
    line_push();
    dos_write(port, data, count);
}

static int fetch(int milliseconds)
{
    line_push();
    if (came_count == 0) {
        came_at = 0;
        if (line_wanted <= 0) {
            line_wanted = 3;                   /* a message */
        }
        came_count = dos_serialrecv(port, came, line_wanted < sizeof(came) ? line_wanted : sizeof(came), milliseconds);
        if (came_count < 0) {
            came_count = 0;
        }
        line_wanted -= came_count;
    }
    return came_count > 0;
}

int line_waiting(void)
{
    return fetch(0);
}

int line_get(int limit)
{
    int start;
    if (came_count == 0) {
        start = now();
        while (!fetch(limit < SECOND / 10 ? limit / (SECOND / 1000) : 100)) {
            int lost;
            if (now() - start >= limit) {
                return SILENT;
            }
            if (line_errors(&lost) || lost) {
                return DAMAGED;            /* no need to wait for what will not come */
            }
            if (cancelled()) {
                return SILENT;
            }
        }
    }
    came_count--;
    return came[came_at++];
}

void line_flush(void)
{
    came_count = 0;
    while (fetch(100)) {
        came_count = 0;
    }
}

void line_say(int word, int number)
{
    line_put(word);
    line_put(number);
    line_put(-(word + number));            /* a tryte has the lowest nine trits */
    line_push();
}

static int is_message(int word, int number, int check)
{
    return word >= SAY_ASK && word <= SAY_HELLO && (char)(word + number + check) == 0;
}

int line_second(int word, int *number)
{
    int second = line_get(SECOND);
    int check = second == SILENT ? SILENT : line_get(SECOND);
    if (check == SILENT || !is_message(word, second, check)) {
        return 0;
    }
    *number = second;
    return 1;
}

/* Esc or Ctrl+C. Other keys are taken and mean nothing. */
int cancelled(void)
{
    static int stopped;                    /* asked in one place, but answered in another */
    int key;
    while (!stopped && (key = dos_readkey(KEY_NOWAIT)) != 0) {
        /* negative: somebody wants to end this program */
        stopped = key < 0 || KEY_CODE(key) == KEY_ESC || KEY_CODE(key) == 'C' && HAS_CTRL(key);
    }
    return stopped;
}

int line_hear(int *number, int ticks)
{
    int a = 0;
    int b = 0;
    int c = 0;
    while (1) {
        while (line_waiting()) {
            a = b;
            b = c;
            c = line_get(0);
            if (is_message(a, b, c)) {
                *number = b;
                return a;
            }
        }
        if (cancelled()) {
            return CANCELLED;
        }
        if (ticks-- <= 0) {
            return SILENT;
        }
        dos_sleep(TICK);
    }
}

int line_ready(const char *command)
{
    int cable = line_cable();
    if (cable == UNPLUGGED) {
        fprintf(stderr, "Nothing is plugged into the serial socket. Choose the cable in the settings of the web page.\n");
    } else if (cable == LOOPBACK) {
        fprintf(stderr, "There is a loopback plug in the serial socket. LINK %s needs another computer.\n", command);
    }
    return cable == CONNECTED;
}

/* Multiplying by a number without the factor three loses nothing, so one wrong tryte always changes the result,
   and so does the order. */
int check_step(int check, int tryte)
{
    return (check + tryte) * 797161 + 1;
}
