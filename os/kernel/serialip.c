/* serialip.c - TCP/IP over the serial line: frames, and the agreement about who has which address. Off until IPCONFIG
 * switches it on; docs/spec/13-internet.md, "Over the serial line", is the contract.
 *
 *      MARK datagram MARK            the bytes of the datagram packed as in a frame of the network
 *      MARK HELLO ... MARK           every second: who I am, and whom I hear
 *
 * No packed tryte has the value of MARK. So a frame needs no escapes as in SLIP, and after any damage the next mark is
 * where everything is right again. What is in a frame is checked by inet.c, which takes it for hostile.
 *
 * The line is a network of its own, 10.18.1.0/30, with side 1 and side 2. Side 1 is who was switched on first; that is also
 * who keeps the address when the other computer starts again. The numbers of a hello are {seconds since switched on, a
 * random number}. The seconds stand still from the moment the other side is heard, so both compare the same numbers. A side
 * is up when the other one repeats exactly its numbers; so both directions work. Who hears his own numbers has a plug on
 * the cable that sends everything back.
 *
 * serialip_next() and serialip_hear() are called for every single tryte by the interrupt. Interrupts are off in all that
 * is static here. */
#include "kernel.h"

#define MARK      (17000 - 19683)
#define HELLO     (17001 - 19683)       /* the first tryte of such a frame */
#define HELLOSIZE 6                     /* HELLO, our two numbers, the two we have heard last or 0 0, sum of the four */
#define HELLOSUM  6561
#define LONGEST   (NETFRAME - 1 - NETHEAD)
#define QUEUE     9                     /* datagrams that wait for the line, before a program has to wait */
#define SILENCE   (5 * HZ)              /* without a hello: the other side is gone */

static int on;
static int side;                        /* 1 or 2, 0 while nobody answers */
static int since;                       /* tick when it was switched on */
static int waited, lot;                 /* our numbers */
static int their_waited, their_lot;     /* their_lot 0: nobody has been heard */
static int heard_at, next_hello;
static int say;                         /* a hello is due */

static struct packet *first, *last;     /* to be sent */
static int count;
static struct packet *going;            /* on its way out, or NULL: a hello */
static char hello[HELLOSIZE];
static char *at;
static int left;                        /* trytes of the frame that are still to go out, with the mark at its end */

static struct packet *coming;
static int got;                         /* trytes of the frame that is coming in, also those that had no place */

static void down(void)
{
    side = 0;
    while (first) {
        struct packet *p = first;
        first = p->next;
        net_free(p);
    }
    count = 0;
    wakeup(&first);
}

static void new_lot(void)
{
    lot = __in(PORT_RANDOM) % 9841;
    lot = lot < 0 ? -lot : lot + 1;
}

/* ---------------------------------------------------------------- out */

static void write_hello(void)
{
    if (their_lot == 0) {
        waited = (ticks - since) / HZ;
        if (waited > 9841) waited = 9841;
    }
    hello[0] = HELLO;
    hello[1] = waited;
    hello[2] = lot;
    hello[3] = their_waited;
    hello[4] = their_lot;
    hello[5] = (waited + lot + their_waited + their_lot) % HELLOSUM;
}

/* The next tryte for the chip, or NO_TRYTE. */
int serialip_next(void)
{
    if (left) return --left ? *at++ : MARK;
    if (going) net_free(going);
    going = NULL;
    if (!on) return NO_TRYTE;
    if (say) {
        say = 0;
        write_hello();
        at = hello;
        left = HELLOSIZE + 1;
        return MARK;
    }
    if (first == NULL) return NO_TRYTE;
    going = first;
    first = going->next;
    if (--count == QUEUE - 1) wakeup(&first);
    at = going->data + NETHEAD;
    left = going->length - NETHEAD + 1;
    return MARK;
}

/* A datagram from inet.c. The kernel's own answers do not wait: when there are too many, they are lost. */
void serialip_ship(struct packet *p)
{
    int f = irq_off();
    if (side == 0 || count >= 2 * QUEUE) net_free(p);
    else {
        p->next = NULL;
        if (first) last->next = p;
        else first = p;
        last = p;
        count++;
        serial_go();
    }
    irq_restore(f);
}

/* What is passed on for others gets no more room than a program has, or programs would wait for ever. */
int serialip_full(void)
{
    return count >= QUEUE;
}

/* Before a program sends: sleeps until there is room, or until the other side has gone. */
int serialip_wait(void)
{
    int f = irq_off();
    int result = 0;
    while (count >= QUEUE && result == 0) result = sleep_on(&first, 1);
    irq_restore(f);
    return result;
}

/* ---------------------------------------------------------------- in */

static void hear_hello(char *h)
{
    for (int i = 1; i < HELLOSIZE; i++) {
        if (h[i] < 0) return;
    }
    if (h[2] == 0 || h[5] != (h[1] + h[2] + h[3] + h[4]) % HELLOSUM) return;
    if (h[1] == waited && h[2] == lot) {                    /* ourselves. Another computer will not draw the same twice */
        their_waited = their_lot = 0;
        down();
        new_lot();
        return;
    }
    heard_at = ticks;
    if (h[1] != their_waited || h[2] != their_lot) {        /* somebody new, or somebody who has begun again */
        down();
        their_lot = 0;
        write_hello();                                      /* our seconds stand still from here on */
        their_waited = h[1];
        their_lot = h[2];
        say = 1;
        serial_go();
    }
    if (h[3] != waited || h[4] != lot) {
        if (side) down();
    }
    else if (side == 0) side = waited > their_waited || waited == their_waited && lot > their_lot ? 1 : 2;
}

static void frame_end(void)
{
    if (coming->data[NETHEAD] == HELLO) {
        if (got == HELLOSIZE) hear_hello(coming->data + NETHEAD);
        return;
    }
    if (side == 0) return;
    coming->length = NETHEAD + (got > LONGEST ? 0 : got);   /* one that is too long counts as damaged */
    coming->local = FROM_LINE;
    inet_arrive(coming);
    coming = NULL;
}

void serialip_hear(int tryte)
{
    if (!on) return;
    if (tryte == MARK) {
        if (got && coming) frame_end();
        got = 0;
        return;
    }
    if (got == 0 && coming == NULL) coming = net_arriving();
    if (got < LONGEST && coming) coming->data[NETHEAD + got] = tryte;
    if (got <= LONGEST) got++;
}

/* 100 times a second. */
void serialip_tick(void)
{
    if (!on) return;
    if (their_lot && ticks - heard_at > SILENCE) {
        their_waited = their_lot = 0;
        down();
    }
    if (ticks >= next_hello) {
        next_hello = ticks + HZ;
        say = 1;
        serial_go();
    }
}

/* ---------------------------------------------------------------- the switch */

/* Which side we are; 0 while nobody answers, -1 when it is off. */
int serialip_side(void)
{
    return on ? side : -1;
}

/* E_EXISTS: it is on already. E_DENIED: a program has the port. */
int serialip_switch(int want)
{
    int f;
    int result;
    if (want < 0 || want > 1) return E_INVALID;
    if (want == 0) {
        if (!on) return 0;
        f = irq_off();
        on = 0;                                             /* the frame that is going out still gets its end */
        down();
        if (coming) net_free(coming);
        coming = NULL;
        irq_restore(f);
        serial_close();
        return 0;
    }
    if (on) return E_EXISTS;
    if (inet_begin() < 0) return E_NOMEM;
    result = serial_open(SERIAL_IP);
    if (result < 0) return result;
    f = irq_off();
    since = next_hello = ticks;
    their_waited = their_lot = got = left = say = 0;
    new_lot();
    on = 1;
    irq_restore(f);
    return 0;
}
