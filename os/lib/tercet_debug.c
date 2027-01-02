/* tercet_debug.c - the part of the debugger that lives in the program. Only TCT /D writes calls of it.

   Every function has a frame on the stack, `frame`: { the frame of the caller, its description, the line, the addresses of its
   variables }. The description is { name, line, how often it ran, number of variables, and for each of them: name, the lines
   between which it is known, its type, flags }. Nothing here runs a part of the program itself, not even its `to_text`. */
#include "tercet.h"
#include "tercet_debug.h"
#include <string.h>
#include <dos.h>

enum { F_BEFORE, F_ABOUT, F_LINE, F_AT };                  /* a frame */
enum { A_NAME, A_LINE, A_RUNS, A_COUNT, A_FIRST };         /* a description */
enum { V_NAME, V_FROM, V_TO, V_TYPE, V_FLAGS, V_SIZE };    /* a variable; behind those of the program its address */
#define BOXED(flags)   __trit(flags, 0)                    /* function values share it: it holds the address of a block */
#define ADDRESS(flags) __trit(flags, 1)                    /* 0 means that it has no value yet */

#define MOST_ITEMS 12
#define MOST_CHARS 120
#define MOST_DEPTH 3
#define START_WAIT 5000                /* ms: so long it waits for the debugger, then it runs as if there were none */

struct t_debug __t_debug;
static int *frame;                     /* of the function that runs */
static int *globals_;
static int **classes;
static int **reactions;
static struct t_site **sites;

extern int t_text_type[];

/* The functions that print a list, a map and so on, or 0 for a kind that the program does not have. They come from the
   program, because naming them here would put all of them into every program, and ASM needs memory for each. */
static int *shows;
enum { SHOWS_LIST, SHOWS_MAP, SHOWS_OBJECT, SHOWS_MAYBE, SHOWS_BOX, SHOWS_POINTER };

static void show(int value, struct t_type *type, int depth);

static void say(const char *s)
{
    t_puts(s, strlen(s));
}

static void say_text(struct t_text *t)
{
    t_putc('"');
    for (int i = 0; i < t->length && i < MOST_CHARS; i++) {
        t_putc(t->at[i] < ' ' ? '.' : t->at[i]);
    }
    say(t->length > MOST_CHARS ? "\" ..." : "\"");
}

static void show_items(int count, char *brackets, struct t_list *l, struct t_map *m, struct t_type *type, int depth)
{
    int shown = 0;
    t_putc(brackets[0]);
    for (int i = 0; shown < count; i++) {
        if (m && !m->at[i].used) {
            continue;
        }
        if (shown) {
            say(", ");
        }
        if (shown++ == MOST_ITEMS) {
            say("... ");
            t_put_int(count);
            say(" in all");
            break;
        }
        show(m ? m->at[i].key : l->at[i], type->a, depth + 1);
        if (m) {
            say(": ");
            show(m->at[i].value, type->b, depth + 1);
        }
    }
    t_putc(brackets[1]);
}

/* A class has a list of its fields: { the class, name, type, flags, ..., 0 }. Watches that belong to the object have no name. */
static void show_object(int *object, int depth)
{
    struct t_class *c = *(struct t_class **)object;
    int first = 1;
    say(c->name);
    for (int i = 0; classes[i]; i++) {
        int *f = classes[i];
        if ((struct t_class *)f[0] != c || f[1] == 0) {
            continue;
        }
        if (depth >= MOST_DEPTH) {
            say("(...)");
            return;
        }
        t_putc('(');
        for (int at = 1; f[1]; f += 3, at++) {
            if (*(char *)f[1]) {
                say(first ? "" : ", ");
                say((char *)f[1]);
                say(": ");
                first = 0;
                if (object[at] == 0 && ADDRESS(f[3])) {
                    say("no value yet");
                } else {
                    show(object[at], (struct t_type *)f[2], depth + 1);
                }
            }
        }
        t_putc(')');
        return;
    }
}

static void show(int value, struct t_type *type, int depth)
{
    if (type == (struct t_type *)t_text_type) {
        say_text((struct t_text *)value);
    } else if (value && (int)type->show == shows[SHOWS_LIST]) {
        show_items(((struct t_list *)value)->count, "[]", (struct t_list *)value, NULL, type, depth);
    } else if (value && (int)type->show == shows[SHOWS_MAP]) {
        show_items(((struct t_map *)value)->count, "{}", NULL, (struct t_map *)value, type, depth);
    } else if (value && (int)type->show == shows[SHOWS_OBJECT]) {
        show_object((int *)value, depth);
    } else if (value && (int)type->show == shows[SHOWS_MAYBE]) {
        show(value, type->a, depth);
    } else if (value && (int)type->show == shows[SHOWS_BOX]) {
        show(*(int *)value, type->a, depth);
    } else if (value && (int)type->show == shows[SHOWS_POINTER]) {
        (*type->show)(value, type);
        if (t_shows_count(value) && depth < MOST_DEPTH) {
            say(" -> ");
            show(t_follow(value, 0, 0), type->a, depth + 1);
        }
    } else {
        (*type->show)(value, type);
    }
}

static void show_variable(int *v, int address)
{
    int value = *(int *)address;
    if (BOXED(v[V_FLAGS]) && value) {
        value = *(int *)value;
    }
    say((char *)v[V_NAME]);
    say(" = ");
    if (value == 0 && ADDRESS(v[V_FLAGS])) {
        say("no value yet");
    } else {
        show(value, (struct t_type *)v[V_TYPE], 0);
    }
    t_putc('\n');
}

/* Variables of blocks that are over can share a place: the last one that was declared above this line is meant. */
static int is_known(int *about, int *at, int i, int line)
{
    int *v = about + A_FIRST + i * V_SIZE;
    if (v[V_FROM] >= line || v[V_TO] < line) {
        return 0;
    }
    for (int j = 0; j < about[A_COUNT]; j++) {
        int *w = about + A_FIRST + j * V_SIZE;
        if (j != i && at[j] == at[i] && w[V_FROM] < line && (w[V_FROM] > v[V_FROM] || w[V_FROM] == v[V_FROM] && j > i)) {
            return 0;
        }
    }
    return 1;
}

static struct t_text *values(int line)
{
    int mark = t_open(0);
    int *about = (int *)frame[F_ABOUT];
    int calls = 0;
    say("In ");
    say((char *)about[A_NAME]);
    for (int *f = (int *)frame[F_BEFORE]; f && calls < 6; f = (int *)f[F_BEFORE], calls++) {
        say(calls ? ", that from line " : ", called from line ");
        t_put_int(f[F_LINE]);
    }
    t_putc('\n');
    for (int i = about[A_COUNT] - 1; i >= 0; i--) {
        if (is_known(about, frame + F_AT, i, line)) {
            show_variable(about + A_FIRST + i * V_SIZE, frame[F_AT + i]);
        }
    }
    if (globals_[0]) {
        say("In the whole program\n");
    }
    for (int *v = globals_; v[V_NAME]; v += V_SIZE + 1) {
        show_variable(v, v[V_SIZE]);
    }
    return (struct t_text *)t_close(mark);
}

static int runs_of(int line)
{
    int runs = 0;
    for (int i = 0; reactions[i]; i++) {
        if (reactions[i][A_LINE] == line) {
            runs += reactions[i][A_RUNS];
        }
    }
    return runs;
}

/* Is one of the functions around us the reaction of the watch in this line? */
static int runs_now(int line)
{
    for (int *f = frame; f; f = (int *)f[F_BEFORE]) {
        for (int i = 0; reactions[i]; i++) {
            if (reactions[i] == (int *)f[F_ABOUT] && reactions[i][A_LINE] == line) {
                return 1;
            }
        }
    }
    return 0;
}

static struct t_text *watches(void)
{
    int mark = t_open(0);
    for (int i = 0; sites && sites[i]; i++) {
        struct t_site *s = sites[i];
        int awake = 0;
        int asleep = 0;
        for (int w = s->first; w && awake + asleep < 1000; w = ((struct t_watch *)w)->next) {
            w = w < 0 ? -w : w;
            if (((struct t_watch *)w)->alive) {
                if (((struct t_watch *)w)->paused) {
                    asleep++;
                } else {
                    awake++;
                }
            }
        }
        t_put_int(s->line);
        say(runs_now(s->line) ? "\truns now\t" : awake ? "\tawake\t" : asleep ? "\tasleep\t" : "\tnot alive\t");
        t_put_int(runs_of(s->line));
        t_putc('\t');
        say(s->text);
        t_putc('\n');
    }
    return (struct t_text *)t_close(mark);
}

/* --- a variable that is watched --- */

static struct { int address; int *frame; struct t_type *type; int boxed; int was; } wanted;      /* frame 0: a variable of the whole program */

/* One number for all that show() would show, without writing it: when it is another one, the variable has changed. */
static int print_of(int value, struct t_type *type, int depth)
{
    int result = 17;
    int shown = 0;
    if (value == 0) {
        return 0;
    }
    if (type == (struct t_type *)t_text_type) {
        struct t_text *t = (struct t_text *)value;
        for (int i = 0; i < t->length && i < MOST_CHARS; i++) {
            result = result * 41 + t->at[i];
        }
        return result + t->length;
    }
    if ((int)type->show == shows[SHOWS_LIST]) {
        struct t_list *l = (struct t_list *)value;
        for (int i = 0; i < l->count && i < MOST_ITEMS; i++) {
            result = result * 41 + print_of(l->at[i], type->a, depth + 1);
        }
        return result + l->count;
    }
    if ((int)type->show == shows[SHOWS_MAP]) {
        struct t_map *m = (struct t_map *)value;
        for (int i = 0; shown < m->count && shown < MOST_ITEMS; i++) {
            if (m->at[i].used) {
                result = result * 41 + print_of(m->at[i].key, type->a, depth + 1);
                result = type->b ? result * 41 + print_of(m->at[i].value, type->b, depth + 1) : result;
                shown++;
            }
        }
        return result + m->count;
    }
    if ((int)type->show == shows[SHOWS_OBJECT]) {
        for (int i = 0; classes[i] && depth < MOST_DEPTH; i++) {
            int *f = classes[i];
            if (f[0] == *(int *)value && f[1]) {
                for (int at = 1; f[1]; f += 3, at++) {
                    if (*(char *)f[1]) {
                        result = result * 41 + print_of(((int *)value)[at], (struct t_type *)f[2], depth + 1);
                    }
                }
                return result;
            }
        }
        return value;
    }
    if ((int)type->show == shows[SHOWS_MAYBE]) {
        return print_of(value, type->a, depth);
    }
    if ((int)type->show == shows[SHOWS_BOX]) {
        return print_of(*(int *)value, type->a, depth);
    }
    if ((int)type->show == shows[SHOWS_POINTER]) {
        return t_shows_address(value);     /* where it shows to; what stands there is another variable */
    }
    return value;
}

static int latest;                     /* the line before this one, in the order in which they ran */

static int print_now(void)
{
    int value = *(int *)wanted.address;
    return print_of(wanted.boxed && value ? *(int *)value : value, wanted.type, 0);
}

static void want(int *v, int address, int *of)
{
    wanted.address = address;
    wanted.frame = of;
    wanted.type = (struct t_type *)v[V_TYPE];
    wanted.boxed = BOXED(v[V_FLAGS]);
    wanted.was = print_now();
}

/* TIDE has written a name while the program stood in this line. */
static void look_up(int line)
{
    int *about = (int *)frame[F_ABOUT];
    wanted.address = 0;
    for (int i = about[A_COUNT] - 1; i >= 0; i--) {
        if (strcmp((char *)about[A_FIRST + i * V_SIZE + V_NAME], __t_debug.wanted) == 0 && is_known(about, frame + F_AT, i, line)) {
            want(about + A_FIRST + i * V_SIZE, frame[F_AT + i], frame);
            return;
        }
    }
    for (int *v = globals_; v[V_NAME]; v += V_SIZE + 1) {
        if (strcmp((char *)v[V_NAME], __t_debug.wanted) == 0) {
            want(v, v[V_SIZE], NULL);
            return;
        }
    }
}

static void stop_here(int line)
{
    struct t_text *a = values(line);   /* on the stack, so that the collector sees them */
    struct t_text *b = watches();
    __t_debug.line = line;
    __t_debug.frame = (int)frame;
    __t_debug.values = (int *)a;
    __t_debug.watches = (int *)b;
    __t_debug.state = DEBUG_WAITS;
    while (__t_debug.state == DEBUG_WAITS) {
        dos_sleep(10);
    }
    __t_debug.why = DEBUG_LINE;
    if (__t_debug.wanted[0]) {
        look_up(line);                 /* anew each time: what has changed is the old value from now on */
    } else {
        wanted.address = 0;
    }
}

/* Before each statement. A line below 0 is that of a watch that begins here: its breakpoint is for when it runs. */
int t_debug_line(int *d, int line)
{
    int own = line < 0 ? -line : line;
    frame = d;
    d[F_LINE] = own;
    if (wanted.address && print_now() != wanted.was) {
        __t_debug.why = DEBUG_CHANGED;
        __t_debug.made = latest;
    }
    latest = own;
    if (__t_debug.why || (int)d >= __t_debug.limit || line > 0 && __t_debug.lines[line] == 1) {
        stop_here(own);
    }
    return 0;
}

int t_debug_enter(int *d)
{
    int *about = (int *)d[F_ABOUT];
    d[F_BEFORE] = (int)frame;
    d[F_LINE] = about[A_LINE];
    frame = d;
    about[A_RUNS]++;
    if (about[A_LINE] > 0 && about[A_LINE] <= __t_debug.count && __t_debug.lines[about[A_LINE]] == 1) {
        __t_debug.limit = (int)d;      /* a breakpoint in the head: the first statement stops */
    }
    return 0;
}

int t_debug_leave(int *d)
{
    if (wanted.address && wanted.frame == d) {
        wanted.address = 0;
        __t_debug.why = DEBUG_OVER;    /* the next line stops */
    }
    frame = (int *)d[F_BEFORE];
    return 0;
}

int t_debug_start(int *table)
{
    int begun = dos_millis();
    __t_debug.lines = (char *)table[0];
    __t_debug.count = table[1];
    globals_ = (int *)table[2];
    classes = (int **)table[3];
    reactions = (int **)table[4];
    sites = (struct t_site **)table[5];
    shows = table + 6;
    __t_debug.limit = DEBUG_NEVER;
    __t_debug.state = DEBUG_BEGINS;
    while (__t_debug.state == DEBUG_BEGINS && dos_millis() - begun < START_WAIT) {
        dos_sleep(10);
    }
    __t_debug.state = DEBUG_RUNS;
    return 0;
}
