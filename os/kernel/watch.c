/* watch.c - the bus watcher U26, for programs.
 *
 * The chip sees every transfer on the bus and knows three places in memory. When something touches one of them it interrupts,
 * a few instructions later. Who did it is no question for the chip, but for us: it is whoever was running.
 *
 * It belongs to the first program that uses it, until that program ends. */
#include "kernel.h"

#define PORT_CONTROL 149
#define RUNS         1                  /* the trits of CONTROL */
#define ASKS         3
#define CLEARS       9
#define PORT_SELECT  150                /* trit 0 the place, trits 1 and 2 the counter */
#define PORT_FROM    151
#define PORT_TO      152
#define PORT_KIND    153
#define IS_ON        3
#define PORT_HIT     154
#define PORT_ADDRESS 155
#define PORT_COUNT   156

static int user;                        /* pid, or 0 */
static struct place { int from; int size; } places[3];      /* size 0: not watched */
static char counting;                   /* the program wants the counters */
static char stopped;                    /* bus_stop(): nothing moves, whatever is watched */
static struct touch last;               /* the first touch that nobody has asked for yet */
static char is_news;                    /* it is there. Also where the program sleeps */

static int take(void)
{
    if (user && user != this_program->pid) return E_DENIED;
    user = this_program->pid;
    return 0;
}

/* The chip runs only while somebody needs it, because it makes the simulator slower. As long as the program has not
   looked at a touch, the chip counts but does not ask: a loop that writes there would stop the machine. */
static void control(int more)
{
    int runs = !stopped && (counting || places[0].size || places[1].size || places[2].size);
    __out(PORT_CONTROL, runs ? RUNS + (is_news ? 0 : ASKS) + more : 0);
}

/* What the chip has seen does not count any more, also when its interrupt is already waiting. */
static void forget(void)
{
    __out(PORT_HIT, 0);
    __out(PORT_PENDING2, BIT2_WATCH);
}

/* No interrupts here. */
static void set_place(int place, int address, int trytes, int kind)
{
    places[place + 1].from = address;
    places[place + 1].size = trytes;
    __out(PORT_SELECT, place);
    __out(PORT_KIND, 0);                /* not with half of an address */
    __out(PORT_FROM, address);
    __out(PORT_TO, address + trytes - 1);
    if (trytes) __out(PORT_KIND, kind + IS_ON);
    /* News of the old place does not help anybody; that of the others stays. */
    int hit = __in(PORT_HIT);
    if (hit && __trit(hit, 1) == place) forget();
    if (is_news && last.place == place) is_news = 0;
    control(0);
}

/* These trytes from now on, or nothing with 0 of them. */
int watch_place(int place, int address, int trytes, int kind)
{
    if (place < -1 || place > 1 || kind < -1 || kind > 1 || trytes < 0) return E_INVALID;
    if (trytes && bad_buffer((void *)address, trytes)) return E_INVALID;
    int result = take();
    if (result < 0) return result;
    int f = irq_off();
    if (trytes) stopped = 0;
    set_place(place, address, trytes, kind);
    irq_restore(f);
    return 0;
}

/* Waits for a touch, at most ms milliseconds, or for ever when ms is negative. 1: it is in *to, 0: the time is over. */
int watch_wait(struct touch *to, int ms)
{
    if (bad_buffer(to, sizeof(struct touch))) return E_INVALID;
    int result = take();
    int until = ms < 0 ? NEVER : ms == 0 ? ticks : ticks + 1 + ms / 10 + (ms % 10 > 0);
    int f = irq_off();
    while (!is_news && ticks < until && result == 0) {
        current->wake_at = until;
        result = sleep_on(&is_news, 1);
        current->wake_at = 0;
    }
    if (result == 0 && is_news) {
        *to = last;
        to->more = __in(PORT_HIT) != 0;
        is_news = 0;
        result = 1;
        forget();
        control(0);
    }
    irq_restore(f);
    return result;
}

/* One of the nine counters, -4 to 4. 5: all of them begin at 0. 6: they stand still, and nothing is watched. */
int watch_count(int which)
{
    if (which < -4 || which > 6) return E_INVALID;
    int result = take();
    if (result < 0) return which > 4 ? result : 0;
    int f = irq_off();
    if (which == 5) {
        counting = 1;
        stopped = 0;
        control(CLEARS);
    } else if (which == 6) {
        counting = 0;
        stopped = 1;
        control(0);
        forget();
    } else {
        __out(PORT_SELECT, 3 * which);
        result = __in(PORT_COUNT);
    }
    irq_restore(f);
    return result;
}

/* epc: the program was there when the interrupt came, or 0 when the system was at work, mostly for that program. */
void watch_interrupt(int epc)
{
    int hit = __in(PORT_HIT);
    if (hit && user && !stopped && !is_news) {
        last.address = __in(PORT_ADDRESS);
        last.place = __trit(hit, 1);
        last.direction = __trit(hit, 2);
        last.by_chip = __trit(hit, 3) == 1;
        last.pid = this_program->pid;
        last.thread = thread_self();
        last.code = epc;
        is_news = 1;
        wakeup(&is_news);
    }
    control(0);
    __out(PORT_HIT, 0);
}

/* The program gives this block back, or the stack of a thread. What the next owner does with it is nobody's business. */
void watch_freed(int address, int trytes, int owner)
{
    if (user != owner) return;
    int f = irq_off();
    for (int i = 0; i < 3; i++) {
        if (places[i].size && places[i].from < address + trytes && address < places[i].from + places[i].size) set_place(i - 1, 0, 0, 0);
    }
    irq_restore(f);
}

void watch_leave(int pid)
{
    if (user != pid) return;
    int f = irq_off();
    for (int place = -1; place <= 1; place++) set_place(place, 0, 0, 0);
    counting = stopped = is_news = 0;
    control(0);
    forget();
    user = 0;
    irq_restore(f);
}
