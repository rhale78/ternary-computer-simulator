/* pins.c - the 18 pins of U18 and the three counters of U17, for programs.
 *
 * Ordinary programs may not use ports, and two of them could not know of each other. So the kernel keeps a list:
 * a pin or a counter belongs to the first program that uses it, until that program ends. Everybody may look.
 *
 * All 18 pins are one word, a trit for each: pin i of bank A is trit i, pin i of bank B is trit 9 + i. */
#include "kernel.h"

/* Bank A has the ports 0 to 3, bank B the ports -1 to -4. */
#define PINS        0
#define DIRECTION   1
#define CHANGED     2
#define ENABLE      3
#define BANK_B(reg) (-1 - (reg))
#define ALL         193710244       /* + in every trit */

#define PORT_ENDED   116
#define PORT_CHANNEL 117
#define PORT_COUNT   118
#define PORT_PERIOD  119
#define PORT_COMPARE 120
#define PORT_COUNTER 121
#define RUNS         1              /* the trits of the last one */
#define ONCE         3
#define SOURCE       9
#define ASKS         27

#define NPIN     18
#define NCOUNTER 3

static char owner[NPIN + NCOUNTER];     /* pid, or 0 */
static int latch;                       /* what outputs show; the port tells only what is on the pins */
static char pin_news, counter_news;     /* somewhere to sleep */
static int lent;                        /* 2 + the counter that serial.c has at the moment, 0 for none */

static int pin_in(int reg) { return __in(reg) + (__in(BANK_B(reg)) << 9); }

static void pin_out(int reg, int word)
{
    int high = word >> 9;
    __out(reg, word - (high << 9));
    __out(BANK_B(reg), high);
}

/* which has + for the trits that come from the word now; the others stay as before. */
static int mix(int before, int which, int now) { return (before @ (ALL - which)) + (now @ which); }

/* May the running program have these? If so, all of them belong to it now. */
static int take(int first, int which)
{
    int i = first;
    for (int rest = which; rest; rest >>= 1, i++) {
        if (__trit(rest, 0) && owner[i] && owner[i] != this_program->pid) return 0;
    }
    i = first;
    for (int rest = which; rest; rest >>= 1, i++) {
        if (__trit(rest, 0)) owner[i] = this_program->pid;
    }
    return 1;
}

/* One tick more than ms, because the present one is partly over: a wait is never shorter than ms. */
static int end_of(int ms) { return ms < 0 ? NEVER : ms == 0 ? ticks : ticks + 1 + ms / 10 + (ms % 10 > 0); }

/* ---------------------------------------------------------------- pins */

/* Trit + makes an output, - an input, 0 leaves the pin alone. */
int pins_mode(int which)
{
    if (!take(0, which)) return E_DENIED;
    pin_out(DIRECTION, mix(pin_in(DIRECTION), which @ which, which | 0));
    pin_out(CHANGED, which & 0);                    /* what was before does not count */
    return 0;
}

int pins_write(int which, int levels)
{
    if (!take(0, which)) return E_DENIED;
    which = which @ which;
    latch = mix(latch, which, levels);
    pin_out(PINS, latch);
    return 0;
}

int pins_read(void) { return pin_in(PINS); }

/* Sleeps until one of these pins changes, at most ms milliseconds, or for ever when ms is negative. Returns + for every
   pin that has changed since pins_mode() or the last time it was told here, and 0 when the time is over. */
int pins_wait(int which, int ms)
{
    if (!take(0, which)) return E_DENIED;
    int until = end_of(ms);
    int result = 0;
    int changed;
    which = which @ which;
    int f = irq_off();
    while ((changed = pin_in(CHANGED) @ which) == 0 && ticks < until && result == 0) {
        pin_out(ENABLE, pin_in(ENABLE) | which);
        current->wake_at = until;
        result = sleep_on(&pin_news, 1);
        current->wake_at = 0;
    }
    pin_out(ENABLE, mix(pin_in(ENABLE), which, 0));
    if (result == 0) {
        pin_out(CHANGED, changed);
        result = changed @ changed;
    }
    irq_restore(f);
    return result;
}

/* The changes stay for the one who waits. Until it looks, no pin asks again: a loose contact must not stop the machine. */
void pins_interrupt(void)
{
    pin_out(ENABLE, 0);
    wakeup(&pin_news);
}

/* ---------------------------------------------------------------- counters */

/* The registers of a counter are behind PORT_CHANNEL, which the interrupt handler uses as well. */
static int choose(int n)
{
    __out(PORT_CHANNEL, n);
    return __in(PORT_COUNTER);
}

static int has_ended(int n) { return __trit(__in(PORT_ENDED), n + 1); }

/* For serial.c, with interrupts off: a counter that nobody has, as a clock. It asks for the first time after `first` cycles
   and then with every period. While we have one, this winds it up again. Programs come first: take_counter() takes it back. */
void counter_lend(int first, int period)
{
    for (int n = -1; lent == 0 && n <= 1; n++) {
        if (owner[NPIN + 1 + n] == 0) lent = n + 2;
    }
    if (lent == 0) return;
    __out(PORT_CHANNEL, lent - 2);
    __out(PORT_COUNTER, 0);
    __out(PORT_PERIOD, first);
    __out(PORT_COMPARE, 0);
    __out(PORT_COUNTER, RUNS + ASKS);
    __out(PORT_PERIOD, period);                 /* it counts from the next end on */
}

void counter_return(void)
{
    if (lent == 0) return;
    choose(lent - 2);
    __out(PORT_COUNTER, 0);
    __out(PORT_ENDED, 1 << lent - 1);
    lent = 0;
}

static int take_counter(int n)
{
    if (!take(NPIN + 1 + n, 1)) return 0;
    int f = irq_off();
    if (lent == n + 2) counter_return();
    irq_restore(f);
    return 1;
}

/* how: ONCE, and SOURCE * 1 for edges on its pin or * -1 for the ends of the counter before it. For a counter that runs
   already, period and compare are new from now on and the count goes on, so a pulse can change its width smoothly. */
int counter_start(int n, int period, int compare, int how)
{
    if (n < -1 || n > 1 || period < 1 || how != ONCE * (__trit(how, 1) > 0) + SOURCE * __trit(how, 2)) return E_INVALID;
    if (!take_counter(n)) return E_DENIED;
    int f = irq_off();
    int running = __trit(choose(n), 0);
    __out(PORT_PERIOD, period);
    __out(PORT_COMPARE, compare);
    if (!running) __out(PORT_ENDED, 1 << n + 1);
    /* Once is one interrupt. For the others counter_wait() asks: a short period has thousands of ends in a second. */
    __out(PORT_COUNTER, RUNS + how + (__trit(how, 1) ? ASKS : 0));
    wakeup(&counter_news);                      /* a thread that waited for it before the start has to ask again */
    irq_restore(f);
    return 0;
}

/* Returns what was left. The counter is free for others afterwards. */
int counter_stop(int n)
{
    if (n < -1 || n > 1) return E_INVALID;
    if (!take_counter(n)) return E_DENIED;
    int f = irq_off();
    choose(n);
    int left = __in(PORT_COUNT);
    __out(PORT_COUNTER, 0);
    __out(PORT_ENDED, 1 << n + 1);
    owner[NPIN + 1 + n] = 0;
    wakeup(&counter_news);                      /* who waits for its end waits in vain, and is told so */
    irq_restore(f);
    return left;
}

int counter_read(int n)
{
    if (n < -1 || n > 1) return E_INVALID;
    int f = irq_off();
    choose(n);
    int left = __in(PORT_COUNT);
    irq_restore(f);
    return left;
}

/* Sleeps until the counter has come to its end since counter_start() or since this was told the last time: 1. 0 when the
   time is over, E_FAILED when it stands still and will never get there. */
int counter_wait(int n, int ms)
{
    if (n < -1 || n > 1) return E_INVALID;
    if (owner[NPIN + 1 + n] != this_program->pid) return E_DENIED;
    int until = end_of(ms);
    int result = 0;
    int mode;
    int f = irq_off();
    /* The mode comes first: a counter that runs once may stop between the two questions, and then the second one tells. */
    while (mode = choose(n), !has_ended(n) && result == 0) {
        if (!__trit(mode, 0)) result = E_FAILED;
        if (result || ticks >= until) break;
        if (!__trit(mode, 3)) __out(PORT_COUNTER, mode + ASKS);
        current->wake_at = until;
        result = sleep_on(&counter_news, 1);
        current->wake_at = 0;
    }
    mode = choose(n);
    if (__trit(mode, 3) && !__trit(mode, 1)) __out(PORT_COUNTER, mode - ASKS);
    if (result == 0 && has_ended(n)) {
        __out(PORT_ENDED, 1 << n + 1);
        result = 1;
    }
    irq_restore(f);
    return result;
}

/* As with the pins: the end stays on record, and the counter does not ask again until somebody waits for it. */
void counters_interrupt(void)
{
    if (lent && has_ended(lent - 2)) {
        __out(PORT_ENDED, 1 << lent - 1);
        serial_interrupt();
    }
    if (__in(PORT_ENDED) == 0) return;
    for (int n = -1; n <= 1; n++) {
        if (lent != n + 2 && has_ended(n)) {
            int mode = choose(n);
            if (__trit(mode, 3)) __out(PORT_COUNTER, mode - ASKS);
        }
    }
    wakeup(&counter_news);
}

/* ---------------------------------------------------------------- the end of a program */

/* What belonged to it is as after a reset: inputs, and counters that stand still. */
void pins_leave(int pid)
{
    int pins = 0;
    int place = 1;                              /* a shift by a variable reaches only 13 places */
    for (int i = 0; i < NPIN; i++, place <<= 1) {
        if (owner[i] == pid) {
            pins += place;
            owner[i] = 0;
        }
    }
    if (pins) {
        int f = irq_off();
        pin_out(DIRECTION, mix(pin_in(DIRECTION), pins, 0));
        pin_out(ENABLE, mix(pin_in(ENABLE), pins, 0));
        latch = mix(latch, pins, 0);
        pin_out(PINS, latch);
        irq_restore(f);
    }
    for (int n = -1; n <= 1; n++) {
        if (owner[NPIN + 1 + n] == pid) counter_stop(n);
    }
}
