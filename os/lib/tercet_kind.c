/* tercet_kind.c - on created, erased, ref change, added and removed: what has become of a value.

   They are watches like `on change`: a statement that can have changed something sets `changed`, and then the value is looked
   at and compared with that from before. Only the question is another one. `erased` has a second cause, the end of the block of
   its variable: t_leave() asks for that, and the end of the program does. */
#include <tercet.h>
#include <string.h>

static char created_[] = "\u{7}\0" "created";
static char ref_[] = "\u{3}\0" "ref";
static char added_[] = "\u{5}\0" "added";
static char removed_[] = "\u{7}\0" "removed";
static char nothing_[] = "\u{7}\0" "nothing";
static char scope_[] = "\u{5}\0" "scope";
static char end_[] = "\u{3}\0" "end";

static struct t_event *event(struct t_watch *w, char *how, int line, int value)
{
    struct t_event *e = __t_event_new((int)w->site);
    e->what = 6;
    e->how = (int)how;
    e->line = line;
    e->value = value;
    return e;
}

/* Runs the reaction, if its `where` says yes. Also for read and write. */
int __t_tell_kind(struct t_watch *w, struct t_event *e, int round)
{
    if (!w->alive || w->maybe && __t_look(w->maybe, (int)e) <= 0) {
        return 0;
    }
    if (T_HAS(w->site, T_SINGLE)) {
        t_erase((int)w);
    }
    __t_run((int)w, w->yes, (int)e, round);
    return 1;
}

/* The value of a T? without its box. */
static int plain(struct t_site *site, int value)
{
    return T_HAS(site, T_UNBOX) ? *(int *)value : value;
}

/* there: is there a value, and is it more than nothing? *absent: not even a place for it */
static int now(struct t_watch *w, int *there, int *absent)
{
    int value = __t_value(w, there);
    *absent = !*there;
    if (*there && T_HAS(w->site, T_MAYBE_THERE) && value == w->site->nothing) {
        *there = 0;
    }
    return value;
}

static int copy(struct t_site *site, int value)
{
    return site->type->show == t_show_map ? t_map_copy(value) : t_copy(value);
}

static int begin(struct t_watch *w)
{
    int there;
    int absent;
    int value = now(w, &there, &absent);
    if (T_HAS(w->site, T_ADDED) || T_HAS(w->site, T_REMOVED)) {
        value = there ? copy(w->site, value) : 0;
    }
    w->last = value;
    w->there = there;
    return 0;
}

/* --- added and removed --- */

/* The events that were found. It stands on the stack, where the collector looks: a new event can start it. And a reaction that
   waits can lead here once more, with a chain of its own. */
struct chain {
    struct t_event *first;
    struct t_event *last;
};

static void add(struct chain *c, struct t_watch *w, char *how, int line, int place, int value)
{
    struct t_event *e = event(w, how, line, value);
    e->name = place;
    if (c->last) {
        c->last->next = e;
    } else {
        c->first = e;
    }
    c->last = e;
}

/* 0: they are the same */
static int compare_lists(struct chain *c, struct t_watch *w, struct t_list *old, struct t_list *new, int line)
{
    struct t_type *t = w->site->type->a;
    int begin = 0;
    int old_end = old->count;
    int new_end = new->count;
    char *taken;
    while (begin < old_end && begin < new_end && (*t->compare)(old->at[begin], new->at[begin], t) == 0) {
        begin++;
    }
    while (old_end > begin && new_end > begin && (*t->compare)(old->at[old_end - 1], new->at[new_end - 1], t) == 0) {
        old_end--;
        new_end--;
    }
    if (old_end == begin && new_end == begin) {
        return 0;
    }
    taken = (char *)t_new(new_end - begin + 1, 0, 0);
    memset(taken, 0, new_end - begin + 1);
    for (int i = begin; i < old_end; i++) {
        int j = begin;
        while (j < new_end && (taken[j - begin] || (*t->compare)(old->at[i], new->at[j], t))) {
            j++;
        }
        if (j < new_end) {
            taken[j - begin] = 1;
        } else if (T_HAS(w->site, T_REMOVED)) {
            add(c, w, removed_, line, i, old->at[i]);
        }
    }
    for (int j = begin; j < new_end && T_HAS(w->site, T_ADDED); j++) {
        if (!taken[j - begin]) {
            add(c, w, added_, line, j, new->at[j]);
        }
    }
    return 1;
}

/* What is in the one and not in the other */
static void compare_maps(struct chain *c, struct t_watch *w, int one, int other, char *how, int line)
{
    for (int i = 0; (i = t_map_next(one, i)) != 0;) {
        int key = t_map_key(one, i);
        if (t_has(key, other) <= 0) {
            add(c, w, how, line, key, t_map_value(one, i));
        }
    }
}

static int items(struct t_watch *w, int line, int round)
{
    int there;
    int absent;
    int found = 0;
    int other = 1;
    int value = now(w, &there, &absent);
    struct chain found_ones;
    if (!there || !w->there) {             /* a list that comes into being has no new items */
        w->last = there ? copy(w->site, value) : 0;
        w->there = there;
        return 0;
    }
    found_ones.first = NULL;
    found_ones.last = NULL;
    if (w->site->type->show == t_show_map) {
        if (T_HAS(w->site, T_REMOVED)) {
            compare_maps(&found_ones, w, w->last, value, removed_, line);
        }
        if (T_HAS(w->site, T_ADDED)) {
            compare_maps(&found_ones, w, value, w->last, added_, line);
        }
    } else {
        other = compare_lists(&found_ones, w, (struct t_list *)w->last, (struct t_list *)value, line);
    }
    if (other) {
        w->last = copy(w->site, value);    /* before the reactions: they may change it once more */
    }
    while (found_ones.first) {
        struct t_event *e = found_ones.first;
        found_ones.first = e->next;        /* the rest stays on the stack while the reaction runs */
        e->next = NULL;
        found |= __t_tell_kind(w, e, round);
    }
    return found;
}

/* --- created, erased, ref change --- */

static int state(struct t_watch *w, int line, int round)
{
    struct t_site *site = w->site;
    struct t_event *e = NULL;
    int there;
    int absent;
    int value;
    int old = w->last;
    int was = w->there;
    line = __t_line_of(line);
    if (T_HAS(site, T_ADDED) || T_HAS(site, T_REMOVED)) {
        return items(w, line, round);
    }
    value = now(w, &there, &absent);
    w->last = value;
    w->there = there;
    if (!was && there && T_HAS(site, T_CREATED)) {
        e = event(w, created_, line, plain(site, value));
    } else if (was && !there && T_HAS(site, T_ERASED)) {
        e = event(w, absent || T_HAS(site, T_POLLED) ? removed_ : nothing_, line, plain(site, old));
    } else if (T_HAS(site, T_REF) && value != old && !absent && (was || T_HAS(site, T_MAYBE_THERE))) {
        e = event(w, ref_, line, value);
        e->old = old;
        e->what = 5;
    }
    return e ? __t_tell_kind(w, e, round) : 0;
}

/* --- the end of a block, and of the program --- */

static void end_of(struct t_watch *w, char *how)
{
    int there;
    int absent;
    int value = now(w, &there, &absent);
    if (there) {
        struct t_event *e = event(w, how, 0, plain(w->site, value));
        __t_tell_kind(w, e, 0);
    }
}

/* In a reaction and in `together`, too: later the variable would be gone. */
static int scope(struct t_watch *chain)
{
    struct t_try block;
    struct t_watch *w = chain;
    int busy = t_busy;
    int kept = t_now;
    while (w && !(w->alive && !w->paused && T_HAS(w->site, T_SCOPE))) {
        w = w->below;
    }
    if (w == NULL) {
        return 0;
    }
    t_busy = 1;
    t_depth++;
    if (setjmp((int *)t_try_always((int)&block)) == 0) {
        for (; w; w = w->below) {
            if (w->alive && !w->paused && T_HAS(w->site, T_SCOPE)) {
                w->paused = 1;             /* once: also when the reaction ends the program */
                end_of(w, scope_);
            }
        }
        t_done();
    } else {
        for (w = chain; w; w = w->below) {
            t_erase((int)w);
        }
        t_busy = busy;
        t_depth--;
        t_now = kept;
        t_again();
    }
    t_depth--;
    t_busy = busy;
    t_now = kept;
    t_react();                             /* what they have changed: the other watches of the block are still there */
    return 0;
}

/* Called again after a mistake in one of them. */
static int ends(void)
{
    for (int *s = __t_sites; *s; s++) {
        struct t_site *site = (struct t_site *)*s;
        int w = T_HAS(site, T_SCOPE) ? -site->first : 0;
        while (w) {
            struct t_watch *watch = (struct t_watch *)w;
            w = -watch->next;
            if (watch->alive && !watch->paused) {
                watch->paused = 1;
                end_of(watch, end_);
            }
        }
    }
    return 0;
}

int t_kinds(void)
{
    __t_state = state;
    __t_state_begin = begin;
    __t_scope = scope;
    __t_ending = ends;
    return 0;
}
