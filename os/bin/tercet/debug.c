/* debug.c - TERCET /D: a program that TIDE can stop and look into. See os/lib/tercet_debug.c. Without the switch nothing of
   this writes a character. Only the lines of the main file count: a program stops there and not in a file that it uses. */
#include "tct.h"

int debugging;

#define MOST_LINES 9842
#define MOST_SEEN  400

static struct seen { struct sym *sym; int from; int to; } seen[MOST_SEEN];
static int seen_count;
static int active;                     /* the function that is being written has a frame */
static char is_statement[MOST_LINES];
static int last_line;
static struct buffer reactions;        /* the lists for the end, while they grow */
static struct buffer class_lists;

static int in_main_file(int at)
{
    return at > 0 && at < MOST_LINES;
}

void debug_local(struct sym *s, int from)
{
    if (debugging && seen_count < MOST_SEEN) {
        seen[seen_count].sym = s;
        seen[seen_count].from = from;
        seen[seen_count++].to = MOST_LINES;
    }
}

int debug_mark(void)
{
    return seen_count;
}

/* The block is over: nobody knows its variables behind this line. */
void debug_close(int mark)
{
    for (int i = mark; i < seen_count; i++) {
        if (seen[i].to == MOST_LINES) {
            seen[i].to = line_now;
        }
    }
}

void debug_enter(struct fun *f)
{
    active = 0;
    if (!debugging || f->kind == F_VALUE && f->tree->high > FN_REACTION) {
        return;
    }
    active = 1;
    for (int i = 0; i < seen_count; i++) {
        seen[i].from = 0;              /* what a function value has taken along is known everywhere */
    }
    if (f->tree && f->kind != F_PROGRAM) {
        for (struct node *p = f->tree->a; p; p = p->next) {
            if (p->kind == N_PARAM && p->sym) {
                debug_local(p->sym, 0);
            }
        }
    }
    put_line("%r(frame);", "t_debug_enter");
}

void debug_leave(void)
{
    if (active) {
        put_line("%r(frame);", "t_debug_leave");
    }
}

int debug_active(void)
{
    return active;
}

void debug_statement(struct node *n)
{
    if (active && in_main_file(n->at)) {
        is_statement[n->at] = 1;
        last_line = n->at > last_line ? n->at : last_line;
        out("%r(frame, %d); ", "t_debug_line", n->kind == N_ON ? -n->at : n->at);         /* no line of its own: ASM keeps a list of them */
    }
}

static void put_flags(struct sym *s)
{
    out("%d", (s->boxed ? 1 : 0) + (is_address(s->type) && real_type(s->type)->kind != T_MAYBE ? 3 : 0));
}

static void put_known(struct sym *s, int from, int until)
{
    out("(int)\"%s\", %d, %d, (int)%t, ", s->name->text, from, until, s->type);
    put_flags(s);
    out(", ");
}

/* Where it begins. The tree of a reaction knows only its first statement, so the watch is asked. */
static int first_line(struct fun *f)
{
    for (struct site *s = all_sites; s && f->kind == F_VALUE; s = s->next) {
        if (s->node->b == f->tree || s->node->c == f->tree || s->node->d == f->tree) {
            return s->node->at;
        }
    }
    return f->tree->at;
}

static void put_own_name(struct fun *f)
{
    if (f->kind == F_PROGRAM) {
        out("the program");
    } else if (f->kind == F_VALUE) {
        out(f->tree->high == FN_REACTION ? "the watch of line %d" : "the function of line %d", LINE_OF(first_line(f)));
    } else if (f->kind == F_NEW) {
        out("new of %s", f->class->name->text);
    } else if (f->class) {
        out("%s.%s", f->class->name->text, f->sym->name->text);
    } else {
        out("%s", f->sym->name->text);
    }
}

/* Behind the variables: the frame. And its description, among the data. */
void debug_frame(struct fun *f)
{
    struct buffer row = { NULL, 0, 0 };
    struct buffer *kept = to;
    int number;
    int at = f->tree && f->kind != F_PROGRAM && in_main_file(first_line(f)) ? first_line(f) : 0;
    if (active) {
        number = data_number();
        out("    int frame[%d];\n    frame[1] = (int)i%d; ", seen_count + 3, number);
        for (int i = 0; i < seen_count; i++) {
            out("frame[%d] = (int)&%n; ", i + 3, seen[i].sym);
        }
        out("\n");
        to = &row;
        out("static int i%d[] = { (int)\"", number);
        put_own_name(f);
        out("\", %d, 0, %d, ", at, seen_count);
        for (int i = 0; i < seen_count; i++) {
            put_known(seen[i].sym, seen[i].from, seen[i].to);
        }
        out("0 };\n");
        to = &data;
        put_buffer(&row);
        dos_free(row.at);
        if (f->kind == F_VALUE && f->tree->high == FN_REACTION) {
            to = &reactions;
            out("(int)i%d, ", number);
        }
        to = kept;
    }
    active = 0;
    seen_count = 0;
}

static void put_fields_of(struct class *c)
{
    if (c->parent) {
        put_fields_of(c->parent);
    }
    for (struct sym *s = c->members; s; s = s->below) {
        if (s->kind == S_FIELD) {
            if (s->type == NULL || strncmp(s->name->text, "watches__", 9) == 0) {
                out("(int)\"\", 0, 0, ");
            } else {
                out("(int)\"%s\", (int)%t, ", s->name->text, s->type);
                put_flags(s);
                out(", ");
            }
        }
    }
}

void debug_class(struct class *c)
{
    struct buffer row = { NULL, 0, 0 };
    struct buffer *kept = to;
    if (!debugging) {
        return;
    }
    to = &row;
    out("static int j_%c[] = { (int)k_%c, ", c->name, c->name);
    put_fields_of(c);
    out("0, 0 };\n");
    to = &data;
    put_buffer(&row);
    dos_free(row.at);
    to = &class_lists;
    out("(int)j_%c, ", c->name);
    to = kept;
}

/* Behind everything else. */
void debug_tables(void)
{
    static const char *const shows[] = { "t_show_list", "t_show_map", "t_show_object", "t_show_maybe", "t_show_maybe_box", "t_show_pointer" };
    struct buffer row = { NULL, 0, 0 };
    struct buffer *kept = to;
    if (!debugging) {
        return;
    }
    to = &row;
    out("static int t_globals[] = { ");
    for (struct sym *s = globals; s; s = s->below) {
        if (s->kind == S_VAR && in_main_file(s->at)) {
            put_known(s, s->at, MOST_LINES);
            out("(int)&%n, ", s);
        }
    }
    out("0 };\nstatic char t_lines[] = { 0");
    for (int i = 1; i <= last_line; i++) {
        out(is_statement[i] ? ",-1" : ",0");
    }
    out(" };\nstatic int t_classes[] = { ");
    put_buffer(&class_lists);
    out("0 };\nstatic int t_reactions[] = { ");
    put_buffer(&reactions);
    out("0 };\nstatic int t_table[] = { (int)t_lines, %d, (int)t_globals, (int)t_classes, (int)t_reactions, %s", last_line,
        all_sites ? "(int)x0" : "0");
    for (int i = 0; i < 6; i++) {
        out(name_of(shows[i])->declared ? ", (int)%s" : ", 0", shows[i]);
    }
    out(" };\n");
    to = kept;
    put_buffer(&row);
    dos_free(row.at);
}
