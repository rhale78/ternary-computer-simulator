/* work.c - statements as C. */
#include "tct.h"

#define MOST_TRIES 80                      /* in one function with yield */

/* The `try` that are open where something is written. Who leaves them early has to say so to the library. */
struct open_try {
    struct open_try *around;
    struct node *always;
    int loops;
    int number;
};
static struct open_try *tries;
static int loops;

/* A function with yield becomes one that runs from one yield to the next. All its variables stand in a block of the collector,
   struct s<number>, and `here` is its address. `state` is the number of the yield where it rests, 0 before the start and -1
   while it runs. To go on it jumps behind that yield. When that stands in a `try`, it goes through the setjmp of each one again,
   from the outside in: the jmp_buf of the last time belongs to a call that is over. So there is a table for the function, by0,
   and one for each of these `try`, by<number>. */
struct way {
    struct way *next;
    int from;                              /* the table: 0, or number of a `try` */
    int state;
    int to;                                /* the next `try` inside, or 0: behind the yield */
};
static struct way *ways;
static int series;                         /* one is being written; its yields are counted */
static int states;
static int series_tries[MOST_TRIES + 1];
static int series_try_count;

void series_begins(void)
{
    series = 1;
    states = 0;
    ways = NULL;
    series_try_count = 0;
}

int series_try(int which)
{
    return which < series_try_count ? series_tries[which] : 0;
}

static void put_table(int from)
{
    int some = 0;
    for (struct way *w = ways; w; w = w->next) {
        if (w->from == from) {
            if (!some) {
                put_line("by%d:", from);
                put_line("switch (here->state) {");
                some = 1;
            }
            put_line(w->to ? "case %d: goto in%d;" : "case %d: goto r%d;", w->state, w->to ? w->to : w->state);
        }
    }
    if (some) {
        put_line("}");
    }
}

void series_ends(void)
{
    put_table(0);
    for (int i = 0; i < series_try_count; i++) {
        put_table(series_tries[i]);
    }
    put_line("return 0;");
    series = 0;
}

/* Up to the { behind the setjmp of a `try`. body: what is tried. */
static void begin_try(int number, const char *how, struct node *body)
{
    if (!series) {
        put_line("if (%r(%r((int)y%d)) == 0) {", "setjmp", how, number);
        return;
    }
    if (!contains(body, N_YIELD)) {
        put_line("if (%r(%r((int)y%d)) == 0) {", "setjmp", how, number);
        return;
    }
    put_line("in%d:", number);
    put_line("if (%r(here->state > 0 ? %r((int)y%d) : %r((int)y%d)) == 0) {", "setjmp", "t_try_back", number, how, number);
    put_line("if (here->state > 0) goto by%d;", number);
}

/* Room for its struct t_try. */
static void put_try_room(int number, int at)
{
    if (!series) {
        put_line("int y%d[12];", number);
    } else if (series_try_count == MOST_TRIES) {
        error(at, "there are too many 'try', 'defer', watches and loops over a series in one function with 'yield'");
    } else {
        series_tries[series_try_count++] = number;
    }
}

static void put_statement(struct node *n);

/* What the reactions may have to run for, behind a statement. A watch that does not live at the moment costs one look. */
#define MOST_TOUCHED 8
struct touched {
    int always;
    int count;
    struct site *sites[MOST_TOUCHED];
};
static struct touched touched;
static struct touched *owed;           /* of the statement around: what its condition has read */
int line_now;
static int scope;                      /* the temporary that holds the watches of the present block, 0 for the program */

void touch(void)
{
    touched.always = 1;
}

static void add_touched(struct touched *t, struct site *s)
{
    for (int i = 0; i < t->count; i++) {
        if (t->sites[i] == s) {
            return;
        }
    }
    if (t->count == MOST_TOUCHED) {
        t->always = 1;
    } else {
        t->sites[t->count++] = s;
    }
}

void touch_site(struct site *s)
{
    add_touched(&touched, s);
}

static void add_all(struct touched *to, struct touched *from)
{
    to->always |= from->always;
    for (int i = 0; i < from->count; i++) {
        add_touched(to, from->sites[i]);
    }
}

static int is_touched(struct touched *t)
{
    return t->always || t->count;
}

static void put_react(struct touched *t)
{
    if (t->always) {
        put_line("%r();", "t_react");
    } else if (t->count) {
        begin_line();
        for (int i = 0; i < t->count; i++) {
            out(i ? " || x%d[1]" : "if (x%d[1]", t->sites[i]->number);
        }
        out(") %r();\n", "t_react");
    }
    memset(t, 0, sizeof(struct touched));
}

/* told: more is to come, so the reactions wait until the end of the statement. */
static void tell(struct sites *l, int told)
{
    if (l) {
        begin_line();
        for (struct sites *one = l; one; one = one->next) {
            out(one == l ? "if (x%d[1]" : " || x%d[1]", one->site->number);
        }
        if (is_touched(&touched) || told) {
            out(") ");
            put_touches(l);
            out(";\n");
            for (; l; l = l->next) {
                touch_site(l->site);
            }
        } else {
            out(") { ");
            put_touches(l);
            out("; %r(); }\n", "t_react");
        }
    }
}

void put_block(struct node *n)
{
    int mark = debug_mark();
    margin++;
    for (; n; n = n->next) {
        put_statement(n);
    }
    margin--;
    debug_close(mark);
}

static void inner_block(struct node *n)
{
    put_block(n);
}

/* --- leaving --- */

/* Closes every `try` inside of these loops, or all of them, and does what their `always` says. */
static void leave_tries(int down_to)
{
    struct open_try *kept = tries;
    while (tries && tries->loops >= down_to) {
        struct open_try *t = tries;
        put_line("%r();", "t_done");
        tries = t->around;
        if (t->always) {
            margin--;
            put_block(t->always);
            margin++;
        }
    }
    tries = kept;
}

static void put_try_body(struct node *body, struct node *always, int number)
{
    struct open_try mine;
    mine.number = number;
    mine.around = tries;
    mine.always = always;
    mine.loops = loops;
    tries = &mine;
    put_block(body);
    tries = mine.around;
    margin++;
    put_line("%r();", "t_done");
    margin--;
}

static void put_catch(struct node *n)
{
    int number = data_number();
    put_line("{");
    margin++;
    put_try_room(number, n->at);
    begin_try(number, "t_try", n->a);
    put_try_body(n->a, NULL, number);
    put_line("} else {");
    if (n->e->name) {
        margin++;
        local(n->e->sym);
        if (n->e->sym->boxed) {
            put_line("%n = %r(1, 1, 0);", n->e->sym, "t_tuple");
        }
        put_line("%a = %r();", n->e->sym, "t_error");
        margin--;
    }
    put_block(n->b);
    put_line("}");
    margin--;
    put_line("}");
}

/* Ends the `try` that were opened since. */
static void leave_until(struct open_try *stop)
{
    struct open_try *kept = tries;
    while (tries != stop) {
        struct open_try *t = tries;
        put_line("%r();", "t_done");
        tries = t->around;
        if (t->always) {
            margin--;
            put_block(t->always);
            margin++;
        }
    }
    tries = kept;
}

static struct open_try *retry_tries;       /* those around the reaction of `on error` that is written now, */
static int retry_to;                       /* and the label in front of its block */

/* on error(e) */
static void put_handlers(struct node *n)
{
    struct open_try mine;
    struct open_try *kept_tries = retry_tries;
    int kept_to = retry_to;
    int number = data_number();
    int event = 0;
    put_line("{");
    margin++;
    put_try_room(number, n->at);
    put_line("again%d:", number);
    put_line("%r();", "t_error_ready");
    begin_try(number, "t_try_error", n->a);
    mine.number = number;
    mine.around = tries;
    mine.always = NULL;
    mine.loops = loops;
    tries = &mine;
    put_block(n->a);
    margin++;
    if (n->value) {
        put_end_of_program();
    }
    tries = mine.around;
    put_line("%r();", "t_done");
    margin--;
    put_line("} else {");
    margin++;
    event = temporary();
    put_line("t%d = %r();", event, "t_error_event");
    retry_tries = tries;
    retry_to = number;
    for (struct node *arm = n->b; arm; arm = arm->next) {
        if (arm->e) {
            local(arm->e->sym);
            if (arm->e->sym->boxed) {
                put_line("%n = %r(1, 1, 0);", arm->e->sym, "t_tuple");
            }
            put_line("%a = t%d;", arm->e->sym, event);
        }
        if (arm->a) {
            put_line("if (%y) {", arm->a);
        } else {
            put_line("{");
        }
        put_block(arm->b);
        margin++;
        if (n->value) {
            put_line("%r();", "t_stop_failed");
        } else {
            put_line("goto done%d;", number);
        }
        margin--;
        put_line("}");
    }
    put_line("%r();", "t_pass_on");
    margin--;
    put_line("}");
    put_line("done%d:;", number);
    margin--;
    put_line("}");
    retry_tries = kept_tries;
    retry_to = kept_to;
}

static void put_try(struct node *n)
{
    int number;
    int around = scope;
    if (n->op == 2) {
        put_handlers(n);
        return;
    }
    if (n->c == NULL) {
        put_catch(n);
        return;
    }
    /* What `always` says is written twice: for the good way, and for a failure that goes on afterwards. */
    number = data_number();
    if (n->c->kind == N_LEAVE) {
        scope = temporary();
        n->c->value = scope;
        put_line("t%d = 0;", scope);
    }
    put_line("{");
    margin++;
    put_try_room(number, n->at);
    if (n->b) {
        struct node inner = *n;
        inner.c = NULL;
        inner.next = NULL;
        begin_try(number, "t_try_always", &inner);
        put_try_body(&inner, n->c, number);
    } else {
        begin_try(number, "t_try_always", n->a);
        put_try_body(n->a, n->c, number);
    }
    put_block(n->c);
    put_line("} else {");
    put_block(n->c);
    margin++;
    put_line("%r();", "t_again");
    margin--;
    put_line("}");
    margin--;
    put_line("}");
    scope = around;
}

/* --- loops --- */

/* Gives the names behind `for` their values from temporary `item`; source is the map. */
static void bind_names(struct node *n, int item, int source)
{
    struct type *t = real_type(n->b->type);
    struct node *name = n->e;
    int i = 0;
    for (struct node *x = name; x; x = x->next) {
        local(x->sym);
    }
    if (t->kind == T_MAP) {
        put_line("%n = %r(t%d, t%d);", name->sym, "t_map_key", source, item);
        if (name->next) {
            put_line("%n = %r(t%d, t%d);", name->next->sym, "t_map_value", source, item);
        }
        return;
    }
    if (name->next == NULL) {
        put_line("%n = t%d;", name->sym, item);
        return;
    }
    for (struct node *x = name; x; x = x->next) {
        put_line("%n = ((int *)t%d)[%d];", x->sym, item, i++);
    }
}

/* How a loop goes on: its last line. x NULL: with nothing but }. */
struct tail {
    struct sym *x;
    int limit;
    int by;                                /* 0: it stands in the temporary step */
    int step;
    int from;                              /* a loop over a series: the temporary that holds it, or 0 */
    struct open_try open;
    struct node over;
};

/* The series is over when the loop is, on every way: a `try` stands around the loop. */
static int series_head(struct node *n, struct tail *tail)
{
    int item = temporary();
    int number = data_number();
    tail->from = temporary();
    memset(&tail->over, 0, sizeof(struct node));
    tail->over.kind = N_OVER;
    tail->over.value = tail->from;
    put_line("t%d = %v;", tail->from, n->b);
    put_line("{");
    margin++;
    put_try_room(number, n->at);
    begin_try(number, "t_try_always", n->a);
    tail->open.around = tries;
    tail->open.always = &tail->over;
    tail->open.loops = loops;
    tail->open.number = number;
    tries = &tail->open;
    margin++;
    put_line("while ((**(int (**)())t%d)(t%d)) {", tail->from, tail->from);
    put_line("    t%d = ((int *)t%d)[1];", item, tail->from);
    return item;
}

static void series_tail(struct tail *t)
{
    put_line("}");
    tries = t->open.around;
    put_line("%r();", "t_done");
    put_line("%r(t%d);", "t_over", t->from);
    margin--;
    put_line("} else {");
    put_line("    %r(t%d);", "t_over", t->from);
    put_line("    %r();", "t_again");
    put_line("}");
    margin--;
    put_line("}");
}

static void loop_tail(struct tail *t)
{
    if (t->from) {
        series_tail(t);
    } else if (t->x == NULL) {
        put_line("}");
    } else if (t->by == 1) {
        put_line("} while (%n++ < t%d);", t->x, t->limit);
    } else if (t->by) {
        put_line("} while (%n %s t%d && (%n += %d, 1));", t->x, t->by > 0 ? "<" : ">", t->limit, t->x, t->by);
    } else {
        put_line("} while ((t%d > 0 ? %n < t%d : %n > t%d) && (%n += t%d, 1));", t->step, t->x, t->limit, t->x, t->limit, t->x, t->step);
    }
}

/* x += by after the last round cannot leave the word: the end is a number that is far enough from its own end. */
static int ends_early(struct node *end, int by)
{
    return end->kind == N_INT && (by > 0 ? end->value <= 193710244 - by : end->value >= -193710244 - by);
}

/* The head of a loop, up to and with the {. Returns the temporary in which the item stands, 0 when it is the variable. */
static int loop_head(struct node *n, int *source, struct tail *tail)
{
    struct type *t = real_type(n->b->type);
    struct sym *x = n->e->sym;
    int item;
    int from;
    *source = 0;
    tail->x = NULL;
    tail->from = 0;
    if (t->kind == T_SERIES) {
        return series_head(n, tail);
    }
    if (t->kind == T_RANGE) {
        struct node *r = n->b;
        struct node *by = r->c;
        int end = temporary();
        local(x);
        if ((by == NULL || by->kind == N_INT) && ends_early(r->b, by ? by->value : 1)) {
            int step = by ? by->value : 1;
            put_line("for (%n = %v, t%d = %v; %n %s t%d; %n += %d) {", x, r->a, end, r->b, x, step > 0 ? "<=" : ">=", end, x, step);
            return 0;
        }
        /* The end may be the largest int, and x would start again at the smallest: so it is asked before x moves on. */
        tail->x = x;
        tail->limit = end;
        tail->by = by == NULL ? 1 : by->kind == N_INT ? by->value : 0;
        if (tail->by == 1) {
            put_line("if (%n = %v, t%d = %v, %n <= t%d) do {", x, r->a, end, r->b, x, end);
        } else if (tail->by) {
            tail->limit = temporary();
            put_line("if (%n = %v, t%d = %v, t%d = %r(t%d, %d), %n %s t%d) do {", x, r->a, end, r->b, tail->limit, "t_last", end, tail->by,
                 x, tail->by > 0 ? "<=" : ">=", end);
        } else {
            tail->step = temporary();
            tail->limit = temporary();
            put_line("if (%n = %v, t%d = %v, t%d = %r(%v, %d), t%d = %r(t%d, t%d), t%d > 0 ? %n <= t%d : %n >= t%d) do {", x, r->a, end, r->b,
                 tail->step, "t_step", by, by->at, tail->limit, "t_last", end, tail->step, tail->step, x, end, x, end);
        }
        return 0;
    }
    from = temporary();
    item = temporary();
    *source = from;
    if (t->kind == T_MAP) {
        put_line("for (t%d = %v, t%d = 0; (t%d = %r(t%d, t%d)) != 0;) {", from, n->b, item, item, "t_map_next", from, item);
        return item;
    } else {
        int place = temporary();
        put_line("for (t%d = %v, t%d = 0; t%d < *(int *)t%d; t%d++) {", from, n->b, place, place, from, place);
        margin++;
        if (t->kind == T_TEXT) {
            put_line("t%d = %r(t%d, t%d, 0);", item, "t_letter", from, place);
        } else {
            put_line("t%d = ((int **)t%d)[2][t%d];", item, from, place);
        }
        margin--;
    }
    return item;
}

void put_loop(struct node *n, void (*inside)(struct node *n))
{
    int source;
    struct tail tail;
    int item = loop_head(n, &source, &tail);
    margin++;
    if (item) {
        bind_names(n, item, source);
    }
    if (system_used) {
        put_line("if (*t_flag) %r();", "t_point");
    }
    loops++;
    if (n->c) {
        put_line("if (%y) {", n->c);
        margin++;
        (*inside)(n);
        margin--;
        put_line("}");
    } else {
        (*inside)(n);
    }
    loops--;
    margin--;
    loop_tail(&tail);
}

static void loop_body(struct node *n)
{
    margin--;
    put_block(n->a);
    margin++;
}

static int sorted_items;
static int sorted_keys;

static void collect(struct node *n)
{
    struct node item;
    memset(&item, 0, sizeof(item));
    put_line("%r(t%d, t%d, %d);", "t_add", sorted_items, sorted_items + 2, n->at);
    put_line("%r(t%d, %v, %d);", "t_add", sorted_keys, n->d, n->at);
}

/* for x in list sort by key: first all items and their keys, then the loop over what was sorted. */
static void put_sorted(struct node *n)
{
    int items = temporary();
    int keys = temporary();
    int copy = temporary();
    int place = temporary();
    int source;
    int item;
    struct tail tail;
    put_line("t%d = %r(0, 1, %d);", items, "t_list_new", n->at);
    put_line("t%d = %r(0, %d, %d);", keys, "t_list_new", scans(n->d->type), n->at);
    item = loop_head(n, &source, &tail);
    margin++;
    if (item) {
        bind_names(n, item, source);
        put_line("t%d = t%d;", copy, item);
    } else {
        put_line("t%d = %n;", copy, n->e->sym);
    }
    sorted_items = items;
    sorted_keys = keys;
    if (n->c) {
        put_line("if (%y) {", n->c);
        margin++;
        collect(n);
        margin--;
        put_line("}");
    } else {
        collect(n);
    }
    margin--;
    loop_tail(&tail);
    put_line("%r(t%d, t%d, %t, %d);", "t_sort_by", items, keys, n->d->type, n->op);
    put_line("for (t%d = 0; t%d < *(int *)t%d; t%d++) {", place, place, items, place);
    margin++;
    put_line("t%d = ((int **)t%d)[2][t%d];", copy, items, place);
    if (item) {
        bind_names(n, copy, source);
    } else {
        put_line("%n = t%d;", n->e->sym, copy);
    }
    if (system_used) {
        put_line("if (*t_flag) %r();", "t_point");
    }
    margin--;
    loops++;
    put_block(n->a);
    loops--;
    put_line("}");
}

/* --- match --- */

/* Which way does this arm take? 1 -, 3 0, 9 +, added up; -1 when it asks for something else. */
static int ways_of(struct node *arm, struct type *t)
{
    int ways = 0;
    if (arm->c || arm->a == NULL) {
        return -1;
    }
    for (struct node *p = arm->a; p; p = p->next) {
        if (p->kind == N_ELSE) {
            return 0t111;
        }
        if (p->kind != N_SIGN && p->kind != N_TRUTH && (p->kind != N_INT || p->value && t->kind != T_TRIT)) {
            return -1;
        }
        if (p->value > 1 || p->value < -1) {
            return -1;
        }
        ways |= p->value < 0 ? 0t1 : p->value ? 0t100 : 0t10;
    }
    return ways;
}

/* Arms for -, 0 and + become one BR3. */
static int put_branch(struct node *n)
{
    static const char *const labels[] = { "neg", "zero", "pos" };
    struct type *t = real_type(n->a->type);
    struct node *arms[3];
    int used = 0;
    if (!is_whole(t) && t->kind != T_TRUTH) {
        return 0;
    }
    for (int way = 0; way < 3; way++) {
        arms[way] = NULL;
        for (struct node *arm = n->b; arm && arms[way] == NULL; arm = arm->next) {
            int ways = ways_of(arm, t);
            if (ways < 0) {
                return 0;
            }
            if (__trit(ways, way)) {
                arms[way] = arm;
            }
        }
        used += arms[way] != NULL;
    }
    if (used < 2 || arms[0] == arms[1] && arms[0] || arms[1] == arms[2] && arms[1] || arms[0] == arms[2] && arms[0]) {
        return 0;                          /* two compares do it as well, and nothing is written twice */
    }
    put_line("branch (%v) {", n->a);
    for (int way = 0; way < 3; way++) {
        if (arms[way]) {
            put_line("%s:", labels[way]);
            inner_block(arms[way]->b);
            margin++;
            put_line(";");
            margin--;
        }
    }
    put_line("}");
    return 1;
}

static void put_match(struct node *n)
{
    int subject;
    const char *before = "if (";
    if (put_branch(n)) {
        return;
    }
    subject = temporary();
    put_line("t%d = %v;", subject, n->a);
    for (struct node *arm = n->b; arm; arm = arm->next) {
        begin_line();
        out("%s", before);
        put_arm(arm, n->a->type, subject);
        out(") {\n");
        inner_block(arm->b);
        before = "} else if (";
    }
    put_line("}");
}

/* --- if --- */

static void put_if(struct node *n)
{
    const char *before = "if (";
    int first = 0;
    int last = 0;
    if (n->c && n->a->next == NULL) {
        put_line("branch (%v) {", n->a->a);
        put_line("pos:");
        inner_block(n->a->b);
        put_line("    ;");
        put_line("zero:");
        inner_block(n->c);
        put_line("    ;");
        if (n->d) {
            put_line("neg:");
            inner_block(n->d);
            put_line("    ;");
        }
        put_line("}");
        return;
    }
    for (struct node *arm = n->a; arm; arm = arm->next) {
        begin_line();
        if (n->c) {
            last = temporary();
            first = first ? first : last;
            out("%s(t%d = %v) > 0) {\n", before, last, arm->a);
        } else {
            out("%s%y) {\n", before, arm->a);
        }
        inner_block(arm->b);
        before = "} else if (";
    }
    if (n->c) {
        /* None was yes. The largest of them is 0 when one was maybe. */
        begin_line();
        out("} else if ((");
        for (struct node *arm = n->a; arm; arm = arm->next, first++) {
            out(arm == n->a ? "t%d" : " | t%d", first);
        }
        out(") == 0) {\n");
        inner_block(n->c);
    }
    if (n->d) {
        put_line("} else {");
        inner_block(n->d);
    }
    put_line("}");
}

/* --- variables --- */

static void start_variable(struct sym *s)
{
    if (s->fun) {
        local(s);
        if (s->boxed) {
            put_line("%n = %r(1, 1, 0);", s, "t_tuple");       /* a new one each time: function values may still have the old one */
        }
    }
}

/* A value that stands in a temporary, or in a pair there: place counts from 1. */
static struct node *in_temporary(int number, int place, struct type *t)
{
    struct node *n = get(sizeof(struct node));
    n->kind = N_TEMP;
    n->value = number;
    n->op = place;
    n->type = t;
    n->effect = 0;
    return n;
}

static int together;                      /* several assignments are one statement */

/* The usual assignment with a watch of it: one look when the watch does not live at the moment. */
static int store_or_tell(struct node *target, struct node *value)
{
    struct node temp;
    struct touched before;
    struct sites *l = sites_of_target(target);
    int x;
    if (l || together || output_used || target->kind != N_NAME && (target->kind != N_MEMBER || target->a->effect == 2) || !who_tells(target, 0)) {
        return 0;
    }
    x = temporary();
    put_line("t%d = %v;", x, value);
    temp = *in_temporary(x, 0, value->type);
    *value = temp;
    before = touched;
    who_tells(target, 1);
    out(" {\n");
    margin++;
    begin_line();
    data_before(target, value, 0, ", ");
    put_store(target, value);
    out(";\n");
    begin_line();
    data_after();
    out("0;\n");
    put_line("%r();", "t_react");
    margin--;
    touched = before;
    *value = temp;
    put_line("} else {");
    margin++;
    begin_line();
    put_store(target, value);
    out(";\n");
    margin--;
    put_line("}");
    return 1;
}

static void store(struct node *target, struct node *value)
{
    struct node kept = *value;
    int told;
    if ((data_used || kinds_used) && store_or_tell(target, value)) {
        *value = kept;
        return;
    }
    begin_line();
    told = data_before(target, value, 0, ", ");
    put_store(target, value);
    out(";\n");
    if ((output_used || system_used) && target->kind == N_SYSTEM) {
        touch();
    }
    tell(sites_of_target(target), told || together);
    if (told) {
        begin_line();
        data_after();
        out("0;\n");
    }
    *value = kept;
}

/* (a, b) = (b, a): all values first, then all variables. */
static void put_several(struct node *targets, struct node *value)
{
    struct node *values[27];
    int count = 0;
    if (value->kind == N_TUPLE) {
        for (struct node *v = value->a; v && count < 27; v = v->next) {
            int x = temporary();
            put_line("t%d = %v;", x, v);
            values[count++] = in_temporary(x, 0, v->type);
        }
    } else {
        int x = temporary();
        put_line("t%d = %v;", x, value);
        for (struct types *l = real_type(value->type)->list; l && count < 27; l = l->next) {
            values[count] = in_temporary(x, count + 1, l->type);
            count++;
        }
    }
    count = 0;
    together = 1;
    for (struct node *t = targets; t; t = t->next) {
        store(t, values[count++]);
    }
    together = 0;
}

/* It has a value now. Only watches that stand above it ask. */
static void has_value(struct sym *s)
{
    if (s->later) {
        begin_line();
        put_there(s);
        out(" = 1;\n");
        tell(s->sites, 1);
    }
}

static void put_unpack(struct node *n)
{
    int x = temporary();
    int i = 0;
    put_line("t%d = %v;", x, n->a);
    for (struct node *name = n->e; name; name = name->next) {
        start_variable(name->sym);
        put_line("%a = ((int *)t%d)[%d];", name->sym, x, i++);
    }
    for (struct node *name = n->e; name; name = name->next) {
        has_value(name->sym);
    }
}

/* x += 1 reads x, and the tree has it only once: the left side, which tells of no read. The right side gets one of its own. */
static void read_too(struct node *n)
{
    struct node **p = &n->c->a;
    while ((*p)->kind == N_CONVERT) {
        p = &(*p)->a;
    }
    while (1) {
        *p = copy_of(*p);
        (*p)->high = 0;
        if ((*p)->kind != N_INDEX) {
            return;
        }
        p = &(*p)->a;
    }
}

static void put_assign(struct node *n)
{
    struct node *target = n->a;
    int watched = data_used || kinds_used;
    if (target->kind == N_TUPLE) {
        put_several(target->a, n->b->kind == N_CONVERT ? n->b->a : n->b);
        return;
    }
    if (n->op == 0) {
        store(target, n->b);
        return;
    }
    if (watched && target->kind != N_INDEX) {
        read_too(n);
    }
    if ((target->kind == N_INDEX || target->kind == N_MEMBER) && (target->a->effect || target->b && target->b->effect == 2)) {
        /* a[next()] += 1: next() is called once. The tree gets its old look back afterwards, it may be used again. */
        struct node *base = base_of(target);
        struct node *from = base->kind == N_MEMBER ? base->a : NULL;
        struct node kept;
        struct node object;
        struct node place;
        if (watched && base != target && from && from->effect == 2) {
            int z = temporary();           /* f().rows[1] += 1: f() is called once, although two ask for the object */
            put_line("t%d = %v;", z, from);
            kept = *from;
            *from = *in_temporary(z, 0, kept.type);
        } else {
            from = NULL;
        }
        base->high = 0;
        object = *target->a;
        base_before = base == target->a ? &object : base;
        if (!is_whole(target->a->type) && target->a->type->kind != T_PACKED) {
            int x = temporary();
            put_line("t%d = %v;", x, target->a);
            *target->a = *in_temporary(x, 0, object.type);
        }
        if (target->kind == N_INDEX && target->b->effect) {
            int y = temporary();
            place = *target->b;
            put_line("t%d = %v;", y, target->b);
            *target->b = *in_temporary(y, 0, place.type);
            store(target, n->d);
            *target->b = place;
        } else {
            store(target, n->d);
        }
        *target->a = object;
        base_before = NULL;
        if (from) {
            *from = kept;
        }
        return;
    }
    if (watched && target->kind == N_INDEX) {
        read_too(n);
    }
    store(target, n->d);
}

static void put_say(struct node *n)
{
    int mark;
    if (output_used) {
        touch();
    }
    if (n->op && n->a && n->a->next == NULL && n->a->type->kind == T_TEXT && n->a->kind != N_TEXT) {
        put_line("%r(%v);", "t_say_text", n->a);
        return;
    }
    mark = temporary();
    begin_line();
    out("t%d = %r(%d)", mark, "t_open", n->at);
    for (struct node *a = n->a; a; a = a->next) {
        out(", ");
        put_show(a);
        if (a->next) {
            out(", %r(' ')", "t_putc");
        }
    }
    out(", %r(t%d);\n", n->op ? "t_say" : "t_write", mark);
}

static void put_return(struct node *n)
{
    if (n->a == NULL) {
        leave_tries(0);
        debug_leave();
        put_line("return 0;");
        return;
    }
    if (n->a->type->kind == T_NONE) {
        put_line("%v;", n->a);
        leave_tries(0);
        debug_leave();
        put_line("return 0;");
        return;
    }
    if (tries || data_used || kinds_used || debug_active()) {
        int x = temporary();
        put_line("t%d = %v;", x, n->a);
        put_react(&touched);
        leave_tries(0);
        debug_leave();
        put_line("return t%d;", x);
        return;
    }
    put_line("return %v;", n->a);
}

static void add_way(int from, int to)
{
    struct way *w = get(sizeof(struct way));
    w->from = from;
    w->state = states;
    w->to = to;
    w->next = ways;
    ways = w;
}

/* The function returns 1 and goes on behind it the next time. */
static void put_yield(struct node *n)
{
    int inside = 0;
    int state = ++states;
    put_line("here->value = %v;", n->a);
    put_react(&touched);
    put_line("here->state = %d;", state);
    for (struct open_try *t = tries; t; t = t->around) {
        put_line("%r();", "t_done");
        add_way(t->number, inside);
        inside = t->number;
    }
    add_way(0, inside);
    debug_leave();
    put_line("return 1;");
    put_line("r%d:", state);
    put_line("here->state = -1;");
    put_line("if (here->over) {");         /* nobody wants another value: like a return */
    margin++;
    leave_tries(0);
    debug_leave();
    put_line("return 0;");
    margin--;
    put_line("}");
}

static void put_kind(struct node *n)
{
    look_at_stack();
    switch (n->kind) {
    case N_VAR:
        start_variable(n->sym);
        put_line("%a = %v;", n->sym, n->a);
        has_value(n->sym);
        return;
    case N_UNPACK:
        put_unpack(n);
        return;
    case N_ASSIGN:
        put_assign(n);
        return;
    case N_SAY:
        put_say(n);
        return;
    case N_IF:
        put_if(n);
        return;
    case N_MATCH:
        put_match(n);
        return;
    case N_WHILE:
        if (system_used) {
            put_line("while (*t_flag && %r(), %y) {", "t_point", n->a);       /* before the condition: what it tells holds inside */
        } else {
            put_line("while (%y) {", n->a);
        }
        loops++;
        put_block(n->b);
        loops--;
        put_line("}");
        return;
    case N_FOR:
        if (n->d) {
            put_sorted(n);
        } else {
            put_loop(n, loop_body);
        }
        return;
    case N_BREAK:
    case N_CONTINUE:
        leave_tries(loops);
        put_line(n->kind == N_BREAK ? "break;" : "continue;");
        return;
    case N_RETURN:
        put_return(n);
        return;
    case N_YIELD:
        put_yield(n);
        return;
    case N_OVER:
        put_line("%r(t%d);", "t_over", n->value);
        return;
    case N_TRY:
        put_try(n);
        return;
    case N_TEST:
        if (n->op == 0) {
            put_line("%r(%v);", "t_tested", n->a);
        } else {
            put_line("%r();", n->op == 1 ? "t_test_failed" : "t_tests_end");
        }
        return;
    case N_FAIL:
        put_line("%r(%v, %d);", "t_fail_own", n->a, n->at);
        return;
    case N_ASSERT:
        begin_line();
        out("if (!%y) %r(%d, ", n->a, "t_assert", n->at);
        put_quoted(n->text, n->value);
        out(");\n");
        return;
    case N_DO: {
        struct sites *l = sites_of_call(n->a);
        struct node list;
        struct node item;
        int told;
        if (!changes_list(n->a)) {
            if (output_used && n->a->op == CALL_BUILTIN) {
                touch();
            }
            put_line("%v;", n->a);
            return;
        }
        list = *n->a->d->a;
        item = *last_argument(n->a);
        begin_line();
        told = data_call_before(n->a, ", ");
        quiet_call = n->a;
        out("%v;\n", n->a);
        quiet_call = NULL;
        tell(l, told);
        if (told) {
            begin_line();
            data_after();
            out("0;\n");
        }
        *last_argument(n->a) = item;
        *n->a->d->a = list;
        return;
    }
    case N_ON:
        put_watch(n, scope);
        if (n->sym) {
            has_value(n->sym);
        }
        return;
    case N_ERASE:
        put_erase(n);
        return;
    case N_LEAVE:
        put_line("%r((int)&t%d);", "t_leave", n->value);
        return;
    case N_TOGETHER:
        if (all_sites) {
            put_line("%r();", "t_together");
        }
        return;
    case N_APART:
        if (all_sites) {
            put_line("%r();", "t_apart");
        }
        return;
    case N_GRAPHICS:
        put_line(n->op < 0 ? "%r();" : "%r(%d, %d);", n->op < 0 ? "t_picture_end" : "t_picture_begin", n->op, n->at);
        return;
    case N_RETRY:
        leave_until(retry_tries);
        put_line("goto again%d;", retry_to);
        return;
    case N_STOP:
        put_line("%r();", "t_stop");
        return;
    case N_BLOCK:
        margin--;
        put_block(n->a);
        margin++;
        return;
    case N_NONE:
        return;
    }
    error(n->at, "this statement is not there yet");
}

/* Reactions run directly behind the statement that made the change. */
static void put_statement(struct node *n)
{
    struct touched mine;                   /* what the condition of this statement reads, when it has a block of its own */
    struct touched *around = owed;
    int mark;
    memset(&mine, 0, sizeof(mine));
    if (is_touched(&touched)) {            /* the condition around has read something: told behind this first statement */
        if (around) {
            add_all(around, &touched);
        }
        if (n->kind == N_RETURN || n->kind == N_YIELD || n->kind == N_BREAK || n->kind == N_CONTINUE || n->kind == N_FAIL || n->kind == N_STOP) {
            put_react(&touched);
        }
    }
    owed = &mine;
    line_now = n->at ? n->at : line_now;
    debug_statement(n);
    mark = debug_mark();
    put_kind(n);
    if (n->kind != N_VAR && n->kind != N_UNPACK && n->kind != N_ON) {
        debug_close(mark);
    }
    owed = around;
    add_all(&mine, &touched);
    memset(&touched, 0, sizeof(touched));
    put_react(&mine);
}
