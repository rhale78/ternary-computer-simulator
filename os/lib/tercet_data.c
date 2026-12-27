/* tercet_data.c - on data(o) as Type: what happened to which object waits here until the reactions run.

   The assignment calls t_ready() first, which makes room for what it will tell. So it is known that everything can be told
   before anything changes. */
#include <tercet.h>
#include <string.h>

#define EVENT(p) ((struct t_event *)(p))
#define WATCH(p) ((struct t_watch *)(p))

static int first;                          /* those that wait, in the order in which they happened */
static int last;
static int spare;                          /* empty ones */
static int spares;

static char set_[] = "\u{3}\0" "set";
static char changed[] = "\u{7}\0" "changed";
static char made[] = "\u{4}\0" "made";

static int show_event(int event, struct t_type *unused)
{
    return t_puts("event", 5);
}

struct t_type t_event_type = { show_event, t_compare_word };

static int data_round(struct t_site *site, int round);
static struct t_event *take(void);
static int put(struct t_event *e);

/* on erased(o) as Type: one for each object that was made while such a watch was there. The address is negative as long as the
   collector must not take it for one. When nobody else holds the object it becomes positive, and the reaction gets it. */
struct life {
    struct life *next;
    int object;
    struct t_site *site;
};
static struct life *living;
static struct life *gone;

static char created_[] = "\u{7}\0" "created";
static char read_[] = "\u{4}\0" "read";
static char write_[] = "\u{5}\0" "write";
static char collected[] = "\u{9}\0" "collected";

/* The collector is about to sweep: what nobody holds stays for one more time. */
static int lose(void)
{
    struct life **link = &living;
    struct life **last = &gone;
    struct life *l;
    while (*last) {
        last = &(*last)->next;
    }
    l = NULL;
    while (*link) {
        l = *link;
        if (((char *)-l->object)[-1] > 0) {
            link = &l->next;
            continue;
        }
        *link = l->next;
        l->next = NULL;
        if (l->site->first) {
            *last = l;
            last = &l->next;
        }
    }
    for (l = gone; l; l = l->next) {
        if (l->object < 0) {
            l->object = -l->object;
            l->site->changed = -1;
            t_flag = 1;
        }
        __t_revive(l->object);
    }
    return 0;
}

static void take_gone(struct t_site *site)
{
    struct life **link = &gone;
    while (*link) {
        struct life *l = *link;
        if (l->site == site) {
            struct t_event *e = take();
            e->site = site;
            e->what = 3;
            e->value = l->object;
            e->how = (int)collected;
            put(e);
            link = &gone;                  /* take() may have collected and added some: from the front again */
            while (*link != l) {
                link = &(*link)->next;
            }
            *link = l->next;
        } else {
            link = &l->next;
        }
    }
}

int t_events(void)
{
    t_root(&first);
    t_root(&last);
    t_root(&spare);
    t_root((int *)&living);
    t_root((int *)&gone);
    __t_events = data_round;
    return 0;
}

int t_ready(int count)
{
    while (spares < count) {
        int e = t_new(sizeof(struct t_event), 1, 0);
        EVENT(e)->next = EVENT(spare);
        spare = e;
        spares++;
    }
    return 0;
}

/* The variable that holds this object, or 0. Two variables with the same number do not hold the same thing. */
static int name_in(struct t_site *site, int value)
{
    if (!site->data[4]) {
        return 0;
    }
    for (int *n = site->data + 5; *n; n += 2) {
        if (*(int *)n[1] == value) {
            return n[0];
        }
    }
    return 0;
}

struct t_event *__t_event_new(int site)
{
    struct t_event *e = take();
    e->site = (struct t_site *)site;
    e->what = 4;
    return e;
}

int __t_event_put(struct t_event *e)
{
    return put(e);
}

static struct t_event *take(void)
{
    struct t_event *e;
    t_ready(1);
    e = EVENT(spare);
    spare = (int)e->next;
    spares--;
    memset(e, 0, sizeof(struct t_event));
    return e;
}

static int put(struct t_event *e)
{
    if (last) {
        EVENT(last)->next = e;
    } else {
        first = (int)e;
    }
    last = (int)e;
    e->site->changed = -1;
    return 0;
}

/* what: see struct t_event. name and member: texts or 0. old and new: values of this type. */
int t_data(int site, int line, int value, int what, int name, int member, int old, int new, int type)
{
    struct t_site *s = (struct t_site *)site;
    struct t_type *t = (struct t_type *)type;
    struct t_event *e;
    int *data = s->data;
    if (s->first == 0) {
        return 0;                          /* nobody watches at the moment */
    }
    if (s->kinds && __t_own(s)) {
        return 0;
    }
    if (s->kinds == 0 && what < 2 && (*t->compare)(old, new, t) == 0 && (what || data[3] || old == new)) {
        return 0;
    }
    if (data[0] && !t_is(value, (int *)data[0]) || data[1] && !t_has_role(value, data[1])) {
        return 0;                          /* also nothing */
    }
    if (what && name == 0) {
        name = name_in(s, value);
        if (name == 0 && data[2]) {
            return 0;
        }
    }
    /* What was told already, and is still waiting. */
    for (e = EVENT(first); e; e = e->next) {
        if (e->site == s && (s->kinds == 0 || e->line == line && e->how == (int)write_)) {
            if (what == 0 && e->what == 3 && e->value == value) {
                return 0;                  /* it was made for this place */
            }
            if (what && e->what == what && e->value == value && e->member && member && t_compare_text(e->member, member, NULL) == 0
                || what == 0 && e->what == 0 && name && e->name && t_compare_text(e->name, name, NULL) == 0) {
                e->new = new;
                e->value = what ? value : new;
                return 0;
            }
        }
    }
    e = take();
    e->site = s;
    e->what = what;
    e->value = value;
    e->how = s->kinds ? (int)write_ : what ? (int)changed : (int)set_;
    e->line = __t_line_of(line);
    e->name = name;
    e->member = member;
    e->old = old;
    e->new = new;
    e->type = t;
    return put(e);
}

/* on read(o) as Type */
int t_read_field(int site, int line, int object, int member, int value, int type)
{
    struct t_site *s = (struct t_site *)site;
    struct t_event *e;
    line = __t_line_of(line);
    if (__t_own(s) || s->data[0] && !t_is(object, (int *)s->data[0]) || s->data[1] && !t_has_role(object, s->data[1])) {
        return 0;
    }
    for (e = EVENT(first); e; e = e->next) {
        if (e->site == s && e->line == line && e->how == (int)read_ && e->value == object && t_compare_text(e->member, member, NULL) == 0) {
            e->new = value;
            return 0;
        }
    }
    e = take();
    e->site = s;
    e->what = 2;
    e->value = object;
    e->how = (int)read_;
    e->member = member;
    e->new = value;
    e->type = (struct t_type *)type;
    e->line = line;
    return put(e);
}

/* on read(x), on write(x). object: that of the field, or the block of a variable that function values share, or 0. */
static int access(int site, int line, int how, int value, int object, int what, int old)
{
    struct t_site *s = (struct t_site *)site;
    struct t_event *e;
    line = __t_line_of(line);
    if (__t_own(s)) {
        return 0;
    }
    for (e = EVENT(first); e; e = e->next) {
        if (e->site == s && e->line == line && e->how == how && e->member == object) {
            e->value = value;
            return 0;
        }
    }
    e = take();
    e->site = s;
    e->what = what;
    e->value = value;
    e->how = how;
    e->member = object;
    e->old = old;
    e->line = line;
    return put(e);
}

int t_read(int site, int line, int value, int object)
{
    return access(site, line, (int)read_, value, object, 6, 0);
}

int t_wrote(int site, int line, int value, int object, int known, int old)
{
    return access(site, line, (int)write_, value, object, known ? 5 : 6, old);
}

/* event.old: a T?, in a box when its values fill the whole word */
int t_event_old(int event, int nothing, int boxed)
{
    struct t_event *e = EVENT(event);
    return e->what != 5 ? nothing : boxed ? t_box(e->old) : e->old;
}

int t_made(int site, int line, int object)
{
    struct t_event *e;
    struct t_site *s = (struct t_site *)site;
    if (s->first && T_HAS(s, T_ERASED)) {
        struct life *l = (struct life *)t_new(sizeof(struct life), 1, 0);
        l->object = -object;
        l->site = s;
        l->next = living;
        living = l;
        __t_lost = lose;
    }
    if (s->first && (s->kinds == 0 || T_HAS(s, T_CREATED) && !__t_own(s))) {
        e = take();
        e->site = (struct t_site *)site;
        e->what = 3;
        e->value = object;
        e->how = s->kinds ? (int)created_ : (int)made;
        e->line = __t_line_of(line);
        put(e);
    }
    return 0;
}

/* A new object gets into its variable only after it was made. */
int t_event_name(int event)
{
    struct t_event *e = EVENT(event);
    if (e->name == 0) {
        e->name = name_in(e->site, e->value);
    }
    return e->name;
}

/* old or new of an object: as `say` writes them. */
int t_event_text(int event, int new)
{
    struct t_event *e = EVENT(event);
    int mark;
    if (e->type == NULL || e->what == 2 && !new) {
        return 0;
    }
    if (e->type->show == (int (*)(int, struct t_type *))t_put_quoted) {
        return new ? e->new : e->old;
    }
    mark = t_open(0);
    (*e->type->show)(new ? e->new : e->old, e->type);
    return t_close(mark);
}

/* What a `when` remembers its answer for: the object, or the variable that holds a plain value. 0: there is none */
static int key_of(struct t_event *e)
{
    if (e->site->data[4]) {
        return -e->value;
    }
    if (t_event_name((int)e)) {
        for (int *n = e->site->data + 5; *n; n += 2) {
            if (t_compare_text(n[0], e->name, NULL) == 0) {
                return n[1];
            }
        }
    }
    return 0;
}

/* Did the answer change? 1: it is yes now, -1: not any more, 0: as before. Without a key every yes counts. */
static int turned(struct t_watch *w, int key, int holds)
{
    int *link = &w->last;
    struct t_yes *y;
    if (key == 0) {
        return holds;
    }
    while (*link) {
        y = (struct t_yes *)*link;
        if (y->object == key) {
            if (holds) {
                return 0;
            }
            *link = y->next;
            return -1;
        }
        link = &y->next;
    }
    if (!holds) {
        return 0;
    }
    y = (struct t_yes *)t_new(sizeof(struct t_yes), 1, 0);
    y->object = key;
    y->next = w->last;
    w->last = (int)y;
    return 1;
}

static int data_round(struct t_site *site, int round)
{
    int end;
    struct t_event *before = NULL;
    struct t_event *e;
    int found = 0;
    int over = 0;
    if (gone && T_HAS(site, T_ERASED)) {
        take_gone(site);
    }
    end = last;                            /* what comes later belongs to the next round */
    e = EVENT(first);
    while (e && !over) {
        struct t_event *next = e->next;
        over = (int)e == end;
        if (e->site != site) {
            before = e;
            e = next;
            continue;
        }
        if (before) {
            before->next = next;
        } else {
            first = (int)next;
        }
        if (last == (int)e) {
            last = (int)before;
        }
        e->next = NULL;
        if (site->kinds == 0 && e->what < 2 && (*e->type->compare)(e->old, e->new, e->type) == 0 && (e->what || site->data[3] || e->old == e->new)
            || e->what < 4 && site->data[2] && t_event_name((int)e) == 0) {
            e = next;                      /* there and back again inside of `together`, or not one of the named */
            continue;
        }
        for (int w = -site->first; w; w = -WATCH(w)->next) {
            int what = WATCH(w)->yes;
            int argument = site->kind == T_KEY || site->kind == T_OUTPUT || site->kind == T_INPUT && (site->data[0] == 'K' || site->data[0] == 'U') ? e->value : (int)e;
            int holds;
            if (!WATCH(w)->alive || WATCH(w)->paused || e->watch && e->watch != w) {
                continue;
            }
            if (site->kind == T_ACCESS) {
                if (WATCH(w)->test == 0 || __t_look(WATCH(w)->test, 0) == e->member) {
                    found |= __t_tell_kind(WATCH(w), e, round);
                    if (site->open) {
                        site->changed = -1;
                        over = 1;
                    }
                }
                continue;
            }
            holds = WATCH(w)->test == 0 || __t_look(WATCH(w)->test, argument) > 0;
            if (site->kind == T_DATA_WHEN) {
                holds = turned(WATCH(w), key_of(e), holds);
                what = holds < 0 ? WATCH(w)->no : what;
            }
            if (holds && what) {
                if (site->kind == T_DATA_ONCE) {
                    t_erase(w);
                }
                __t_run(w, what, argument, round);
                found = 1;
                if (site->open) {          /* the reactions in between may have taken any of the others away: begin again */
                    site->changed = -1;
                    over = 1;
                }
            }
        }
        /* Reactions may have added something behind the last one, or taken nothing away: `before` is still there. */
        e = before ? before->next : EVENT(first);
    }
    return found;
}
