/* write.c - puts the C text together. Functions are written when somebody calls them, so nothing is there for nothing. */
#include "tct.h"

struct buffer heads;
struct buffer data;
struct buffer *to;
int margin;

static struct buffer code;
static struct fun *writing;
static int numbers;                    /* of things in data */

/* Functions that are called and not written yet. Function values come first: they share the tree with the one around. */
struct wish {
    struct wish *next;
    struct fun *fun;
    struct class *class;
};
static struct wish *first_wish;
static struct wish *last_wish;
static struct wish *close_wishes;

static void add(struct buffer *b, const char *text, int length)
{
    if (b->length + length >= b->room) {
        char *larger = dos_alloc(b->room = 3 * b->room + length + 2187);
        if (larger == NULL) {
            fatal("there is not enough memory for this program");
        }
        if (b->at) {
            memcpy(larger, b->at, b->length);
            dos_free(b->at);
        }
        b->at = larger;
    }
    memcpy(b->at + b->length, text, length);
    b->length += length;
}

void put_buffer(struct buffer *b)
{
    add(to, b->at, b->length);
}

/* --- names --- */

static void put_text(const char *text)
{
    add(to, text, strlen(text));
}

static void put_number(int n)
{
    char digits[12];
    itoa(n, digits, 10);
    put_text(digits);
}

/* C allows 31 characters. Longer names are cut, and a number makes them different again. */
static void put_c_name(struct name *name)
{
    if (name->length > 20 || strchr(name->text, ' ')) {
        int plain = 0;                 /* "Stack of int" */
        while (plain < 14 && (isalnum(name->text[plain]) || name->text[plain] == '_')) {
            plain++;
        }
        add(to, name->text, plain);
        put_text("_");
        put_number((int)name / 2);
        return;
    }
    if (isalpha(name->text[0]) || name->text[0] == '_') {
        put_text(name->text);
        return;
    }
    put_text("op");                    /* fun +(other) */
    for (char *p = name->text; *p; p++) {
        put_number(*p);
    }
}

static void put_sym_name(struct sym *s)
{
    if (s->fun == NULL) {
        put_text("g_");
        put_c_name(s->name);
        return;
    }
    if (writing && writing->series && s->fun == writing && s != writing->self) {
        put_text("here->");            /* see struct way in work.c; self_ is a macro */
    }
    put_c_name(s->name);
    put_text("_");
    if (s->number) {
        put_number(s->number);
    }
}

static void put_fun_name(struct fun *f)
{
    static int values;
    switch (f->kind) {
    case F_FUN:
        put_text("f_");
        put_c_name(f->sym->name);
        break;
    case F_METHOD:
    case F_PROP:
        put_text("m_");
        put_c_name(f->class->name);
        put_text("_");
        put_c_name(f->sym->name);
        break;
    case F_NEW:
        put_text("b_");
        put_c_name(f->class->name);
        break;
    default:
        if (f->number == 0) {
            f->number = ++values;
        }
        put_text(f->kind == F_EACH ? "e" : "v");
        break;
    }
    if (f->number) {
        put_text(f->kind == F_FUN ? "_" : "");
        put_number(f->number);
    }
}

/* Declares a function of the library once. */
static void put_library(const char *text)
{
    struct name *name = name_of(text);
    if (!name->declared) {
        name->declared = 1;
        add(&heads, "int ", 4);
        add(&heads, text, name->length);
        add(&heads, "();\n", 4);
    }
    put_text(text);
}

void want_data(const char *text)
{
    struct name *name = name_of(text);
    if (!name->declared) {
        name->declared = 1;
        add(&heads, "extern int ", 11);
        add(&heads, text, name->length);
        add(&heads, "[];\n", 4);
    }
}

static void wish(struct fun *f, struct class *c)
{
    struct wish *w = get(sizeof(struct wish));
    w->fun = f;
    w->class = c;
    if (f && f->kind >= F_VALUE) {
        w->next = close_wishes;
        close_wishes = w;
        return;
    }
    if (last_wish) {
        last_wish->next = w;
    } else {
        first_wish = w;
    }
    last_wish = w;
}

static void want_fun(struct fun *f)
{
    if (!f->asked) {
        struct buffer *kept = to;
        f->asked = 1;
        to = &heads;
        put_text("int ");
        put_fun_name(f);
        put_text("();\n");
        to = kept;
        wish(f, NULL);
    }
}

void want_class(struct class *c)
{
    if (c->used < 2) {
        c->used = 2;
        wish(NULL, c);
    }
}

/* --- out() --- */

static void put(const char *format, va_list args)
{
    for (;;) {
        const char *end = format;
        while (*end && *end != '%') {
            end++;
        }
        if (end > format) {
            add(to, format, end - format);
        }
        if (*end == 0) {
            return;
        }
        format = end + 2;
        switch (end[1]) {
        case 's': put_text(va_arg(args, char *)); break;
        case 'd': put_number(va_arg(args, int)); break;
        case 'v': put_value(va_arg(args, struct node *)); break;
        case 'y': put_yes(va_arg(args, struct node *)); break;
        case 'x': put_no(va_arg(args, struct node *)); break;
        case 't': put_type(va_arg(args, struct type *)); break;
        case 'n': put_sym_name(va_arg(args, struct sym *)); break;
        case 'a': put_variable(va_arg(args, struct sym *)); break;
        case 'c': put_c_name(va_arg(args, struct name *)); break;
        case 'f': {
            struct fun *f = va_arg(args, struct fun *);
            want_fun(f);
            put_fun_name(f);
            break;
        }
        case 'r': put_library(va_arg(args, char *)); break;
        default: put_text("%");
        }
    }
}

void out(const char *format, ...)
{
    va_list args;
    va_start(args, format);
    put(format, args);
}

void begin_line(void)
{
    add(to, "                                        ", margin < 1 ? 4 : 4 * (margin < 10 ? margin : 10));
}

void put_line(const char *format, ...)
{
    va_list args;
    va_start(args, format);
    begin_line();
    put(format, args);
    add(to, "\n", 1);
}

/* Characters between quotes, for C. */
void put_quoted(const char *text, int length)
{
    out("\"");
    for (int i = 0; i < length; i++) {
        int c = text[i];
        char one[2];
        one[0] = c;
        one[1] = 0;
        switch (c) {
        case '"': out("\\\""); break;
        case '\\': out("\\\\"); break;
        case '\n': out("\\n"); break;
        default:
            if (c < ' ') {
                out("\\u{%s}", hex(c));
            } else {
                out("%s", one);
            }
        }
    }
    out("\"");
}

int data_number(void)
{
    return ++numbers;
}

int temporary(void)
{
    return ++writing->temps;
}

/* --- functions --- */

struct locals {
    struct locals *next;
    struct sym *sym;
};
static struct locals *locals;

void local(struct sym *s)
{
    struct locals *l;
    if (debugging) {
        debug_local(s, LINE_OF(s->at));
    }
    for (l = locals; l; l = l->next) {
        if (l->sym == s || l->sym->name == s->name && l->sym->number == s->number) {
            return;
        }
    }
    l = get(sizeof(struct locals));
    l->sym = s;
    l->next = locals;
    locals = l;
}

static void put_locals(struct fun *f)
{
    const char *before = f->tried ? "    volatile int " : "    int ";
    for (struct locals *l = locals; l; l = l->next) {
        out(debugging ? "%s%n = 0" : "%s%n", before, l->sym);
        before = ", ";
    }
    for (int i = 1; i <= f->temps; i++) {
        out("%st%d", before, i);
        before = ", ";
    }
    if (*before == ',') {
        out(";\n");
    }
}

/* Writes a function: the body goes to a text of its own, because only then is known which variables it needs. */
static void put_function(struct fun *f, void (*body)(struct fun *f))
{
    static struct buffer text;
    struct buffer *file = to;
    struct fun *outer = writing;
    writing = f;
    locals = NULL;
    f->temps = 0;
    text.length = 0;
    to = &text;
    margin = 0;                        /* put_block adds one */
    (*body)(f);
    to = file;
    put_locals(f);
    debug_frame(f);
    add(to, text.at, text.length);
    out("}\n\n");
    writing = outer;
}

static void put_params(struct fun *f, const char *before)
{
    for (struct node *p = f->tree->a; p; p = p->next) {
        if (p->kind == N_PARAM && p->sym) {
            out("%sint %n", before, p->sym);
            before = ", ";
        }
    }
    out(")\n{\n");
}

/* CC cannot see that nothing comes behind it. */
static int ends_unseen(struct node *s)
{
    while (s && s->next) {
        s = s->next;
    }
    return s && (s->kind == N_TRY || s->kind == N_MATCH || s->kind == N_WHILE || s->kind == N_FAIL);
}

static void plain_body(struct fun *f)
{
    debug_enter(f);
    if (f->recursive) {
        put_line("if (*t_flag) %r();", "t_point");
    }
    if (f->kind == F_NEW) {
        for (struct node *p = f->tree->a; p; p = p->next) {
            if (p->op) {
                put_line("((struct c_%c *)self_)->%c_ = %n;", f->class->name, p->name, p->sym);
            }
        }
    }
    if (f->tree->b) {
        put_block(f->tree->b);
    }
    if (f->result->kind == T_NONE || ends_unseen(f->tree->b)) {
        debug_leave();
        put_line("return 0;");
    }
}

/* The variables that a function value has taken along stand in its block, behind the address of its code. */
static void value_body(struct fun *f)
{
    int place = 1;
    for (struct capture *c = f->captures; c; c = c->next) {
        local(c->inner);
        put_line("%n = ((int *)env)[%d];", c->inner, place++);
    }
    put_first_lines(f);
    plain_body(f);
}

static void add_each(struct node *n)
{
    put_line("%r(t1, %v, %d);", "t_add", n->a, n->at);
    if (n->d) {
        put_line("%r(t2, %v, %d);", "t_add", n->d, n->at);
    }
}

static void each_body(struct fun *f)
{
    struct node *n = f->tree;
    temporary();
    put_line("t1 = %r(0, %d, %d);", "t_list_new", scans(n->a->type), n->at);
    if (n->d) {
        temporary();
        put_line("t2 = %r(0, %d, %d);", "t_list_new", scans(n->d->type), n->at);
    }
    put_loop(n, add_each);
    if (n->d) {
        put_line("return %r(t1, t2, %t, %d);", "t_sort_by", n->d->type, n->op);
    } else {
        put_line("return t1;");
    }
}

/* A function with yield: the struct with its variables, r<number> that runs up to the next value, and what makes the struct. */
static void write_series(struct fun *f)
{
    static struct buffer text;
    struct buffer *file = to;
    struct fun *outer = writing;
    int number = data_number();
    writing = f;
    locals = NULL;
    f->temps = 0;
    text.length = 0;
    to = &text;
    margin = 0;
    debug_enter(f);
    series_begins();
    put_line("if (here->state) goto by0;");
    put_line("here->state = -1;");
    put_block(f->tree->b);
    debug_leave();
    put_line("return 0;");
    series_ends();
    to = file;
    writing = NULL;
    out("struct s%d {\n    int (*run)();\n    int value, state, over", number);
    if (f->class) {
        out(", self_");
    }
    for (struct node *p = f->tree->a; p; p = p->next) {
        if (p->kind == N_PARAM && p->sym) {
            out(", %n", p->sym);
        }
    }
    for (struct locals *l = locals; l; l = l->next) {
        out(", %n", l->sym);
    }
    for (int i = 1; i <= f->temps; i++) {
        out(", t%d", i);
    }
    for (int i = 0; series_try(i); i++) {
        out(", y%d[12]", series_try(i));
    }
    out(";\n};\n");
    for (int i = 1; i <= f->temps; i++) {
        out("#define t%d here->t%d\n", i, i);
    }
    for (int i = 0; series_try(i); i++) {
        out("#define y%d here->y%d\n", series_try(i), series_try(i));
    }
    if (f->class) {
        out("#define self_ here->self_\n");
    }
    out("static int r%d(struct s%d *here)\n{\n", number, number);
    writing = f;
    debug_frame(f);
    writing = NULL;
    add(to, text.at, text.length);
    out("}\n");
    for (int i = 1; i <= f->temps; i++) {
        out("#undef t%d\n", i);
    }
    if (f->class) {
        out("#undef self_\n");
    }
    out("int ");
    put_fun_name(f);
    out(f->class ? "(int self_" : "(");
    put_params(f, f->class ? ", " : "");
    out("    struct s%d *here = (struct s%d *)%r(sizeof(struct s%d), r%d, %d);\n", number, number, "t_series", number, number, f->tree->at);
    if (f->class) {
        out("    here->self_ = self_;\n");
    }
    for (struct node *p = f->tree->a; p; p = p->next) {
        if (p->kind == N_PARAM && p->sym) {
            out("    here->%n = %n;\n", p->sym, p->sym);
        }
    }
    out("    return (int)here;\n}\n\n");
    writing = outer;
}

static void write_fun(struct fun *f)
{
    if (f->open && f->kind == F_FUN && (f->same || f->sym->instances != f)) {
        inside = f->class;
        check_alone(f);                /* other types were in the tree meanwhile */
        plan_again(f);
    }
    if (f->series) {
        write_series(f);
        return;
    }
    out("int ");
    put_fun_name(f);
    if (f->kind == F_VALUE) {
        out("(int env");
        put_params(f, ", ");
        put_function(f, value_body);
    } else if (f->kind == F_EACH) {
        const char *before = "(";
        for (struct capture *c = f->captures; c; c = c->next) {
            out("%sint %n", before, c->inner);
            before = ", ";
        }
        out(*before == '(' ? "()\n{\n" : ")\n{\n");
        put_function(f, each_body);
    } else {
        out(f->class ? "(int self_" : "(");
        put_params(f, f->class ? ", " : "");
        put_function(f, plain_body);
    }
}

static void write_wishes(void)
{
    for (;;) {
        struct wish *w = close_wishes;
        if (w) {
            close_wishes = w->next;
        } else {
            w = first_wish;
            if (w == NULL) {
                return;
            }
            first_wish = w->next;
            if (first_wish == NULL) {
                last_wish = NULL;
            }
        }
        if (w->fun) {
            write_fun(w->fun);
        } else {
            put_class(w->class);
        }
    }
}

/* Functions that belong to a class: i_ and n_. */
void put_class_function(struct class *c, void (*body)(struct fun *f))
{
    put_function(c->init, body);
}

/* --- the program --- */

/* Reactions that still wait, and the time in which only watches are left. */
void put_end_of_program(void)
{
    if (data_used || kinds_used || output_used) {
        put_line("%r();", "t_react");
    }
    if (system_used) {
        put_line("%r();", "t_end");
    }
}

static void main_body(struct fun *f)
{
    put_line("asm(\"        .equ __stack, 19683\");");
    if (trusted) {
        put_line("asm(\"        .equ __trusted, 1\");");
    }
    put_line("%r((int *)&argv + 1, t_roots, t_files);", "t_start");
    if (with_foreign()) {
        put_line("%r();", "t_with_c");
    }
    if (debugging) {
        put_line("%r(t_table);", "t_debug_start");
        debug_enter(f);
    }
    if (all_sites) {
        put_line("%r((int)x0);", "t_watches");
        if (data_used || kinds_used || input_used || output_used) {
            put_line("%r();", "t_events");
        }
        if (tells_places(0) || tells_places(1)) {
            out("    %r(t_told_table);\n", "t_places");
        }
        if (regions_used) {
            put_line("%r();", "t_regions");
        }
        if (kinds_used) {
            put_line("%r();", "t_kinds");
        }
        if (output_used) {
            put_line("%r();", "t_outputs");
        }
    }
    if (system_used) {
        want_data("t_flag");
        if (at_used) {
            put_line("%r();", "t_at_on");
        }
        put_line("%r((int)x0);", "t_system");
        if (input_used) {
            put_line("%r((int)x0);", "t_inputs");
        }
        if (serial_used) {
            put_line("%r();", "t_serial");
        }
    }
    put_block(f->tree);
    put_end_of_program();
    if (exit_used || kinds_used) {
        put_line("%r(0);", "t_leaving");
    }
    put_line("return 0;");
}

static void save(int handle, struct buffer *b)
{
    int done = 0;
    while (done < b->length) {
        int count = dos_write(handle, b->at + done, b->length - done);
        if (count <= 0) {
            fatal("the C program cannot be written: the disk is full or cannot be changed");
        }
        done += count;
    }
}

void write_program(struct node *statements, const char *path)
{
    static struct buffer main_text;
    static struct buffer end;
    struct fun *program = funs;
    int handle;
    to = &main_text;
    out("int main(int argc, char **argv)\n{\n");
    number_methods();
    put_function(program, main_body);
    to = &code;
    put_announced();
    write_wishes();
    to = &heads;
    for (struct sym *s = globals; s; s = s->below) {
        if (s->kind == S_VAR) {
            out("static int %n;\n", s);
            if (s->later) {
                out("static int ");
                put_there(s);
                out(";\n");
            }
        }
    }
    to = &data;
    put_sites();
    if (tells_places(0) || tells_places(1)) {
        put_told_table();
    }
    out("static int *t_roots[] = { ");
    for (struct sym *s = globals; s; s = s->below) {
        if (s->kind == S_VAR && is_address(s->type)) {
            out("&%n, ", s);
        }
    }
    out("0 };\nstatic char *t_files[] = { ");
    for (int i = 0; i < file_count; i++) {
        out("\"");
        for (char *p = file_name[i]; *p; p++) {
            add(to, *p == '\\' ? "\\\\" : p, *p == '\\' ? 2 : 1);
        }
        out("\", ");
    }
    out("0 };\n\n");
    debug_tables();
    to = &end;
    out("\n");
    handle = dos_open(path, O_CREATE);
    if (handle < 0) {
        fatal("%s cannot be written: %s", path, strerror(handle));
    }
    put_foreign_files(handle);
    save(handle, &heads);
    save(handle, &end);
    save(handle, &data);
    save(handle, &code);
    save(handle, &main_text);
    dos_close(handle);
    dos_free(heads.at);
    dos_free(end.at);
    dos_free(data.at);
    dos_free(code.at);
    dos_free(main_text.at);
}
