/* watch.c - on, when, once and live.

   A watch is a function that gives its value, and one function for each reaction. When the whole program is checked,
   plan_watches() follows the first one through all that it uses, and notes at each variable, field and kind of list which
   watches depend on it. An assignment to one of those says so to the library, which does the rest: see tercet_watch.c.
   Where nobody watches, nothing is written, and it costs nothing. */
#include "tct.h"

struct site *all_sites;                /* in the order of the source */
int clock_now;
int kinds_used;
int regions_used;
static int region_welcome;             /* on write(p[0..9]) is checked: the only place where a pointer has a part */

static struct site *checking;          /* the watch whose value is checked now */
static struct fun early;               /* where the value of a variable is looked at before its turn */
static int sites_made;

/* erase change(x) */
struct eraser {
    struct eraser *next;
    struct node *node;
};
static struct eraser *erasers;

/* Lists and maps have no names: all of one type count as one thing. */
struct content {
    struct content *next;
    struct type *type;
    struct sites *sites;
};
static struct content *contents;

int in_watch(int which)
{
    for (struct fun *f = here; f; f = f->outer) {
        if (f->tree && f->tree->kind == N_FN && f->tree->high == which) {
            return 1;
        }
    }
    return 0;
}

int is_live(struct sym *s)
{
    return s->tree && s->tree->kind == N_VAR && s->tree->a && s->tree->a->kind == N_FN && s->tree->a->high == FN_LIVE;
}

/* The function that belongs to the source: function values are made again whenever it is checked. */
static struct fun *root_of(struct fun *f)
{
    while (f->outer) {
        f = f->outer;
    }
    return f;
}

struct sym *origin(struct sym *s)
{
    while (s->from && s->kind == S_VAR) {
        s = s->from;
    }
    return s;
}

/* --- checking --- */

static struct site *site_of(struct node *n)
{
    struct fun *root = root_of(here);
    struct site **p;
    struct site *s;
    for (s = all_sites; s; s = s->next) {
        if (s->node == n && s->outer == root) {
            return s;
        }
    }
    s = get(sizeof(struct site));
    s->node = n;
    s->outer = root;
    s->class = root->kind == F_METHOD && strncmp(root->sym->name->text, "on__", 4) == 0 && here == root ? root->class : NULL;
    if (root != &early) {
        s->number = ++sites_made;
        for (p = &all_sites; *p && (*p)->node->at <= n->at; p = &(*p)->next) {
        }
        s->next = *p;
        *p = s;
    }
    return s;
}

void note_risky(void)
{
    if (checking && in_watch(FN_TEST)) {
        checking->risky = 1;
    }
}

struct type *no_such_name(struct node *n)
{
    struct name *near = near_name(n->name);
    if (checking == NULL) {
        warning(n->at, "nothing is ever called '%n'; this erases nothing", n->name);
        return &t_error;
    }
    checking->dead = 1;
    if (n->name->inner_at > checking->node->at && checking->outer->sym && n->name->inner_fun == checking->outer->sym->name) {
        error(n->at, "%n gets its value only in line %d; in a function the watch stands below the variables that it names", n->name,
              LINE_OF(n->name->inner_at));
        return &t_error;
    }
    if (n->name->inner_at) {
        warning(checking->node->at, "'%n' exists only inside of the function %n, line %d, and cannot be seen here; this watch never runs",
                n->name, n->name->inner_fun, LINE_OF(n->name->inner_at));
    } else if (near) {
        warning(checking->node->at, "nothing is ever called '%n'; this watch never runs. Did you mean '%n'?", n->name, near);
    } else {
        warning(checking->node->at, "nothing is ever called '%n'; this watch never runs", n->name);
    }
    return &t_error;
}

struct type *early_type(struct sym *s, int at)
{
    struct node *n = s->tree;
    struct type *t;
    if (s->early) {
        return s->early;
    }
    if (n->kind == N_ON) {
        return s->early = &t_watch;
    }
    if (n->kind == N_VAR && n->b) {
        return s->early = type_from(n->b);
    }
    if (s->state) {
        error(s->at, "the type of %n depends on itself; write its type", s->name);
        return s->early = &t_error;
    }
    s->state = 1;
    {
        struct left *kept = scope_leave();
        struct fun *outer = here;
        struct class *outer_class = inside;
        struct site *watch = checking;
        early.kind = F_PROGRAM;
        early.uses = NULL;
        here = &early;
        inside = NULL;
        checking = NULL;
        t = n->kind == N_VAR ? variable_type(&n->a, n->name) : check_plain(&n->a);
        here = outer;
        inside = outer_class;
        checking = watch;
        scope_return(kept);
    }
    if (n->kind == N_UNPACK) {
        struct types *l = t->list;
        for (struct node *name = n->e; name && name->name != s->name; name = name->next) {
            l = l ? l->next : NULL;
        }
        t = l ? real_type(l->type) : &t_error;
    }
    s->state = 0;
    return s->early = t;
}

/* T? for a value whose place may not have been there before. */
static struct type *type_before(struct site *s, struct type *t)
{
    return s->risky && t->kind != T_MAYBE && t->kind != T_ERROR ? maybe_of(t) : t;
}

/* Does the variable end with the block in which the watch stands? */
static int ends_here(struct node *n)
{
    struct sym *x;
    if (n->kind != N_NAME || n->sym == NULL || n->sym->kind != S_VAR) {
        return 0;
    }
    x = origin(n->sym);
    return x->fun ? x->fun == here && x->depth == block_depth : at_program_level();
}

int takes_region(void)
{
    return region_welcome;
}

/* on write(p[2..5]), on write(p[2]) and on write(p.value): these places in memory, whoever writes there. */
static void check_region(struct node *n, struct site *s, struct node *x)
{
    struct node *region = get(sizeof(struct node));
    struct type *t = real_type(x->a->type);
    regions_used = system_used = 1;
    if (KINDS(n) % 2187 != KIND_WRITE) {
        error(n->at, "at places in memory only 'write' can be watched: what is read often comes from the data cache, and nobody else sees that");
        s->dead = 1;
    }
    n->op = W_REGION;
    region->kind = N_REGION;
    region->at = x->at;
    region->type = t;
    region->a = x->a;
    region->effect = 1;
    if (x->kind == N_INDEX) {
        region->b = x->b->kind == N_RANGE ? x->b->a : x->b;
        region->c = x->b->kind == N_RANGE ? x->b->b : NULL;
    }
    n->a->b->a = region;
    s->type = real_type(t->a);
}

/* on read, write(x), on created, erased, ref change(x), on added, removed(x). Between two checks n->e keeps what stood in the
   brackets, because the function in n->a gives something else for a field: the object to which it belongs. */
void check_kind_watch(struct node *n, struct site *s, struct site *kept)
{
    struct type *plain = type_new(T_FN, NULL, &t_none);
    struct type *event;
    struct type *t;
    struct type *inner;
    struct node *result = n->a->b;
    struct node *x;
    kinds_used = 1;
    if (n->e) {
        result->a = n->e;
    }
    n->op = n->op == W_REGION ? W_ACCESS : n->op;
    checking = s;
    region_welcome = n->op == W_ACCESS;
    check(&n->a, NULL);
    region_welcome = 0;
    checking = kept;
    x = n->e = result->a;
    s->test = n->a->fun;
    s->kinds = KINDS(n);
    s->type = t = s->test->result ? real_type(s->test->result) : &t_error;
    inner = t->kind == T_MAYBE ? real_type(t->a) : t;
    if (t->kind == T_ERROR) {
        s->dead = 1;
    } else if (n->op == W_ACCESS && (x->kind == N_INDEX || x->kind == N_MEMBER) && real_type(x->a->type)->kind == T_POINTER) {
        check_region(n, s, x);
        t = s->type;
    } else if (n->op == W_ACCESS) {
        if (x->kind != N_NAME && x->kind != N_MEMBER || x->sym == NULL || x->sym->kind != S_VAR && x->sym->kind != S_FIELD
            || x->kind == N_MEMBER && real_type(x->a->type)->kind != T_OBJECT) {
            error(n->at, "'read', 'write' and 'access' take a variable or a field; for a place there is change, created and erased");
            s->dead = 1;
        } else {
            s->target = origin(x->sym);
            result->a = x->kind == N_MEMBER ? x->a : x;
        }
    } else if (HAS(s->kinds, KIND_ADDED) || HAS(s->kinds, KIND_REMOVED)) {
        if (t->kind != T_LIST && t->kind != T_MAP) {
            error(n->at, "'added' and 'removed' need a list or a map, found %t", t);
            s->dead = 1;
        }
    } else {
        if (HAS(s->kinds, KIND_REF) && inner->kind != T_LIST && inner->kind != T_MAP && inner->kind != T_FN
            && (inner->kind != T_OBJECT || inner->class->kind == C_ROW)) {
            error(n->at, "'ref change' needs an object, a list or a map, found %t; there is change", t);
            s->dead = 1;
        }
        if (t->kind == T_MAYBE) {
            s->kinds += KIND_MAYBE;
        }
        if (HAS(s->kinds, KIND_ERASED)) {
            if (ends_here(x)) {
                s->kinds += KIND_SCOPE;
            } else if (x->kind == N_NAME && t->kind != T_MAYBE) {
                warning(n->at, "%n lives longer than this watch, so its end is never told; put the watch into the block of %n", x->name, x->name);
            } else if (x->kind == N_MEMBER && x->sym && x->sym->kind == S_FIELD && t->kind != T_MAYBE && !s->risky) {
                error(n->at, "a field ends with its object: on erased(o) as %t", x->a->type);
            }
        }
    }
    event = event_of(n->op == W_REGION ? E_REGION : n->op == W_ACCESS ? E_ACCESS : E_STATE, t);
    if (HAS(s->kinds, KIND_ADDED) || HAS(s->kinds, KIND_REMOVED)) {
        event = event_of(E_ITEM, t->kind == T_MAP && !is_a_set(t) ? t->b : t->a);
        event->b = t->kind == T_MAP ? t->a : &t_int;
    } else if (n->op == W_STATE && t->kind == T_MAYBE && !HAS(s->kinds, KIND_REF)) {
        event->a = inner;
        s->kinds += is_boxed(t) ? KIND_UNBOX : 0;
    }
    if (s->dead) {
        event->a = event->b = &t_error;
    }
    plain->list = types_add(NULL, event);
    if (n->name && s->class == NULL) {
        n->sym = new_variable(n, n->name, &t_watch, 1);
    }
    if (n->c) {
        check(&n->c, plain);
    }
    check(&n->b, plain);
}

void check_watch(struct node *n)
{
    struct site *s = site_of(n);
    struct site *kept = checking;
    struct type *plain = type_new(T_FN, NULL, &t_none);
    struct type *t;
    n->value = (int)s;
    s->dead = 0;
    s->risky = 0;
    s->time = clock_now;
    s->kinds = 0;
    if (n->op < 0) {
        check_kind_watch(n, s, kept);
        return;
    }
    if (n->op >= W_EXIT) {
        s->test = NULL;
        check_event_watch(n, s, kept);
        return;
    }
    if (n->e) {
        plain->list = types_add(NULL, event_of(E_DATA, check_data(n, s)));
        checking = s;
        if (n->a) {
            check(&n->a, plain);
        }
        checking = kept;
        s->test = n->a ? n->a->fun : NULL;
        if (n->name && s->class == NULL) {
            n->sym = new_variable(n, n->name, &t_watch, 1);
        }
        check(&n->b, plain);
        if (n->d) {
            check(&n->d, plain);
        }
        return;
    }
    checking = s;
    check(&n->a, NULL);
    checking = kept;
    s->test = n->a->fun;
    t = s->test->result ? real_type(s->test->result) : &t_error;
    if (t->kind == T_RANGE || t->kind == T_NOTHING || t->kind == T_NONE) {
        error(n->at, "this value never changes");
        t = &t_error;
    }
    at_used |= n->op == W_AT;
    if (n->op >= W_EVERY && n->op <= W_TICKS && t->kind != T_ERROR && t->kind != (n->op == W_AT ? T_TEXT : T_INT)) {
        error(n->at, n->op == W_AT ? "'at' needs a time as text: at \"12:30\"" : "a time is a whole number: 500 ms, 2 s, 5 min, 1 h");
    }
    s->type = t;
    if (n->name && s->class == NULL) {
        n->sym = new_variable(n, n->name, &t_watch, 1);
    }
    if (n->b->a) {
        struct type *with = type_new(T_FN, NULL, &t_none);
        with->list = types_add(NULL, type_before(s, t));
        check(&n->b, with);
    } else {
        check(&n->b, plain);
    }
    if (n->c) {
        check(&n->c, plain);
    }
    if (n->d) {
        check(&n->d, plain);
    }
}

/* wait until condition or 5 s; wait 2 s */
void check_wait(struct node *n)
{
    struct site *s;
    struct site *kept = checking;
    if (n->b) {
        check_as(&n->b, &t_int, "a time");
    }
    if (n->op) {
        return;
    }
    s = site_of(n);
    n->value = (int)s;
    s->dead = 0;
    s->risky = 0;
    s->time = clock_now;
    checking = s;
    check(&n->a, NULL);
    checking = kept;
    s->test = n->a->fun;
    s->type = &t_truth;
}

void check_erase(struct node *n)
{
    struct type *t;
    struct site *kept = checking;
    if (n->op == 0) {
        if (here->tree == NULL || here->tree->kind != N_FN || here->tree->high != FN_REACTION) {
            error(n->at, "'erase' alone stands in a reaction and ends its own watch; elsewhere say which one: erase name");
        }
        return;
    }
    if (n->op == 3) {
        return;                        /* all watches of an object */
    }
    if (n->op == 2) {
        struct eraser *e;
        checking = NULL;
        check(&n->a, NULL);
        checking = kept;
        for (e = erasers; e; e = e->next) {
            if (e->node == n) {
                return;
            }
        }
        e = get(sizeof(struct eraser));
        e->node = n;
        e->next = erasers;
        erasers = e;
        return;
    }
    t = check_plain(&n->a);
    if (t->kind == T_MAYBE && real_type(t->a)->kind == T_WATCH) {
        error(n->at, "this may be nothing; ask 'is not nothing' first");
    } else if (t->kind != T_WATCH && t->kind != T_ERROR) {
        error(n->at, "'erase' ends a watch, and this is %t; a watch gets a name with 'as': on change(x) as w", t);
    }
}

/* --- who depends on what --- */

static struct sites *with_site(struct sites *list, struct site *site)
{
    struct sites *l;
    for (l = list; l; l = l->next) {
        if (l->site == site) {
            return list;
        }
    }
    l = get(sizeof(struct sites));
    l->site = site;
    l->next = list;
    return l;
}

static struct content *content_of(struct type *t, int make)
{
    struct content *c;
    t = real_type(t);
    for (c = contents; c; c = c->next) {
        if (c->type->kind == t->kind && same(c->type, t)) {
            return c;
        }
    }
    if (make) {
        c = get(sizeof(struct content));
        c->type = t;
        c->next = contents;
        contents = c;
    }
    return c;
}

struct sites *with_sites(struct sites *list, struct sites *more)
{
    for (; more; more = more->next) {
        list = with_site(list, more->site);
    }
    return list;
}

struct sites *sites_of_pointers(void)
{
    struct sites *l = NULL;
    for (struct content *c = contents; c; c = c->next) {
        if (c->type->kind == T_POINTER) {
            l = with_sites(l, c->sites);
        }
    }
    return l;
}

struct sites **place_of_sites(struct type *t)
{
    return &content_of(t, 1)->sites;
}

struct sites *sites_of_type(struct type *t)
{
    struct content *c = content_of(t, 0);
    return c ? c->sites : NULL;
}

/* All lists and maps that can be in a value of this type. What is in objects is told by their fields. */
static void depends_on_type(struct site *site, struct type *t)
{
    t = real_type(t);
    if (t->kind == T_POINTER) {
        struct content *c = content_of(t, 1);
        int known = c->sites && c->sites->site == site;
        c->sites = with_site(c->sites, site);
        if (!known) {
            depends_on_type(site, t->a);
        }
    } else if (t->kind == T_LIST || t->kind == T_MAP) {
        struct content *c = content_of(t, 1);
        c->sites = with_site(c->sites, site);
        depends_on_type(site, t->a);
        if (t->kind == T_MAP) {
            depends_on_type(site, t->b);
        }
    } else if (t->kind == T_MAYBE) {
        depends_on_type(site, t->a);
    } else if (t->kind == T_TUPLE) {
        for (struct types *l = t->list; l; l = l->next) {
            depends_on_type(site, l->type);
        }
    }
}

static int round;                      /* functions that were looked at in this one have it in seen */

static void needs_value(struct fun *f, struct sym *s)
{
    struct laters *l;
    for (l = f->laters; l; l = l->next) {
        if (l->sym == s) {
            return;
        }
    }
    l = get(sizeof(struct laters));
    l->sym = s;
    l->next = f->laters;
    f->laters = l;
    s->later = 1;
}

/* f: what is looked at; top: the function of the watch itself; depends: it is the one that gives the value. */
static void follow(struct site *site, struct fun *f, struct fun *top, int depends)
{
    if (f == NULL || f->seen == round) {
        return;
    }
    look_at_stack();
    f->seen = round;
    for (struct capture *c = f->captures; c && depends; c = c->next) {
        struct sym *s = origin(c->outer);
        if (is_live(s)) {
            follow(site, s->tree->a->fun, top, depends);
        } else {
            if (!s->constant) {
                s->sites = with_site(s->sites, site);
            }
            depends_on_type(site, s->type);
        }
    }
    for (struct use *u = f->uses; u; u = u->next) {
        struct sym *s = u->sym;
        if (u->system) {
            if (depends) {
                add_system(site, u->system);
            }
            continue;
        }
        if (u->fun) {
            struct sym *m = u->fun->sym;
            follow(site, u->fun, top, depends);
            if (m && (m->kind == S_METHOD || m->kind == S_PROP)) {
                /* A child, or a class with this role, may have its own. */
                for (struct class *c = classes; c; c = c->next) {
                    struct sym *own = c->kind == C_ROW ? NULL : own_member(c, m->name);
                    if (own && own != m && is_child(c, m->class) && own->instances) {
                        follow(site, own->instances, top, depends);
                    }
                }
            }
            continue;
        }
        if (s->kind == S_VAR && site->outer->kind == F_PROGRAM && s->time > site->time) {
            needs_value(top, s);
            if (depends) {
                s->sites = with_site(s->sites, site);
            }
        }
        if (s->kind == S_VAR && is_live(s)) {
            follow(site, s->tree->a->fun, top, depends);
        } else if (depends) {
            if (!s->constant || s->kind == S_FIELD) {
                s->sites = with_site(s->sites, site);
            }
            depends_on_type(site, s->type);
        }
    }
}

static void plan_site(struct site *s)
{
    struct node *n = s->node;
    if (s->dead) {
        return;
    }
    round++;
    s->poll = 0;
    s->wakes = 0;
    if (n->op == W_ACCESS) {
        follow(s, s->test, s->test, 0);
        if (HAS(s->kinds, KIND_READ)) {
            s->target->reads = with_site(s->target->reads, s);
        }
        for (struct node *f = n->b; f; f = f == n->b ? n->c : NULL) {
            round++;
            follow(s, f->fun, f->fun, 0);
        }
        return;
    }
    follow(s, s->test, s->test, n->kind == N_WAIT || n->op < 0 || n->op < W_EVERY && !n->e);
    if (n->kind == N_WAIT) {
        system_used = 1;
        return;
    }
    if (n->op == W_REGION) {
        s->poll = 20;                      /* the chip keeps the first one; and we look behind each statement that could have done it */
    }
    if (n->op == W_STATE && (s->poll || s->wakes)) {
        s->kinds |= KIND_POLLED;
    }
    if (n->op == W_INPUT) {
        for (struct node *d = n->e; d; d = d->next) {
            if (d->op == 'f') {
                s->poll = 500;
            }
        }
    }
    if (n->op >= W_EVERY && n->op <= W_TICKS) {
        system_used = 1;
    }
    if (n->high && s->poll == 0 && s->wakes == 0) {
        error(n->at, "'every' says how often to look at something of the system, and there is nothing of it in this watch");
    } else if (n->high) {
        s->poll = n->high;
    }
    round++;
    follow(s, n->b->fun, n->b->fun, 0);
    if (n->c) {
        round++;
        follow(s, n->c->fun, n->c->fun, 0);
    }
    if (n->d) {
        round++;
        follow(s, n->d->fun, n->d->fun, 0);
    }
}

/* Is it the same place in the program? Both were checked, perhaps in different functions. */
static int same_tree(struct node *a, struct node *b)
{
    for (;;) {
        while (a && a->kind == N_CONVERT) {
            a = a->a;
        }
        while (b && b->kind == N_CONVERT) {
            b = b->a;
        }
        if (a == NULL || b == NULL) {
            return a == b;
        }
        if (a->kind != b->kind || a->op != b->op || a->name != b->name || a->high != b->high
            || a->kind != N_CALL && a->value != b->value) {
            return 0;
        }
        if (a->kind == N_NAME && a->sym && b->sym && a->sym->kind == S_VAR && origin(a->sym) != origin(b->sym)) {
            return 0;
        }
        if (a->kind == N_STRING && (a->value != b->value || memcmp(a->text, b->text, a->value))) {
            return 0;
        }
        if (!same_tree(a->a, b->a) || !same_tree(a->b, b->b) || !same_tree(a->c, b->c)) {
            return 0;
        }
        a = a->next;
        b = b->next;
    }
}

static int erases(struct node *n, struct site *s)
{
    return !s->dead && s->node->kind == N_ON && s->node->op == W_CHANGE && !s->node->e && s->node->a && same_tree(n->a->b->a, s->node->a->b->a);
}

/* Does f, or what it calls, call `to`? */
static int comes_back(struct fun *f, struct fun *to)
{
    look_at_stack();
    f->seen = round;
    for (struct use *u = f->uses; u; u = u->next) {
        if (u->fun && (u->fun == to || u->fun->seen != round && comes_back(u->fun, to))) {
            return 1;
        }
    }
    return 0;
}

void plan_watches(void)
{
    for (struct site *s = all_sites; s; s = s->next) {
        plan_site(s);
    }
    plan_data();
    join_pointed();
    if (system_used) {
        for (struct fun *f = funs; f; f = f->next) {
            round++;
            f->recursive = f->kind != F_PROGRAM && comes_back(f, f);
        }
    }
    for (struct eraser *e = erasers; e; e = e->next) {
        struct site *s = all_sites;
        while (s && !erases(e->node, s)) {
            s = s->next;
        }
        if (s == NULL) {
            warning(e->node->at, "there is no 'on change' for this; it erases nothing");
        }
    }
}

/* A function was checked again for other types: its variables are new ones. */
void plan_again(struct fun *f)
{
    for (struct site *s = all_sites; s; s = s->next) {
        if (s->outer == f) {
            plan_site(s);
        }
    }
    join_pointed();
}

/* --- as C --- */

struct sites *sites_of_target(struct node *n)
{
    if ((n->kind == N_MEMBER || n->kind == N_INDEX) && real_type(n->a->type)->kind == T_POINTER) {
        return sites_of_type(n->a->type);
    }
    if (n->kind == N_MEMBER) {
        return n->a->type->kind == T_PACKED ? sites_of_target(n->a) : n->sym ? n->sym->sites : NULL;
    }
    if (n->kind == N_INDEX) {
        return is_whole(n->a->type) ? sites_of_target(n->a) : sites_of_type(n->a->type);
    }
    return n->kind == N_NAME && n->sym ? origin(n->sym)->sites : NULL;
}

void put_touches(struct sites *l)
{
    for (; l; l = l->next) {
        out("x%d[0] = ", l->site->number);
    }
    out("%d", line_now ? line_now : -1);
}

void put_there(struct sym *s)
{
    out("%n_there", s);
}

static void put_reaction(struct node *n)
{
    if (n) {
        out(", %v", n);
    } else {
        out(", 0");
    }
}

/* scope: the temporary that holds the watches of the block, 0 outside of all blocks. */
void put_watch(struct node *n, int scope)
{
    struct site *s = (struct site *)n->value;
    int x = temporary();
    struct node *of = n->a;
    if (is_data(s) && s->type->kind == T_OBJECT && s->type->class->kind != C_ROLE) {
        want_class(s->type->class);
    }
    if (s->dead) {
        put_line("t%d = %r(0);", x, "t_watch_new");
    } else {
        put_line("t%d = %r((int)x%d);", x, "t_watch_new", s->number);
    }
    if (n->name && s->class) {
        put_line("((struct c_%c *)self_)->%c_ = t%d;", s->class->name, n->name, x);
    } else if (n->name) {
        if (n->sym->fun) {
            local(n->sym);
        }
        put_line("%a = t%d;", n->sym, x);
    }
    if (s->dead) {
        return;
    }
    if (n->op == W_ACCESS && n->e->kind == N_NAME) {        /* which of the variables with this name: its block */
        struct node *box = n->a->b->a;
        box->op = K_WATCH_BOX;
        if (!s->target->boxed) {
            of = NULL;
        }
    }
    begin_line();
    out("%r(t%d, ", "t_watch_start", x);
    if (s->class) {
        out("(int)&((struct c_%c *)self_)->%c_", s->class->name, watches_field(s->class));
    } else if (scope) {
        out("(int)&t%d", scope);
    } else {
        want_data("t_top");
        out("(int)t_top");
    }
    put_reaction(of);
    put_reaction(n->b);
    put_reaction(n->d);
    put_reaction(n->c);
    out(");\n");
}

void put_wait(struct node *n, int chain)
{
    struct site *s = (struct site *)n->value;
    int x;
    if (n->op) {
        out("%r(%v)", "t_sleep", n->b);
        return;
    }
    if (s->dead) {
        out("-1");
        return;
    }
    x = temporary();
    out("(t%d = 0, t%d = %r((int)x%d), %r(t%d, (int)&t%d, %v, ", chain, x, "t_watch_new", s->number, "t_wait_until", x, chain, n->a);
    if (n->b) {
        out("%v))", n->b);
    } else {
        out("-1))");
    }
}

void put_erase(struct node *n)
{
    if (n->op == 0) {
        put_line("%r();", "t_erase_this");
        return;
    }
    if (n->op == 3) {
        char name[180];
        sprintf(name, "watches__%s", n->name->text);
        put_line("%r((int)&((struct c_%c *)self_)->%c_);", "t_leave", n->name, name_of(name));
        return;
    }
    if (n->op == 1) {
        put_line("%r(%v);", "t_erase", n->a);
        return;
    }
    for (struct site *s = all_sites; s; s = s->next) {
        if (erases(n, s)) {
            int count = 0;
            for (struct capture *c = n->a->fun->captures; c; c = c->next) {
                count++;
            }
            put_line("%r((int)x%d, %v, %d);", "t_erase_all", s->number, n->a, count);
        }
    }
}

/* A value that was named above its declaration may not be there yet. */
void put_first_lines(struct fun *f)
{
    for (struct laters *l = f->laters; l; l = l->next) {
        struct sym *s = l->sym;
        begin_line();
        out("if (!");
        put_there(s);
        if (f->tree->high == FN_TEST) {
            out(") return %r(%d);\n", "t_absent", f->result && real_type(f->result)->kind == T_MAYBE ? nothing_of(f->result) : 0);
        } else {
            out(") %r((int)\"%s\", %d, %d);\n", "t_too_early", s->name->text, LINE_OF(s->at), f->tree->at);
        }
    }
}

struct name *watches_field(struct class *c)
{
    char name[180];
    sprintf(name, "watches__%s", c->name->text);
    return name_of(name);
}

/* Calls the functions with the watches of a class, those of its parents first. */
void put_watched_class(struct class *c, const char *object, int in_expression)
{
    char name[180];
    struct sym *s;
    if (c->kind != C_CLASS) {
        return;
    }
    if (c->parent) {
        put_watched_class(c->parent, object, in_expression);
    }
    sprintf(name, "on__%s", c->name->text);
    s = own_member(c, name_of(name));
    if (s == NULL) {
        return;
    }
    if (in_expression) {               /* a copy: the watches of the first one are not its own */
        out(", ((struct c_%c *)%s)->%c_ = 0, %f(%s)", c->name, object, watches_field(c), s->instances, object);
    } else {
        out("    %f(%s);\n", s->instances, object);
    }
}

void note_watches(struct class *c, int at)
{
    for (; c; c = c->parent) {
        char name[180];
        struct sym *s;
        sprintf(name, "on__%s", c->name->text);
        s = c->kind == C_CLASS ? own_member(c, name_of(name)) : NULL;
        if (s) {
            method_fun(s, at);
        }
    }
}

/* The tables of the library, when all functions are written. */
void put_sites(void)
{
    struct buffer *kept = to;
    if (all_sites == NULL) {
        return;
    }
    for (struct site *s = all_sites; s; s = s->next) {
        struct buffer row = { NULL, 0, 0 };
        struct type *before = type_before(s, s->type);
        if (s->dead) {
            continue;
        }
        if (is_data(s)) {
            put_names(s);
        } else if (s->node->kind == N_ON && s->node->op > 0 && s->node->e) {
            put_devices(s);
        }
        to = &row;                     /* the type may write something of its own first */
        out("static int x%d[] = { 0, 0, 0, 0, %d, %d, %t, %d, %d, %d, %d, %d, 0, (int)", s->number, s->node->kind == N_WAIT ? W_ONCE : is_data(s) ? 7 + s->node->op : s->node->op == W_REGION ? -3 : s->node->op == W_ACCESS ? -1 : s->node->op == W_STATE ? -2 : s->node->op, s->node->at, s->type,
            before->kind == T_MAYBE ? nothing_of(before) : 0, before != s->type && is_boxed(before), s->risky, s->poll, s->wakes);
        put_quoted(s->node->text ? s->node->text : "wait until", s->node->text ? strlen(s->node->text) : 10);
        out(is_data(s) || s->node->kind == N_ON && s->node->op > 0 && s->node->e ? ", (int)x%d_names" : ", 0", s->number);
        out(", %d, 0, %d };\n", s->node->kind == N_ON && s->node->effect, s->kinds);
        to = kept;
        put_buffer(&row);
        dos_free(row.at);
    }
    out("static int x0[] = { ");
    for (struct site *s = all_sites; s; s = s->next) {
        if (!s->dead) {
            out("(int)x%d, ", s->number);
        }
    }
    out("0 };\n");
}
