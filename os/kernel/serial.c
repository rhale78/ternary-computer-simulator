/* serial.c - the serial port U15, for programs: the device COM1, and for TCP/IP: serialip.c.
 *
 * The port belongs to the program that has opened it, or to TCP/IP. Whoever comes second is told so. When the
 * owner ends, the port is free again; what was still to be sent goes out first if it has ended by itself, and is forgotten
 * if it was killed.
 *
 * The chip keeps three received trytes, and a fourth is lost: at the usual speed the kernel has 2,900 cycles to come.
 * So every one is fetched by the interrupt of line 5 and waits here, in a queue that is long enough for a program that
 * does something else for a moment.
 *
 * The chip does not say when it has room for the next tryte to send. While something is to be sent, a counter of U17 is the
 * clock: it runs as long as one character, so the sender never rests. A program that wants that counter gets it, and then
 * another one is taken. If a program has all three, the timer does it, with two trytes in 10 ms. */
#include "kernel.h"

#define PORT_DATA     90
#define PORT_STATUS   91
#define PORT_RATE     92
#define PORT_CONTROL  93
#define PORT_ERRORS   94
#define LISTEN        1             /* interrupt while a received tryte waits */
#define ROUND         3             /* the outgoing wire comes back inside the chip */

#define INSIZE        2187
#define OUTSIZE       729
#define USUAL_RATE    81            /* cycles per trit */
#define LOWEST_RATE   27            /* below this a character is over before the kernel has fetched the last one */
#define CHARACTER     12            /* trits */

int serial_user;                    /* 0: the port is free */
static struct serialinfo state;     /* what serialinfo() tells */
static int console;                 /* of the owner */
static char *in, *out;              /* the queues; they stay when they have been needed once */
static int in_from, in_to, out_from, out_to;
static int sending;                 /* something is to be sent, or the last character is still going out */
static int character;               /* how long one takes on the wire, in cycles */
static int reader;                  /* somebody sleeps until so many have come */
static int writer;                  /* ... until there is room */

/* The chip forgets its counters when they are read, so they are added up here. They stop at 13. */
static void look_for_errors(void)
{
    int errors = __in(PORT_ERRORS);
    state.damaged += errors % 27;
    state.lost += errors / 27;
}

/* ---------------------------------------------------------------- the chip. Interrupts are off in all of this */

/* The next one to be sent, or NO_TRYTE. */
static int next_tryte(void)
{
    int tryte;
    if (serial_user == SERIAL_IP) return serialip_next();
    if (state.unsent == 0) return NO_TRYTE;
    tryte = out[out_from];
    if (++out_from == OUTSIZE) out_from = 0;
    state.unsent--;
    return tryte;
}

/* Gives the chip as much as it takes: one that goes out now, and one that waits behind it. sender: that trit of STATUS, 0 when
   one goes out, + when none does. */
static void feed(int sender)
{
    int fed = 0;
    while (sender >= 0) {
        int tryte = next_tryte();
        if (tryte == NO_TRYTE) {
            if (sender > 0) {                       /* the last trit is out as well */
                sending = 0;
                counter_return();
                wakeup(&sending);
                return;
            }
            break;
        }
        __out(PORT_DATA, tryte);
        state.sent++;
        fed = 1;
        sender--;                                   /* one goes out now, or one waits: no need to ask the chip */
    }
    /* While trytes come in as fast as others go out, their interrupts do all the work, and the clock never gets to its end. */
    if (fed) counter_lend(character + character / 9, character);
    if (writer && state.unsent < OUTSIZE / 2) {
        writer = 0;
        wakeup(out);
    }
}

/* Something new is to be sent. */
void serial_go(void)
{
    if (!sending) {
        sending = 1;
        feed(__trit(__in(PORT_STATUS), 2));
    }
}

static void keep(int tryte)
{
    if (serial_user == SERIAL_IP) {
        serialip_hear(tryte);
        return;
    }
    if (state.waiting == INSIZE) {
        state.full++;
        return;
    }
    in[in_to] = tryte;
    if (++in_to == INSIZE) in_to = 0;
    if (state.waiting++ == 0) con_stir(&consoles[console]);     /* its program may be waiting for a key or for this */
}

static void wake_reader(void)
{
    reader = 0;
    wakeup(in);
}

/* Also called by the timer, the clock of the sender and schedule(): several interrupts and changes of process one after the
   other take longer than the chip can wait. */
void serial_interrupt(void)
{
    /* not longer than three: at a high speed the next one comes while we are here */
    int status = 0;
    for (int i = 0; i < 3; i++) {
        status = __in(PORT_STATUS);
        if (status % 9 == 0) break;
        state.received++;
        keep(__in(PORT_DATA));
    }
    if (reader && state.waiting >= reader) wake_reader();
    if (sending) feed(__trit(status, 2));
}

/* 100 times a second, while the port is in use. */
void serial_tick(void)
{
    serial_interrupt();
    if (reader && state.waiting) wake_reader();
    if (serial_user == SERIAL_IP) serialip_tick();
    look_for_errors();
}

/* ---------------------------------------------------------------- who has the port */

static void set_line(int rate, int round)
{
    __out(PORT_RATE, rate);
    __out(PORT_CONTROL, LISTEN + (round ? ROUND : 0));
    character = CHARACTER * rate;
    state.rate = rate;
    state.round = round;
}

/* user: a pid, or SERIAL_IP, which needs no queues here. */
int serial_open(int user)
{
    if (serial_user) return E_DENIED;
    if (in == NULL && user != SERIAL_IP) {
        in = (char *)mem_alloc(&kernel_heap, INSIZE + 1, 1);
        if (in == NULL) return E_NOMEM;
        out = (char *)mem_alloc(&kernel_heap, OUTSIZE + 1, 1);
        if (out == NULL) {
            mem_free(&kernel_heap, (int)in, 1);
            in = NULL;
            return E_NOMEM;
        }
    }
    int f = irq_off();
    console = current->console;
    state.waiting = state.unsent = 0;
    in_from = in_to = out_from = out_to = 0;
    state.pid = user == SERIAL_IP ? inet_pid() : user;
    serial_user = user;
    look_for_errors();
    /* What has come before nobody has asked for. */
    for (int i = 0; i < 3; i++) __in(PORT_DATA);
    set_line(USUAL_RATE, 0);
    __out(PORT_PENDING, BIT_SERIAL);
    __out(PORT_ENABLE, __in(PORT_ENABLE) | BIT_SERIAL);
    irq_restore(f);
    return 0;
}

/* Sleeps until everything has been sent. A kill cuts that short, and what has not begun by then is forgotten. */
static int drain(void)
{
    int result = 0;
    while (sending) {
        if (result == 0 && state.unsent) result = sleep_on(&sending, 1);
        else sleep_on(&sending, 0);
        if (result < 0) state.unsent = 0;
    }
    return result;
}

void serial_close(void)
{
    int f = irq_off();
    if (this_program->ending == 2) state.unsent = 0;
    drain();
    look_for_errors();
    __out(PORT_CONTROL, 0);
    __out(PORT_RATE, USUAL_RATE);
    __out(PORT_ENABLE, __in(PORT_ENABLE) - BIT_SERIAL);
    state.pid = serial_user = 0;
    state.waiting = 0;
    irq_restore(f);
}

/* ---------------------------------------------------------------- calls. The caller has looked at the memory */

/* Sleeps until something is there, at most ms milliseconds, or for ever when ms is negative. Returns how many trytes there
   were, n at most, and 0 when the time was over. Waking somebody for each single tryte would take more time than the tryte
   itself. So it goes on as soon as all n are there, and with fewer at the next tick of the timer. */
int serial_receive(char *to, int n, int ms)
{
    int f = irq_off();
    int until = ms < 0 ? NEVER : ms == 0 ? ticks : ticks + 1 + ms / 10 + (ms % 10 > 0);
    int result = 0;
    while (state.waiting == 0 && ticks < until && result == 0) {
        if (reader == 0 || n < reader) reader = n < INSIZE / 3 ? n : INSIZE / 3;
        current->wake_at = until;
        result = sleep_on(in, 1);
        current->wake_at = 0;
    }
    if (n > state.waiting) n = state.waiting;
    irq_restore(f);
    if (result < 0 || n == 0) return result;
    int first = INSIZE - in_from;               /* up to the end of the ring, then from its start */
    if (first > n) first = n;
    kcopy(to, in + in_from, first);
    kcopy(to + first, in, n - first);
    in_from = in_from + n < INSIZE ? in_from + n : in_from + n - INSIZE;
    f = irq_off();
    state.waiting -= n;
    irq_restore(f);
    return n;
}

/* Returns when all of it is in the queue. */
int serial_send(char *from, int n)
{
    int done = 0;
    while (done < n) {
        int f = irq_off();
        while (state.unsent == OUTSIZE) {
            writer = 1;
            if (sleep_on(out, 1) < 0) {
                irq_restore(f);
                return E_INTR;
            }
        }
        irq_restore(f);
        int part = OUTSIZE - state.unsent;
        if (part > OUTSIZE - out_to) part = OUTSIZE - out_to;
        if (part > n - done) part = n - done;
        kcopy(out + out_to, from + done, part);
        out_to = out_to + part < OUTSIZE ? out_to + part : 0;
        done += part;
        f = irq_off();
        state.unsent += part;
        serial_go();
        irq_restore(f);
    }
    return done;
}

/* The speed in cycles per trit, and the switch that joins the two wires inside the chip. First goes out what was written before. */
int serial_set(int rate, int round)
{
    if (rate < LOWEST_RATE || rate > 9841 || round < 0 || round > 1) return E_INVALID;
    int f = irq_off();
    int result = drain();
    if (result == 0) set_line(rate, round);
    irq_restore(f);
    return result;
}

/* Everybody may ask, also when the port is free. */
int serial_info(struct serialinfo *info)
{
    int f = irq_off();
    look_for_errors();
    state.rate = __in(PORT_RATE);
    state.plug = __trit(__in(PORT_STATUS), 3);
    *info = state;
    irq_restore(f);
    return 0;
}
