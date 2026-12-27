/* fail.c - how an error leaves the place where it happens. */
#include "basic.h"

jmp_buf way_out;                       /* where fail() and leave() jump to */
static char message[243];

void fail(const char *text)
{
    strlcpy(message, text, sizeof(message));
    longjmp(way_out, 1);
}

void failf(const char *format, ...)
{
    va_list args;
    va_start(args, format);
    vsnprintf(message, sizeof(message), format, args);
    va_end(args);
    longjmp(way_out, 1);
}

void leave(int how)
{
    longjmp(way_out, how);
}

void set_message(const char *text)
{
    strlcpy(message, text, sizeof(message));
}

const char *last_message(void)
{
    return message;
}

/* Runs work() and catches how it ends: 0 normally, 1 after an error (the text is in message), or STOPPED ...
   Afterwards errors go to where they went before, so that one attempt may contain another. */
int attempt(void (*work)(void))
{
    jmp_buf outer;
    int how;
    memcpy(outer, way_out, sizeof(way_out));
    how = setjmp(way_out);
    if (how == 0) {
        work();
    }
    memcpy(way_out, outer, sizeof(way_out));
    return how;
}

static struct {
    const char *text;
    union cell *value;
    int type;
    int used;
} number;

static void read_it(void)
{
    number.used = read_number(number.text, number.value, number.type);
}

int try_number(const char *text, union cell *value, int type)
{
    number.text = text;
    number.value = value;
    number.type = type;
    return attempt(read_it) ? 0 : number.used;
}
