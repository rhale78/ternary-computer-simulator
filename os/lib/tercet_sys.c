/* tercet_sys.c - watches on the system: time, pins, keys, files and other programs.

   Nothing of a Tercet program ever runs in two threads. Small helper threads wait for the clock and the pins, and all they do
   is to set t_flag. The program looks at it at the end of every loop round and when a function calls itself, and everywhere where
   it waits anyway. Then t_point() finds out which watches are concerned, and their reactions run like all others.
   What nobody tells us (files, memory, programs) is looked at again and again, as often as the watch says. */
#include <tercet.h>
#include <string.h>
#include <stdlib.h>
#include <dos.h>
#include <pins.h>
#include <thread.h>

#define DAY 86400000

int (*__t_input_look)(int pins_changed);
int (*__t_at)(struct t_watch *w, int what, int argument);         /* tercet_at.c, only in programs with an `at` */
int __t_break;
int __t_more;
int __t_windows;
int (*__t_gui_look)(void);
int (*__t_gui_rest)(void);
int (*__t_gui_wake)(void);
static sem_t wake;
static int sleeping;                       /* the program waits for it; -1: for something at its windows */
static int *sites;

static int due;                            /* the clock thread sets the flag at this time */
static int has_due;
static int clock_runs;
static int until;                          /* the end of a `wait` */
static int has_until;

static int pins;                           /* those that are watched */
static int pins_run;
static int pin_news;                       /* look at them, also when the thread has seen nothing */

/* What the pins thread has seen while the program was busy: the levels of all pins behind each change. The reactions get them one
   after the other, so a pulse that is long over still counts. Only the thread moves `seen`, only the program moves `told`. */
#define MOST_LEVELS 81
static int levels[MOST_LEVELS];
static int seen;
static int told;

void __t_tell(void)
{
    t_flag = 1;
    if (sleeping > 0) {
        sem_post(&wake);
    } else if (sleeping < 0) {
        (*__t_gui_wake)();
    }
}

/* --- helpers --- */

/* A sleep cannot be cut short when something earlier comes up. So there are two that look at the clock: one that sleeps for up to
   half a second, and one that is called when that is too long. A program that waits is woken twice in a second, not more. */
static int slept_until;
static sem_t planned;
static int clock_waits;                    /* the clock thread has told us, and waits for what comes next */
static sem_t hurry;
static int hurry_runs;
static int hurries;

static int clock_thread(void *unused)
{
    for (;;) {
        int now = dos_millis();
        int left = has_due ? due - now : 0;
        if (left <= 0) {
            int over = has_due;
            slept_until = now + DAY;       /* not there: the other one has to help */
            clock_waits = 1;
            if (over) {
                __t_tell();
            } else if (has_due) {          /* since we looked: plan() may not have seen that we wait */
                clock_waits = 0;
                continue;
            }
            sem_wait(&planned);
            continue;
        }
        left = left < 500 ? left : 500;
        slept_until = now + left;
        dos_sleep(left);
    }
}

static int hurry_thread(void *unused)
{
    for (;;) {
        sem_wait(&hurry);
        for (;;) {
            int now = dos_millis();
            int left = has_due ? due - now : 0;
            if (!has_due || slept_until - due <= 0) {
                break;                     /* the other one is there in time */
            }
            if (left <= 0) {
                hurries = 0;
                if (!t_flag) {
                    __t_tell();
                }
                break;
            }
            dos_sleep(left < 50 ? left : 50);
        }
        hurries = 0;
    }
}

static int pins_thread(void *unused)
{
    for (;;) {
        if (pins_wait(pins, 500)) {
            int next = seen + 1 < MOST_LEVELS ? seen + 1 : 0;
            levels[seen] = pins_read();
            if (next == told) {
                pin_news = 1;              /* no room: what comes now is lost, but not the level at the end */
            } else {
                seen = next;
            }
            __t_tell();
        }
    }
}

/* One thread for each counter that was ever started. While its counter stands still it waits for `started`. */
static int ends[3];                        /* only the thread adds to it while the counter runs */
static int counter_runs[3];
static sem_t started[3];
static int counter_news;

static int counter_thread(int n)
{
    for (;;) {
        int result = counter_wait(n - 1, 500);
        if (result > 0) {
            ends[n]++;
            counter_news = 1;
            __t_tell();
        } else if (result < 0) {
            sem_wait(&started[n]);
        }
    }
}

static int counter_minus(void *unused) { return counter_thread(0); }
static int counter_zero(void *unused)  { return counter_thread(1); }
static int counter_plus(void *unused)  { return counter_thread(2); }

void __t_thread(int (*function)(void *), int *runs)
{
    if (*runs == 0) {
        *runs = 1;
        if (thread_start_with(function, NULL, 729) < 0) {
            *runs = 0;
            t_kind = T_MEMORY;
            t_failc("there is no room for another thread, and without it the system cannot be watched", 0);
        }
        thread_yield();                    /* or it begins to watch only when our turn is over, in up to 90 ms */
    }
}

/* --- when to look next --- */

static void sooner(int time, int now)
{
    if (!has_due || time - due < 0) {
        due = time;
        has_due = 1;
    }
}

/* on idle: only while the program waits, and nothing else has happened. */
#define IDLE 50                            /* ms from one to the next; more often would keep the processor busy */
static int rested;                         /* the program is waiting */
static int last_idle;

static struct t_site *somebody_idle(void)
{
    for (int *s = sites; *s; s++) {
        struct t_site *site = (struct t_site *)*s;
        if (site->kind == T_IDLE && site->first) {
            return site;
        }
    }
    return NULL;
}

static void plan(int now)
{
    has_due = 0;
    if (__t_windows && !rested) {
        sooner(now + 50, now);             /* the windows want an answer while the program is busy */
    }
    if (has_until) {
        sooner(until, now);
    }
    if (rested && somebody_idle()) {
        sooner(last_idle + IDLE, now);
    }
    for (int *s = sites; *s; s++) {
        struct t_site *site = (struct t_site *)*s;
        if (site->first == 0 || site->runs) {
            continue;
        }
        if (site->poll) {
            sooner(site->due, now);
        } else if (site->kind >= T_EVERY && site->kind <= T_TICKS && !t_late) {
            for (int w = -site->first; w; w = -((struct t_watch *)w)->next) {
                struct t_watch *watch = (struct t_watch *)w;
                if (watch->alive && !watch->paused && site->kind == T_AT) {
                    int left = (*__t_at)(watch, AT_PLAN, rested);
                    if (left != AT_SLEEPS) {
                        sooner(now + left, now);
                    }
                } else if (watch->alive && !watch->paused) {
                    sooner(watch->last, now);
                }
            }
        }
    }
    if (__t_at) {
        (*__t_at)(NULL, AT_PLANNED, 0);
    }
    if (clock_waits && has_due) {
        clock_waits = 0;
        slept_until = due;
        sem_post(&planned);
    } else if (has_due) {
        if (clock_runs == 0) {
            slept_until = due;
            __t_thread(clock_thread, &clock_runs);
        } else if (due - slept_until < 0 && !hurries) {
            __t_thread(hurry_thread, &hurry_runs);
            hurries = 1;
            sem_post(&hurry);
        }
    }
}

/* All looks of one kind fall together, so that the program is woken once for them. Whole seconds are those of the clock. */
static int next_look(int now, struct t_site *site)
{
    int poll = site->poll;
    int left;
    if (__trit(site->wakes, 1)) {
        struct datetime t;
        dos_gettime(&t);
        left = poll - t.millis % poll;
    } else {
        left = poll - (now % poll + poll) % poll;
    }
    return now + (left < poll / 4 ? left + poll : left);         /* a little too early is as good as in time */
}

/* The reactions to each change that the thread has seen, in their order. */
static int tell_pins(void)
{
    int any = 0;
    int end = seen;                        /* a pin that never rests must not keep us here */
    while (told != end && !__t_held()) {
        __t_levels = levels[told];
        told = told + 1 < MOST_LEVELS ? told + 1 : 0;
        for (int *s = sites; *s; s++) {
            struct t_site *site = (struct t_site *)*s;
            if (site->first && site->wakes % 3) {
                site->changed = -1;
            }
        }
        __t_replay = 1;
        if (__t_input_look) {
            (*__t_input_look)(1);
        }
        t_react();
        __t_replay = 0;
        any = 1;
    }
    return any;
}

int t_point(void)
{
    int now;
    int pins_changed;
    int counted;
    int news;
    if (pins && !pins_run) {
        __t_thread(pins_thread, &pins_run);
    }
    t_flag = 0;
    news = tell_pins();
    now = dos_millis();
    pins_changed = pin_news && told == seen;
    if (pins_changed) {
        pin_news = 0;
        news = 1;
    }
    counted = counter_news;
    counter_news = 0;
    for (int *s = sites; *s; s++) {
        struct t_site *site = (struct t_site *)*s;
        if (site->first == 0) {
            continue;
        }
        if (site->runs) {
            continue;
        }
        if (site->wakes % 3 && pins_changed) {
            site->changed = -1;
        }
        if (counted && __trit(site->wakes, 2)) {
            site->changed = -1;
            news = 1;
        }
        if (site->poll && now - site->due >= 0) {
            site->changed = -1;
            site->due = next_look(now, site);
        }
        if (site->kind >= T_EVERY && site->kind <= T_TICKS) {
            site->changed = -1;
        }
        news |= site->changed && site->poll;
    }
    if (__t_gui_look) {
        news |= (*__t_gui_look)();
    }
    if (__t_input_look) {
        news |= (*__t_input_look)(pins_changed);
    }
    if (rested && !news && now - last_idle >= IDLE) {
        for (int *s = sites; *s; s++) {
            if (((struct t_site *)*s)->kind == T_IDLE) {
                ((struct t_site *)*s)->changed = -1;
                last_idle = now;
            }
        }
    }
    t_late = t_react() == 0;               /* in a reaction or in `together`: then what is due stays due until that is over */
    if (!t_late && __t_break == 2) {
        __t_break = 0;
    }
    plan(dos_millis());
    if (__t_more && !t_late) {
        __t_more = 0;
        t_flag = 1;
    }
    return 0;
}

/* --- time --- */

static void begin(struct t_watch *w)
{
    struct t_site *site = w->site;
    if (site->kind >= T_EVERY && site->kind <= T_TICKS) {
        int value = (*(int (**)())w->test)(w->test, 0);
        if (site->kind == T_AT) {
            (*__t_at)(w, AT_BEGIN, value);
            return;
        } else if (value < (site->kind != T_AFTER)) {
            t_failc(site->kind == T_TICKS ? "'times' needs a number from 1" : site->kind == T_EVERY ? "'every' needs a time of 1 ms or more" : "'after' needs a time that is not negative", site->line);
        }
        w->there = value;
        w->last = dos_millis() + value;
    }
    if (site->poll) {
        site->due = next_look(dos_millis(), site);
    }
}

/* Has its time come? */
static int timed(struct t_watch *w)
{
    int now = dos_millis();
    int late = now - w->last;
    if (w->site->kind == T_IDLE) {
        return w->yes;
    }
    if (w->site->kind == T_AT) {
        return (*__t_at)(w, AT_LOOK, 0);
    }
    if (late < 0) {
        return 0;
    }
    switch (w->site->kind) {
    case T_EVERY:
        w->last += w->there * (late / w->there + 1);       /* what was missed is not made up for */
        break;
    case T_AFTER:
        t_erase((int)w);
        break;
    case T_TICKS:                          /* each one counts: again and again until it has caught up, but not for ever */
        w->last += w->there;
        if (late < w->there) {
            w->maybe = 0;
        } else if (++w->maybe < 500) {
            w->site->changed = -1;
        } else {
            w->maybe = 0;
            w->last = now + w->there;
        }
    }
    return w->yes;
}

static void begun(void)
{
    plan(dos_millis());
}

int t_wait(int milliseconds);
static int aside(int (*function)(int), int argument);

/* Called at the start of a program with watches on the system. */
int t_system(int all)
{
    sites = (int *)all;
    __t_begin = begin;
    __t_begun = begun;
    __t_timed = timed;
    __t_rest = t_wait;
    __t_call = aside;
    return 0;
}

/* --- waiting --- */

static void rest(void)
{
    if (!rested) {
        rested = 1;
        last_idle = dos_millis();
        if (__t_windows || somebody_idle() || __t_at) {
            plan(last_idle);
        }
    }
    if (__t_windows) {
        sleeping = -1;
        if (!t_flag) {
            (*__t_gui_rest)();             /* the threads end this as they end the other one */
        }
        sleeping = 0;
        return;
    }
    sleeping = 1;
    if (!t_flag) {
        sem_wait(&wake);
    }
    sleeping = 0;
}

static int somebody_waits(void)
{
    if (__t_windows) {
        return 1;
    }
    for (int *s = sites; *s; s++) {
        struct t_site *site = (struct t_site *)*s;
        if (site->kind == T_REGION) {      /* behind the last line the program itself writes nowhere any more */
            continue;
        }
        if (site->first && (site->poll || site->wakes || site->kind >= T_EVERY && site->kind <= T_TICKS || site->kind == T_KEY
                            || site->kind == T_INPUT && site->data[0] >= 'a' || site->kind == T_IDLE)) {
            return 1;
        }
    }
    return 0;
}

int __t_wait_for(int *over)
{
    while (!*over) {
        rest();
        t_point();
    }
    rested = 0;
    return 0;
}

/* Behind the last line: as long as something of the system is watched, the program goes on. */
int t_end(void)
{
    t_point();
    while (somebody_waits()) {
        rest();
        t_point();
    }
    return 0;
}

/* Reactions go on meanwhile. In a reaction the others have to wait until it is over. */
int t_wait(int milliseconds)
{
    int kept = until;
    int had = has_until;
    int end = dos_millis() + milliseconds;
    if (milliseconds <= 0) {
        return t_point();
    }
    do {
        until = had && kept - end < 0 ? kept : end;
        has_until = 1;
        plan(dos_millis());
        rest();
        t_point();
    } while (dos_millis() - end < 0);
    rested = 0;
    until = kept;
    has_until = had;
    return 0;
}

/* wait until condition or 5 s. milliseconds -1: as long as it takes. The watch is there only for what it depends on. */
int t_wait_until(int watch, int chain, int test, int milliseconds)
{
    int end = dos_millis() + milliseconds;
    int kept = until;
    int had = has_until;
    int answer;
    t_watch_start(watch, chain, test, 0, 0, 0);
    while ((answer = t_holds(watch)) <= 0) {
        answer = -1;
        if (milliseconds >= 0) {
            if (dos_millis() - end >= 0) {
                break;
            }
            until = had && kept - end < 0 ? kept : end;
            has_until = 1;
        }
        plan(dos_millis());
        rest();
        t_point();
    }
    rested = 0;
    until = kept;
    has_until = had;
    t_erase(watch);
    return answer > 0 ? 1 : -1;
}

/* A call that waits for somebody else runs in a thread, and the reactions go on. */
static int (*call_function)(int);
static int call_argument;
static int call_result;
static int call_over;
static int call_runs;
static sem_t call_wanted;

static int call_thread(void *unused)
{
    for (;;) {
        sem_wait(&call_wanted);
        call_result = (*call_function)(call_argument);
        call_over = 1;
        __t_tell();
    }
}

static int aside(int (*function)(int), int argument)
{
    if (call_runs == 2) {
        return (*function)(argument);
    }
    __t_thread(call_thread, &call_runs);
    call_function = function;
    call_argument = argument;
    call_over = 0;
    call_runs = 2;
    sem_post(&call_wanted);
    __t_wait_for(&call_over);
    call_runs = 1;
    return call_result;
}

/* --- the values --- */

int t_pin(int pin, int line)
{
    if (pin < 0 || pin > 17) {
        t_failc("the pins have the numbers 0 to 17", line);
    }
    if (__t_looking && !__trit(pins, pin)) {
        pins += PIN_TRIT(pin);
        pin_news = 1;                      /* it may change before the thread knows that it counts */
        __t_tell();                            /* t_point() starts the thread, when all pins are known */
    }
    if (__t_replay && __trit(pins, pin)) {
        return __trit(__t_levels, pin);
    }
    return pin_read(pin);
}

static int pins_out;

int t_pin_set(int pin, int level, int line)
{
    int news;
    if (pin < 0 || pin > 17) {
        t_failc("the pins have the numbers 0 to 17", line);
    }
    if (!__trit(pins_out, pin)) {
        if (pin_output(pin) < 0) {
            t_kind = T_FILE;
            t_failc("this pin belongs to another program", line);
        }
        pins_out += PIN_TRIT(pin);
    }
    news = __trit(pins, pin) && pin_read(pin) != level;
    pin_write(pin, level);
    if (news) {                            /* U18 reports only what comes from outside */
        for (int *s = sites; *s; s++) {
            struct t_site *site = (struct t_site *)*s;
            if (site->first && site->wakes % 3) {
                site->changed = line;
            }
        }
    }
    __t_levels += (level - __trit(__t_levels, pin)) * PIN_TRIT(pin);
    return __t_output ? (*__t_output)('p', pin, level < 0 ? "-1" : level ? "1" : "0", level < 0 ? 2 : 1) : 0;
}

static int which_counter(int n, int line)
{
    if (n < -1 || n > 1) {
        t_failc("the counters have the numbers -1, 0 and 1", line);
    }
    return n + 1;
}

/* How often it has come to its end since it was started */
int t_counter(int n, int line)
{
    return ends[which_counter(n, line)];
}

static int start_counter(int n, int period, int high, int how, int line)
{
    static int (*const threads[3])(void *) = { counter_minus, counter_zero, counter_plus };
    int i = which_counter(n, line);
    if (period < 1 || high < 0 || high > period) {
        t_failc("a counter needs a period of 1 or more, and the time at + is a part of it", line);
    }
    if (counter_start(n, period, period - high, how) < 0) {
        t_kind = T_FILE;
        t_failc("this counter belongs to another program", line);
    }
    ends[i] = 0;
    if (counter_runs[i]) {
        sem_post(&started[i]);
    }
    __t_thread(threads[i], &counter_runs[i]);
    thread_yield();                        /* it has to wait for the first end already */
    return 0;
}

int t_start_counter(int n, int period, int high, int line) { return start_counter(n, period, high, COUNT_CYCLES, line); }
int t_count_pulses(int n, int period, int line)            { return start_counter(n, period, 0, COUNT_EDGES, line); }

int t_stop_counter(int n, int line)
{
    which_counter(n, line);
    counter_stop(n);
    return 0;
}

int t_clock(int part)
{
    struct datetime t;
    dos_gettime(&t);
    return ((int *)&t)[part];
}

int t_mouse(int part)
{
    struct mouse m;
    dos_mouse(&m);
    if (__t_picture) {
        m.col = m.px;
        m.row = m.py;
    }
    return ((int *)&m)[part];
}

int t_screen(int part)
{
    struct coninfo c;
    dos_consize(&c);
    return ((int *)&c)[part];
}

int t_memory_free(int unused)
{
    struct meminfo m;
    dos_meminfo(&m);
    return m.free;
}

int t_disk_free(int name)
{
    struct diskinfo d;
    char *letter = ((struct t_text *)name)->at;
    int drive = *letter >= 'a' && *letter <= 'z' ? *letter - 32 : *letter;
    return dos_diskinfo(drive, &d) < 0 ? 0 : t_box(d.free);
}

int t_plugged(int unused)
{
    struct netinfo n;
    return dos_netinfo(&n) >= 0 && n.station > 0 ? 1 : -1;
}

/* How many programs run; with a name how many of these. */
static int programs(char *name)
{
    struct procinfo p;
    int count = 0;
    for (int i = 0; dos_procinfo(i, &p) > 0; i++) {
        if (p.state) {
            char *own = p.name ? path_name(p.name) : "";
            int length = name ? strlen(name) : 0;
            count += name == NULL || strnicmp(own, name, length) == 0 && (own[length] == 0 || own[length] == '.');
        }
    }
    return count;
}

int t_programs(int unused)       { return programs(NULL); }
int t_program_runs(int name)     { return programs(((struct t_text *)name)->at) ? 1 : -1; }

/* --- files --- */

static int about(int name, struct dirent *entry)
{
    return dos_stat(((struct t_text *)name)->at, entry) >= 0;
}

int t_file_exists(int name)
{
    struct dirent e;
    return about(name, &e) ? 1 : -1;
}

int t_file_size(int name)
{
    struct dirent e;
    return about(name, &e) ? t_box(e.size) : 0;
}

static void two(int n, int before)
{
    t_putc(before);
    t_putc('0' + n / 10 % 10);
    t_putc('0' + n % 10);
}

/* 2026-12-25 14:05:09, or nothing. */
int t_file_time(int name)
{
    struct dirent e;
    int mark;
    if (!about(name, &e)) {
        return 0;
    }
    mark = t_open(0);
    t_put_int(e.date / 10000);
    two(e.date / 100, '-');
    two(e.date, '-');
    two(e.time / 10000, ' ');
    two(e.time / 100, ':');
    two(e.time, ':');
    return t_close(mark);
}

/* Changes whenever somebody has written the file. */
int t_file_stamp(int name)
{
    struct dirent e;
    int mark;
    if (!about(name, &e)) {
        return 0;
    }
    mark = t_open(0);
    t_put_int(e.date);
    t_putc(' ');
    t_put_int(e.time);
    t_putc(' ');
    t_put_int(e.size);
    t_putc(' ');
    t_put_int(e.cluster);
    return t_close(mark);
}

int t_file_text(int name)
{
    char part[243];
    int mark;
    int count;
    int handle = dos_open(((struct t_text *)name)->at, O_READ);
    if (handle < 0) {
        return 0;
    }
    mark = t_open(0);
    while ((count = dos_read(handle, part, 243)) > 0) {
        t_puts(part, count);
    }
    dos_close(handle);
    return t_close(mark);
}

int t_folder_files(int name)
{
    struct dirent e;
    char text[17];
    int list = t_list_new(0, 1, 0);
    for (int i = 0; dos_readdir(((struct t_text *)name)->at, i, &e) > 0; i++) {
        entry_name(&e, text);
        if (text[0] && text[0] != '.') {
            t_add(list, t_textz(text), 0);
        }
    }
    return list;
}
