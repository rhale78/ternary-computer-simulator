/* irq.c - where every trap arrives after trap_entry has saved the registers: system calls, interrupts
 * from devices, and programs that did something impossible. */
#include "kernel.h"

int tick_cycles;

#define VECTOR_ILLEGAL -1
#define VECTOR_DIVIDE  -2
#define VECTOR_FORBIDDEN -3
#define VECTOR_PAGE    -4       /* page_missing in trap.asm has already found out that the page is not its own */
#define VECTOR_READONLY -5
#define FIRST_LINE     -10      /* interrupt line n uses vector -10 - n */

/* The timer counts processor cycles, so its period follows the clock that the user has chosen. */
static void set_timer(void)
{
    int cycles = __in(PORT_KHZ) * (1000 / HZ);
    if (cycles < 10000) cycles = 10000;         /* on a very slow machine ticks may not eat all the time */
    if (cycles == tick_cycles) return;
    tick_cycles = cycles;
    __out(PORT_TIMER, 0);
    __out(PORT_RELOAD, cycles);
    __out(PORT_TIMER, 1);
}

/* ---------------------------------------------------------------- the beam of the screen */

/* The beam draws a frame in 83,349 cycles, whatever the clock of the board is, and the first frame began with the first
   cycle after the reset (docs/spec/02-machine.md). The last 39 of its 525 lines are below the picture. Only there may the
   video chip be sent to another picture, else the upper part of one is seen with the lower part of the other.
   No interrupt tells of it, so the timer does that, too: the time until the next tick is cut in two. */
#define FRAME      83349
#define PAUSE      77158                /* the first cycle below the picture */
#define PAUSE_END  83000                /* late enough: what is decided here takes a few cycles */
#define LEAST      300                  /* no part is shorter, or it is over before the other one is set */
#define RESTART    19                   /* cycles that the timer loses when it is cut: about, the caches decide */
#define WRAPPED    14337                /* CYC starts again after 3^18 cycles: that modulo FRAME */

static int split;                       /* the second part, while the first one runs, else 0 */
static int flipped;                     /* CYC of the last change: each picture stays for a frame at least */
static int cycle, shift;                /* CYC when we looked last, and what it lacks modulo FRAME */

static void read_cycle(void)
{
    int before = cycle;
    asm("MFS A, CYC\n ST [cycle], A");
    if (cycle < before) shift = (shift + WRAPPED) % FRAME;
}

/* Where the beam is, in cycles since the start of the frame. */
static int beam(void)
{
    read_cycle();
    int at = (cycle % FRAME + shift) % FRAME;
    return at < 0 ? at + FRAME : at;
}

/* Shows a finished picture if this is the moment, or sees to it that somebody looks again then. A pause is longer than
   LEAST, so the next tick is early enough when it comes that soon after the start of one. No interrupts here. */
void beam_watch(void)
{
    if (!flipping || split) return;
    int at = beam();
    if (at >= PAUSE && at < PAUSE_END && (cycle - flipped > FRAME / 2 || cycle < flipped)) {
        flipped = cycle;
        con_flipped();
        return;
    }
    int wait = PAUSE - at + LEAST;
    if (wait <= LEAST) wait += FRAME;
    if (wait > __in(PORT_TIMELEFT) - LEAST) return;
    __out(PORT_RELOAD, wait);
    split = __in(PORT_TIMELEFT) - wait - RESTART;
    __out(PORT_TIMER, 1);
    __out(PORT_RELOAD, split);
}

/* Cycles until the next tick, less than 0 when it has come and was not handled yet. No interrupts here. */
int tick_left(void)
{
    int left = __in(PORT_TIMELEFT);
    int over = __trit(__in(PORT_PENDING), LINE_TIMER) == 1;
    if (split) return over ? __in(PORT_TIMELEFT) : left + split;       /* over: the second part runs already */
    return over && left > tick_cycles / 2 ? left - tick_cycles : left;
}

/* epc is 0 when the system itself was interrupted. */
static void interrupt(int line, int from_user, int epc)
{
    switch (line) {
        case LINE_TIMER:
            __out(PORT_PENDING, BIT_TIMER);
            if (split) {                        /* only the first part is over */
                split = 0;
                __out(PORT_RELOAD, tick_cycles);
                beam_watch();
                break;
            }
            timer_tick(from_user);
            kbd_tick();
            sound_tick();
            if (serial_user) serial_tick();
            set_timer();
            read_cycle();
            beam_watch();
            break;
        case LINE_KBD:
            kbd_interrupt();
            __out(PORT_PENDING, BIT_KBD);       /* a level line: acknowledge after the cause is gone */
            break;
        case LINE_DISK:
            __out(PORT_PENDING, BIT_DISK);
            disk_interrupt();
            break;
        case LINE_MOUSE:
            mouse_interrupt();
            __out(PORT_PENDING, BIT_MOUSE);
            break;
        case LINE_SERIAL:
            serial_interrupt();
            __out(PORT_PENDING, BIT_SERIAL);
            break;
        case LINE_NET:
            net_interrupt();
            __out(PORT_PENDING, BIT_NET);
            break;
        case LINE_COUNTERS:
            counters_interrupt();
            __out(PORT_PENDING, BIT_COUNTERS);
            break;
        case LINE_PINS:
            pins_interrupt();
            __out(PORT_PENDING, BIT_PINS);
            break;
        case LINE_ALARM:
            alarm_interrupt();
            __out(PORT_PENDING2, BIT2_ALARM);   /* a level line, too */
            break;
        case LINE_BLOCKS:
            __out(PORT_PENDING2, BIT2_BLOCKS);
            block_interrupt();
            break;
        case LINE_WATCH:
            watch_interrupt(epc);
            __out(PORT_PENDING2, BIT2_WATCH);
            break;
    }
}

static char forbidden[] = "forbidden instruction";

static void end_program(char *why, struct trapframe *f)
{
    struct console *c = &consoles[current->console];
    int offset = f->epc - current->base;            /* the number that its .SYM file uses */
    int inside = offset >= 0 && offset < current->size;
    proc_ending(E_FAILED, 1);                       /* the other threads stop now, not after the message */
    irq_on();
    win_manager_ends();                             /* first the screen, then the message */
    if (!current->background) con_rescue(c);
    if (c->col) con_puts(c, "\n");
    con_puts(c, current->name);
    con_puts(c, " was stopped: ");
    con_puts(c, why);
    if (current != this_program) {
        con_puts(c, " in thread ");
        con_number(c, current->pid);
    }
    con_puts(c, inside ? " at offset " : " at address ");
    con_number(c, inside ? offset : f->epc);
    con_puts(c, "\n");
    if (why == forbidden) {
        con_puts(c, "If it has to do that, its source needs the line  asm(\".equ __trusted, 1\");\n");
    }
    proc_exit(E_FAILED, 1);
}

/* ---------------------------------------------------------------- ports for ordinary programs */

/* Reading these changes nothing: keys held down, the mouse, the picture, the clock, chance (also the secret kind) and the speed. */
static int may_read(int port)
{
    return port >= PORT_KEYSTATUS && port <= PORT_FRAME && port != PORT_WHEEL && port != PORT_MOUSEEVT
        || port >= PORT_WEEKDAY && port <= PORT_DAY || port == PORT_RANDOM || port == PORT_SECRET || port == PORT_KHZ;
}

static int may_write(int port)
{
    return port == PORT_PALINDEX || port == PORT_PALDATA;
}

/* An ordinary program has used a port. If that harms nobody, it is done here for it. An instruction is
   op * 81 + rd * 9 + rs, and 6561 less in form R, where the port is in rs and not in the next tryte. */
static int use_port(struct trapframe *f)
{
    char *code = (char *)f->epc;
    int in_register = __trit(code[0], 8) < 0;
    int op = (code[0] - 6561 * __trit(code[0], 8)) >> 4;
    int registers = code[0] - (code[0] >> 4 << 4);
    int rd = registers >> 2;
    int *a = &f->a;                     /* register r is a[-r] */
    int port = in_register ? a[(rd << 2) - registers] : code[1];
    if (op == -32 && may_read(port)) a[-rd] = __in(port);
    else if (op == -33 && may_write(port)) con_colour(port, a[-rd]);
    else return 0;
    f->epc += in_register ? 1 : 2;
    return 1;
}

static void fault(struct trapframe *f, int cause, int page, int from_user)
{
    char *why = "unknown trap";
    if (cause == VECTOR_FORBIDDEN && from_user) {
        if (use_port(f)) return;
        why = forbidden;
    }
    else if (cause == VECTOR_READONLY) why = "store into memory of the system";
    else if (cause == VECTOR_PAGE) why = page ? "memory that is not its own" : "null pointer";
    if (cause == VECTOR_PAGE && current != this_program && page == PAGE_OF(current->stackfloor) - 1) why = "stack overflow";
    if (cause == 16) why = "a call of the ROM (RESTART /M)";
    if (cause == VECTOR_ILLEGAL) why = "illegal instruction";
    else if (cause == VECTOR_DIVIDE) why = "division by zero";
    if (!from_user) panic(why, f->epc);
    end_program(why, f);
}

/* The last thing before a program continues: does it still exist, and is it still its turn? */
void before_user(struct trapframe *f)
{
    while (current->killed || need_resched) {
        if (current->killed) {
            irq_on();
            if (current != this_program) thread_end(E_INTR);
            if (!current->ending) {                 /* else another thread has said already why */
                win_manager_ends();
                if (!current->background) con_rescue(&consoles[current->console]);
                if (current->killed == 2) con_puts(&consoles[current->console], "^C\n");
            }
            proc_exit(E_INTR, 1);
        }
        schedule();
        /* Another thread may have run now. One that was interrupted in the exchange of thread.asm has read a value that
           may be an old one, so it goes back and reads it again. That makes the exchange indivisible. */
        if (f->epc > this_program->swap && f->epc < this_program->swapped) f->epc = this_program->swap;
    }
}

/* Interrupts and everything that a program does wrong. Its system calls come here only when there is something to say about them, see trap_entry. */
void trap(struct trapframe *f, int cause)
{
    int from_user = __trit(f->efl, 3) >= 0;         /* the same rule as in trap_entry */
    int page = cause >> 6;                          /* only after a page fault */
    cause -= page << 6;
    if (from_user && (f->sp < current->stackfloor || f->sp > current->stacktop)) {
        end_program("stack overflow", f);
    }
    if (from_user && f->epc < 0) end_program("jump out of its memory", f);
    if (cause <= FIRST_LINE) interrupt(FIRST_LINE - cause, from_user, from_user ? f->epc : 0);
    else fault(f, cause, page, from_user);

    if (from_user) before_user(f);
    else if (f->epc == (int)idle_hlt) f->epc++;     /* see cpu_idle: do not go to sleep on old news */
}

void irq_init(void)
{
    set_timer();
    __out(PORT_PENDING, BIT_TIMER + BIT_KBD + BIT_DISK + BIT_MOUSE + BIT_NET + BIT_COUNTERS + BIT_PINS);
    __out(PORT_ENABLE, BIT_TIMER + BIT_KBD + BIT_DISK + BIT_MOUSE + BIT_NET + BIT_COUNTERS + BIT_PINS);
    __out(PORT_ENABLE2, BIT2_ALARM + BIT2_BLOCKS + BIT2_WATCH);
}
