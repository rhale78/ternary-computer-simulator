/* tercet_watch.c - on, when and once: what runs when something has changed.

   The compiler knows for each watch in the source which variables, fields and lists its value depends on. An assignment to
   one of them sets `changed` in the struct t_site of that watch, and t_react() comes at the end of the statement. It works
   out the values of the watches that are concerned, compares them with those from before, and runs the reactions.

   A watch lives in a block of the collector. The block of the program where it stands holds it, or its object. The list of a
   site must not: an object goes away with its watches when nobody needs it any more. So the addresses in that list are
   negative, which the collector does not take for addresses, and it tells us before it gives memory back. */
#include <tercet.h>
#include <string.h>

#define MOST_ROUNDS 1000

#define WATCH(p) ((struct t_watch *)(p))

int t_top[1];                              /* the watches of the program itself */
int *__t_sites;                            /* all, in the order of the source, 0 behind the last */
static int apart;                          /* so many `together` are open */
int __t_looking;
int t_flag;
int t_late;
int __t_held(void) { return t_busy || apart; }
void (*__t_begin)(struct t_watch *w);
void (*__t_begun)(void);
int  (*__t_timed)(struct t_watch *w);
int  (*__t_input_begin)(struct t_watch *w);
int  (*__t_events)(struct t_site *site, int round);
int __t_replay;
int __t_levels;
int (*__t_region)(struct t_watch *w, int line, int round);
int (*__t_state)(struct t_watch *w, int line, int round);
int (*__t_state_begin)(struct t_watch *w);
int (*__t_scope)(struct t_watch *chain);
int (*__t_ending)(void);
int (*__t_lost)(void);
int __t_quiet;
static int absent;                         /* the test found that something is not there yet */
static int dead;                           /* some that were erased are still in the lists */

static int forget(void);
static void unwind(int depth);
static int show_watch(int watch, struct t_type *unused);

struct t_type t_watch_type = { show_watch, t_compare_word };

int t_watches(int all)
{
    __t_sites = (int *)all;
    __t_before_sweep = forget;
    __t_unwind = unwind;
    t_root(t_top);
    t_root(&t_now);
    return 0;
}

static int show_watch(int watch, struct t_type *unused)
{
    return t_puts("watch", 5);
}

/* --- the lists --- */

static void unlink(struct t_watch *w)
{
    struct t_site *site = w->site;
    if (w->before) {
        WATCH(-w->before)->next = w->next;
    } else {
        site->first = w->next;
    }
    if (w->next) {
        WATCH(-w->next)->before = w->before;
    } else {
        site->last = w->before;
    }
}

/* While reactions run, somebody may stand at a watch in a list. So the erased ones stay in it until that is over. */
static void clean(void)
{
    dead = 0;
    for (int *s = __t_sites; *s; s++) {
        int w = -((struct t_site *)*s)->first;
        while (w) {
            int next = -WATCH(w)->next;
            if (!WATCH(w)->alive) {
                unlink(WATCH(w));
            }
            w = next;
        }
    }
}

/* The collector has marked everything that somebody can reach: the byte in front of a block is positive then. */
static int forget(void)
{
    if (__t_lost) {
        (*__t_lost)();
    }
    if (__t_region) {
        (*__t_region)(NULL, 0, -1);
    }
    for (int *s = __t_sites; *s; s++) {
        int w = -((struct t_site *)*s)->first;
        while (w) {
            int next = -WATCH(w)->next;
            if (((char *)w)[-1] <= 0) {
                unlink(WATCH(w));
            } else if (WATCH(w)->site->kind == T_DATA_WHEN && WATCH(w)->site->data[4]) {
                int *link = &WATCH(w)->last;
                while (*link) {
                    struct t_yes *y = (struct t_yes *)*link;
                    if (((char *)-y->object)[-1] <= 0) {
                        *link = y->next;
                    } else {
                        link = &y->next;
                    }
                }
            }
            w = next;
        }
    }
    return 0;
}

/* --- values --- */

/* A reaction needs a variable that is declared further down. */
int t_too_early(int name, int where, int line)
{
    int mark = t_open(0);
    t_puts("this reaction uses ", 19);
    t_puts((char *)name, strlen((char *)name));
    t_puts(", which gets its value only in line ", 36);
    t_put_int(where);
    return t_fail(t_close(mark), line);
}

int t_absent(int nothing)
{
    absent = 1;
    return nothing;
}

/* What is compared with later: a list or map can change, so it is copied with all lists in it. */
static int keep(int value, struct t_type *type)
{
    if (value == 0) {
        return 0;
    }
    if (type->show == t_show_list) {
        struct t_list *l;
        value = t_copy(value);
        l = (struct t_list *)value;
        if (l->scan) {
            for (int i = 0; i < l->count; i++) {
                l->at[i] = keep(l->at[i], type->a);
            }
        }
    } else if (type->show == t_show_map) {
        struct t_map *m;
        value = t_map_copy(value);
        m = (struct t_map *)value;
        if (m->scan) {
            for (int i = 0; i < m->used; i++) {
                m->at[i].value = keep(m->at[i].value, type->b);
            }
        }
    } else if (type->show == t_show_tuple) {
        struct t_type **parts = (struct t_type **)type->a;
        int count = 0;
        while (parts[count]) {
            count++;
        }
        value = t_tuple_words(1, count, (int *)value);
        for (int i = 0; i < count; i++) {
            ((int *)value)[i] = keep(((int *)value)[i], parts[i]);
        }
    } else if (type->show == t_show_maybe) {
        value = keep(value, type->a);
    }
    return value;
}

static int call(int function, int argument)
{
    return (*(int (**)())function)(function, argument);
}

/* The value now. absent tells whether there is one. */
static int look(struct t_watch *w)
{
    struct t_site *site = w->site;
    struct t_try block;
    int value;
    absent = 0;
    __t_looking = 1;
    if (!site->risky) {
        value = call(w->test, 0);
        __t_looking = 0;
        return value;
    }
    if (setjmp((int *)t_try((int)&block)) == 0) {
        value = call(w->test, 0);
        t_done();
        __t_looking = 0;
        return value;
    }
    __t_looking = 0;
    if (t_failed_kind() != T_PLACE) {
        t_again();
    }
    absent = 1;
    return site->nothing;
}

int __t_value(struct t_watch *w, int *there)
{
    int value = look(w);
    *there = !absent;
    return value;
}

int __t_own(struct t_site *site)
{
    return __t_looking || __t_quiet || t_now && WATCH(t_now)->site == site;
}

int __t_line_of(int changed)
{
    return changed < 0 ? 0 : changed @ 9841;
}

/* `when` without a part for maybe takes it as no, like `if`. */
static int state(struct t_watch *w)
{
    int value = look(w);
    if (absent) {
        value = 0;
    }
    return value == 0 && w->maybe == 0 ? -1 : value;
}

/* A condition, now. */
int t_holds(int watch)
{
    return WATCH(watch)->alive ? state(WATCH(watch)) : 1;          /* a `once` that has run is gone */
}

int __t_look(int function, int argument)
{
    struct t_try block;
    int value;
    absent = 0;
    __t_quiet = 1;
    if (setjmp((int *)t_try((int)&block)) == 0) {
        value = call(function, argument);
        t_done();
        __t_quiet = 0;
        return absent ? 0 : value;
    }
    __t_quiet = 0;
    if (t_failed_kind() != T_PLACE) {
        t_again();
    }
    return 0;
}

int __t_run(int watch, int function, int argument, int round)
{
    t_now = watch;
    struct t_site *site = WATCH(watch)->site;
    int replay = __t_replay;
    int levels = __t_levels;
    site->round = round;
    if (!site->open) {
        return call(function, argument);
    }
    site->runs = t_depth;
    t_busy = 0;
    __t_replay = 0;                        /* it takes long, so to it the pins are as they are */
    call(function, argument);
    t_busy = 1;
    __t_replay = replay;
    __t_levels = levels;
    site->runs = 0;
    t_flag = 1;                            /* what became due for this one meanwhile */
    return 0;
}

/* A failure went out of the reactions that were deeper than this. */
static void unwind(int depth)
{
    t_depth = depth;
    for (int *s = __t_sites; *s; s++) {
        if (((struct t_site *)*s)->runs > depth) {
            ((struct t_site *)*s)->runs = 0;
            ((struct t_site *)*s)->changed = -1;
        }
    }
    __t_replay = 0;
}

static void take_value(struct t_watch *w)
{
    if (w->site->kind < 0) {
        if (w->site->kind == T_STATE) {
            (*__t_state_begin)(w);
        } else if (w->site->kind == T_REGION) {
            (*__t_region)(w, 0, 0);
        }
        return;
    }
    if (__t_begin) {
        (*__t_begin)(w);
    }
    if (w->site->kind >= T_INPUT && w->site->data) {         /* what stands in the brackets behind the devices */
        w->last = call(w->maybe, 0);
    }
    if (__t_input_begin && w->site->kind >= T_KEY) {
        (*__t_input_begin)(w);
    }
    if (w->site->kind >= T_EVERY) {            /* its last: when it is due, or the objects for which `when` is yes */
        return;
    }
    if (w->site->kind == T_CHANGE) {
        int value = look(w);
        int there = !absent;
        value = there ? keep(value, w->site->type) : 0;    /* first: there may be no memory */
        w->there = there;
        w->last = value;
    } else {
        w->last = w->site->kind == T_ONCE ? -1 : state(w);
    }
}

/* --- reactions --- */

/* What has to run now, a function value, or 0. argument: the value before. */
static int reaction(struct t_watch *w, int *argument)
{
    struct t_site *site = w->site;
    int value;
    int there;
    *argument = 0;
    if (site->kind >= T_EVERY) {
        return (*__t_timed)(w);
    }
    if (site->kind != T_CHANGE) {
        value = state(w);
        if (value == w->last) {
            return 0;
        }
        w->last = value;
        if (site->kind == T_ONCE) {
            if (value != 1) {
                return 0;
            }
            t_erase((int)w);
        }
        return value > 0 ? w->yes : value ? w->no : w->maybe;
    }
    value = look(w);
    if (absent) {
        w->there = 0;
        return 0;                          /* it has gone. When it comes back, that is a change */
    }
    if (w->there) {
        if (value == w->last && site->type->show != t_show_list && site->type->show != t_show_map
            || (*site->type->compare)(value, w->last, site->type) == 0) {
            return 0;
        }
        *argument = site->boxed ? t_box(w->last) : w->last;
    } else {
        *argument = site->nothing;
    }
    value = keep(value, site->type);
    there = w->there;
    w->there = 1;
    w->last = value;
    return there || site->risky ? w->yes : 0;              /* the first value of a variable: there is no other before it */
}

/* What went round in circles ran again and again up to now. */
static void too_many(void)
{
    int mark = t_open(0);
    int line = 0;
    t_puts("these reactions set each other off without end: ", 48);
    for (int *s = __t_sites; *s; s++) {
        struct t_site *site = (struct t_site *)*s;
        if (site->round > MOST_ROUNDS - 100) {
            t_puts(", ", line ? 2 : 0);
            line = line ? line : site->line;
            t_puts(site->text, strlen(site->text));
            t_puts(" in line ", 9);
            t_put_int(site->line @ 9841);
        }
        site->changed = 0;
    }
    t_fail(t_close(mark), line);
}

/* One round looks at each site once, in the order of the source. What reactions change comes in the next round. */
static int one_round(int round)
{
    int found = 0;
    int line;
    for (int *s = __t_sites; *s; s++) {
        struct t_site *site = (struct t_site *)*s;
        if (site->changed == 0 || site->runs) {
            continue;
        }
        line = site->changed;
        site->changed = 0;
        site->round = 0;
        if (site->kind >= T_DATA && site->kind != T_IDLE || site->kind == T_ACCESS) {
            found |= (*__t_events)(site, round);
            continue;
        }
        for (int w = -site->first; w; w = -WATCH(w)->next) {
            int argument;
            int what;
            if (!WATCH(w)->alive || WATCH(w)->paused) {
                continue;
            }
            if (site->kind == T_STATE) {
                found |= (*__t_state)(WATCH(w), line, round);
                continue;
            }
            if (site->kind == T_REGION) {
                found |= (*__t_region)(WATCH(w), line, round);
                continue;
            }
            what = reaction(WATCH(w), &argument);
            if (what) {
                __t_run(w, what, argument, round);
                found = 1;
            }
        }
    }
    return found;
}

int t_react(void)
{
    int rounds = 0;
    int kept = t_now;
    if (t_busy || apart) {
        return 0;
    }
    t_busy = 1;
    t_depth++;
    while (one_round(++rounds)) {
        if (rounds > MOST_ROUNDS) {
            too_many();
        }
    }
    t_now = kept;
    t_busy = 0;
    if (--t_depth == 0 && dead) {
        clean();
    }
    if (t_late) {
        t_late = 0;
        t_flag = 1;
    }
    return 1;
}

int t_together(void)
{
    apart++;
    return 0;
}

int t_apart(void)
{
    if (--apart == 0) {
        t_react();
    }
    return 0;
}

/* --- beginning and end --- */

/* The end of the program. Once, whatever happens in between: a mistake in one of them ends only that one, and is told. */
static int run_exits(int unused)
{
    static int *site;
    static int watch;
    if (site == NULL) {
        site = __t_sites;
        apart = 0;
        t_root(&watch);                    /* the next one, while a reaction runs that may let it go */
    }
    while (*site) {
        if (((struct t_site *)*site)->kind == T_EXIT) {
            watch = watch ? watch : -((struct t_site *)*site)->first;
            while (watch) {
                struct t_watch *w = WATCH(watch);
                watch = -w->next;
                if (w->alive && !w->paused) {
                    w->alive = 0;
                    t_busy = 0;
                    t_depth = 0;
                    call(w->yes, 0);
                }
            }
        }
        site++;
    }
    if (__t_ending) {
        t_busy = 0;
        t_depth = 0;
        (*__t_ending)();
    }
    return 0;
}

int t_watch_new(int site)
{
    int w = t_new(sizeof(struct t_watch), 1, 0);
    memset((void *)w, 0, sizeof(struct t_watch));
    WATCH(w)->site = (struct t_site *)site;
    return w;
}

/* chain: the variable or field that holds the watches of a block or an object. */
int t_watch_start(int watch, int chain, int test, int yes, int no, int maybe)
{
    struct t_watch *w = WATCH(watch);
    struct t_site *site = w->site;
    w->test = test;
    w->yes = yes;
    w->no = no;
    w->maybe = maybe;
    w->home = t_home(&w->serial);
    if (site->kind == T_EXIT) {
        __t_exit = run_exits;
    } else {
        take_value(w);
        if (T_HAS(site, T_SCOPE)) {
            __t_exit = run_exits;
        }
    }
    w->alive = 1;
    w->below = *(struct t_watch **)chain;
    *(int *)chain = watch;
    w->before = site->last;
    if (site->last) {
        WATCH(-site->last)->next = -watch;
    } else {
        site->first = -watch;
    }
    site->last = -watch;
    if (__t_begun) {
        (*__t_begun)();
    }
    if (site->kind == T_ONCE) {
        site->changed = -1;                 /* it may be so already */
        t_react();
    }
    return 0;
}

int t_erase(int watch)
{
    struct t_watch *w = WATCH(watch);
    if (w->alive) {
        w->alive = 0;
        if (t_depth) {
            dead = 1;
        } else {
            unlink(w);
        }
    }
    return 0;
}

int t_erase_this(void)
{
    return t_erase(t_now);
}

/* erase change(x): those of one site that look at the same x. test is the function that works x out here. When it has taken
   the same variables along as that of the watch, it is the same x, and not one of another call or object. */
int t_erase_all(int site, int test, int count)
{
    int w = -((struct t_site *)site)->first;
    while (w) {
        int next = -WATCH(w)->next;
        int *a = (int *)WATCH(w)->test;
        int i = 1;
        while (i <= count && a[i] == ((int *)test)[i]) {
            i++;
        }
        if (i > count) {
            t_erase(w);
        }
        w = next;
    }
    return 0;
}

/* The end of a block. */
int t_leave(int chain)
{
    struct t_watch *w = *(struct t_watch **)chain;
    if (__t_scope) {
        (*__t_scope)(w);
    }
    *(int *)chain = 0;
    while (w) {
        t_erase((int)w);
        w = w->below;
    }
    return 0;
}

int t_watch_active(int watch)
{
    return watch && WATCH(watch)->alive ? 1 : -1;
}

int t_watch_pause(int watch)
{
    WATCH(watch)->paused = 1;
    return 0;
}

/* What changed in between is not made up for. */
int t_watch_resume(int watch)
{
    struct t_watch *w = WATCH(watch);
    if (w->paused) {
        w->paused = 0;
        if (w->alive) {
            take_value(w);
            if (w->site->kind == T_ONCE) {
                w->site->changed = -1;
                t_react();
            }
        }
    }
    return 0;
}
