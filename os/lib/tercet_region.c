/* tercet_region.c - on write(p[0..9]): places in memory, whoever writes there. The program itself, a function in C, a thread, the
   disk controller: the chip U26 sees all that goes over the bus (watch.h). It knows three places, and keeps the first touch
   until somebody asks. We ask behind each statement that could have written there, and every 20 ms. */
#include <tercet.h>
#include <string.h>
#include <watch.h>

struct t_place {                           /* what the function of the watch gives: a block of the collector */
    int pointer;
    int from;                              /* p[from] is the first one */
    int count;
};
#define PLACE(p) ((struct t_place *)(p))
#define WATCH(p) ((struct t_watch *)(p))

static struct region {
    int watch;                             /* negative, so that the collector does not count it; 0: the place is free */
    int address;                           /* 0: the list has no items now */
    int known;                             /* the struct t_place: a root */
    int is_news;                           /* the chip has told something about it, and the watch has not asked yet: */
    struct touch news;
} regions[3];

static char write_[] = "\u{5}\0" "write";
static char program_[] = "\u{7}\0" "program";
static char chip_[] = "\u{4}\0" "chip";

int t_region(int pointer, int from, int to, int is_range, int line)
{
    int p;
    to = is_range ? to : from;
    __t_shown(pointer, from, line);
    __t_shown(pointer, to, line);
    p = t_new(sizeof(struct t_place), 1, line);
    PLACE(p)->pointer = pointer;
    PLACE(p)->from = from;
    PLACE(p)->count = to < from ? 1 : to - from + 1;
    return p;
}

static void give_up(struct region *r)
{
    if (r->watch) {
        watch_place(r - regions - 1, NULL, 0, 0);
    }
    r->watch = r->address = r->known = r->is_news = 0;
}

static int step_of(struct region *r)
{
    return __t_step(PLACE(r->known)->pointer);
}

static int set(struct region *r)
{
    r->is_news = 0;
    return watch_place(r - regions - 1, (void *)r->address, r->address ? PLACE(r->known)->count * step_of(r) : 0, WATCH_WRITES);
}

/* A list has grown, and its items are somewhere else now, or it has none. */
static int moved(void)
{
    for (struct region *r = regions; r < regions + 3; r++) {
        if (r->watch) {
            int base = t_shows_base(PLACE(r->known)->pointer);
            int now = base ? base + PLACE(r->known)->from * step_of(r) : 0;
            if (now != r->address) {
                r->address = now;
                set(r);
            }
        }
    }
    return 0;
}

static int begin(struct t_watch *w)
{
    int place = (*(int (**)())w->test)(w->test, 0);        /* a place that is not there is a mistake here */
    struct region *r = regions;
    int result;
    for (struct region *one = regions; one < regions + 3; one++) {
        if (one->watch && !WATCH(-one->watch)->alive) {
            give_up(one);
        }
    }
    while (r < regions + 3 && r->watch && r->watch != -(int)w) {
        r++;
    }
    if (r == regions + 3) {
        t_kind = T_MEMORY;
        return t_failc("the bus watcher knows only three places, and all are taken", w->site->line);
    }
    r->known = place;
    r->address = __t_shown(PLACE(place)->pointer, PLACE(place)->from, w->site->line);
    result = set(r);
    if (result < 0) {
        r->known = r->address = 0;
        t_kind = T_MEMORY;
        return t_failc(result == E_DENIED ? "another program has the bus watcher" : "the bus watcher takes only memory of the program itself", w->site->line);
    }
    r->watch = -(int)w;
    return 0;
}

/* The collector is about to sweep: a watch that nobody holds takes its place along. */
static void forget(void)
{
    for (struct region *r = regions; r < regions + 3; r++) {
        if (r->watch && ((char *)-r->watch)[-1] <= 0) {
            give_up(r);
        }
    }
}

/* The chip tells what it has seen, and that waits at the region it belongs to: any of the watches can be the first that asks. */
static void ask(int line)
{
    struct touch t;
    while (watch_wait(&t, 0) == 1) {
        struct region *r = &regions[t.place + 1];
        struct t_watch *w = WATCH(-r->watch);
        if (r->watch == 0) {
            continue;
        }
        if (!w->alive) {
            give_up(r);
        } else if (!w->paused) {
            if (r->is_news) {
                r->news.more = 1;
                continue;
            }
            r->news = t;
            r->is_news = 1;
            w->site->changed = line ? line : -1;
        }
    }
}

static int look(struct t_watch *w, int line, int round)
{
    struct region *r = regions;
    struct t_event *e;
    int pointer;
    int place;
    if (round < 0) {
        forget();
        return 0;
    }
    if (round == 0) {
        return begin(w);
    }
    ask(line);
    while (r < regions + 3 && r->watch != -(int)w) {
        r++;
    }
    if (r == regions + 3 || !r->is_news) {
        return 0;
    }
    r->is_news = 0;
    pointer = PLACE(r->known)->pointer;
    place = (r->news.address - r->address) / step_of(r);
    place = PLACE(r->known)->from + (place < 0 ? 0 : place);
    if (place >= t_shows_count(pointer)) {
        return 0;                          /* the list has got shorter: nothing is there any more */
    }
    e = __t_event_new((int)w->site);
    e->value = t_follow(pointer, place, 0);
    e->how = (int)write_;
    e->name = place;
    e->member = (int)(r->news.by_chip ? chip_ : program_);
    e->old = r->news.more ? 1 : -1;
    e->line = __t_line_of(line);
    __t_tell_kind(w, e, round);
    if (r->watch == -(int)w && w->alive) {
        set(r);                            /* what the reaction itself has written there is no news */
    }
    return 1;
}

int t_regions(void)
{
    for (int i = 0; i < 3; i++) {
        t_root(&regions[i].known);
    }
    __t_region = look;
    __t_moved = moved;
    return 0;
}
