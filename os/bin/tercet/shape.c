/* shape.c - classes, and what the library has to know of types, as C. */
#include "tct.h"

/* --- descriptions of types --- */

struct described {
    struct described *next;
    struct type *type;
    int number;
};
static struct described *described;

static int same_shape(struct type *a, struct type *b)
{
    a = real_type(a);
    b = real_type(b);
    return a->kind == b->kind && same(a, b);
}

static void put_library_type(const char *name)
{
    want_data(name);
    out("(int)%s", name);
}

/* The functions of the library that print and compare values of this type. */
static const char *shows(struct type *t)
{
    switch (t->kind) {
    case T_LIST: return "t_show_list";
    case T_MAP: return "t_show_map";
    case T_TUPLE: return "t_show_tuple";
    case T_OBJECT: return "t_show_object";
    case T_PACKED: return "t_show_packed";
    case T_POINTER: return "t_show_pointer";
    case T_STRUCT: return "t_show_struct";
    case T_MAYBE: return is_boxed(t) ? "t_show_maybe_box" : nothing_of(t) ? "t_show_maybe_word" : "t_show_maybe";
    }
    return "t_show_fn";
}

static const char *compares(struct type *t)
{
    switch (t->kind) {
    case T_LIST: return "t_compare_list";
    case T_MAP: return "t_compare_map";
    case T_TUPLE: return "t_compare_tuple";
    case T_OBJECT: return "t_compare_object";
    case T_POINTER: return "t_compare_pointer";
    case T_STRUCT: return "t_compare_struct";
    case T_MAYBE: return is_boxed(t) ? "t_compare_maybe_box" : nothing_of(t) ? "t_compare_maybe_word" : "t_compare_maybe";
    }
    return "t_compare_word";
}

void put_type(struct type *t)
{
    struct described *d;
    struct buffer row = { NULL, 0, 0 };
    struct buffer *kept = to;
    t = real_type(t);
    switch (t->kind) {
    case T_ERROR: case T_NONE: case T_NOTHING: case T_TRIT: case T_TRYTE: case T_INT: case T_UNKNOWN:
        put_library_type("t_int_type");
        return;
    case T_TRUTH: put_library_type("t_truth_type"); return;
    case T_TEXT: put_library_type("t_text_type"); return;
    case T_REAL: put_library_type("t_real_type"); return;
    case T_DECIMAL: put_library_type("t_dec_type"); return;
    case T_BIG: put_library_type("t_big_type"); return;
    case T_WATCH: put_library_type("t_watch_type"); return;
    case T_EVENT: put_library_type("t_event_type"); return;
    }
    for (d = described; d; d = d->next) {
        if (same_shape(d->type, t)) {
            out("(int)y%d", d->number);
            return;
        }
    }
    d = get(sizeof(struct described));
    d->type = t;
    d->number = data_number();
    /* The parts come first, in the text as well as here. */
    to = &row;
    out("static int y%d[] = { (int)%r, (int)%r, ", d->number, shows(t), compares(t));
    if (t->kind == T_TUPLE) {
        out("(int)y%d_parts };\n", d->number);
        for (struct types *l = t->list; l; l = l->next) {
            d->next = NULL;
        }
        {
            struct buffer parts = { NULL, 0, 0 };
            to = &parts;
            out("static int y%d_parts[] = { ", d->number);
            for (struct types *l = t->list; l; l = l->next) {
                put_type(l->type);
                out(", ");
            }
            out("0 };\n%s", "");
            parts.at[parts.length] = 0;
            to = &data;
            out("%s", parts.at);
            dos_free(parts.at);
        }
    } else if (t->kind == T_STRUCT) {
        struct buffer parts = { NULL, 0, 0 };
        out("(int)\"%s\", (int)y%d_parts };\n", t->class->name->text, d->number);
        to = &parts;
        out("static int y%d_parts[] = { ", d->number);
        put_struct_parts(t->class);
        to = &data;
        put_buffer(&parts);
        dos_free(parts.at);
    } else if (t->kind == T_PACKED) {
        out("(int)\"%s\", (int)y%d_parts };\n", t->class->name->text, d->number);
        to = &data;
        out("static int y%d_parts[] = { ", d->number);
        for (struct sym *s = t->class->members; s; s = s->below) {
            out("%d, %d, ", s->number, mask_of(s->tree->value));
        }
        out("0, 0 };\n");
    } else {
        if (t->a) {
            put_type(t->a);
        } else {
            out("0");
        }
        out(", ");
        if (t->b && t->kind == T_MAP && !is_a_set(t)) {
            put_type(t->b);
        } else {
            out("0");
        }
        out(" };\n");
    }
    row.at[row.length] = 0;
    to = &data;
    out("%s", row.at);
    to = kept;
    dos_free(row.at);
    d->next = described;
    described = d;
    out("(int)y%d", d->number);
}

/* --- methods and their places --- */

static struct sym *first_of(struct sym *s)
{
    struct sym *first = s;
    for (struct class *p = s->class->parent; p; p = p->parent) {
        struct sym *old = own_member(p, s->name);
        if (old) {
            first = old;
        }
    }
    return first;
}

static void number_class(struct class *c)
{
    if (c->numbered) {
        return;
    }
    c->numbered = 1;
    if (c->parent) {
        number_class(c->parent);
        c->slots = c->parent->slots;
    }
    for (struct sym *s = c->members; s; s = s->below) {
        if (s->from == s && s->slot) {
            s->slot = ++c->slots;
        }
    }
}

void number_methods(void)
{
    for (struct class *c = classes; c; c = c->next) {
        for (struct sym *s = c->members; s && c->kind != C_ROW; s = s->below) {
            if (s->kind == S_METHOD || s->kind == S_PROP) {
                s->from = first_of(s);
                if (s->from != s) {
                    s->from->slot = 1;
                }
            }
        }
    }
    for (struct class *c = classes; c; c = c->next) {
        number_class(c);
    }
}

int in_table(struct sym *s)
{
    return s->from ? s->from->slot : 0;
}

int place_in_role(struct sym *method)
{
    int i = 0;
    for (struct sym *s = method->class->members; s != method; s = s->below) {
        i++;
    }
    return i;
}

/* --- classes --- */

static struct class *writing;

static void put_fields(struct class *c)
{
    if (c->parent) {
        put_fields(c->parent);
    }
    for (struct sym *s = c->members; s; s = s->below) {
        if (s->kind == S_FIELD) {
            out(" int %c_;", s->name);
        }
    }
}

static int count_fields(struct class *c)
{
    int count = c->parent ? count_fields(c->parent) : 1;
    for (struct sym *s = c->members; s; s = s->below) {
        count += s->kind == S_FIELD;
    }
    return count;
}

static void init_body(struct fun *f)
{
    struct class *c = writing;
    if (c->parent) {
        put_line("i_%c(self_);", c->parent->name);
    }
    for (struct sym *s = c->members; s; s = s->below) {
        if (s->kind != S_FIELD) {
            continue;
        }
        if (s->tree->a) {
            put_line("((struct c_%c *)self_)->%c_ = %v;", c->name, s->name, s->tree->a);
        } else if (s->type->kind == T_MAYBE && nothing_of(s->type)) {
            put_line("((struct c_%c *)self_)->%c_ = %d;", c->name, s->name, nothing_of(s->type));
        }
    }
    put_line("return 0;");
}

/* Methods that a child replaced, from the first parent on; each class has all of them. */
static void put_methods(struct class *c, struct class *of)
{
    if (c->parent) {
        put_methods(c->parent, of);
    }
    for (struct sym *s = c->members; s; s = s->below) {
        if (s->from == s && s->slot) {
            struct sym *mine = member(of, s->name);
            out(", (int)%f", method_fun(mine, mine->at));
        }
    }
}

static int put_role_tables(struct class *c, struct class *of, int number)
{
    if (c->parent) {
        number = put_role_tables(c->parent, of, number);
    }
    for (struct classes *r = c->roles; r; r = r->next) {
        out("static int k_%c_%d[] = { ", of->name, ++number);
        for (struct sym *s = r->class->members; s; s = s->below) {
            struct sym *mine = member(of, s->name);
            out("(int)%f, ", method_fun(mine, mine->at));
        }
        out("0 };\n");
    }
    return number;
}

static int put_roles(struct class *c, struct class *of, int number)
{
    if (c->parent) {
        number = put_roles(c->parent, of, number);
    }
    for (struct classes *r = c->roles; r; r = r->next) {
        out("%d, (int)k_%c_%d, ", r->class->number, of->name, ++number);
    }
    return number;
}

/* fun text() -> text says how an object is printed, fun <=>(other) how it is compared. */
static void put_special(struct class *c, const char *name)
{
    struct sym *s = c->kind != C_ROW ? member(c, name_of(name)) : NULL;
    int args = 0;
    if (s && (s->kind == S_METHOD || s->kind == S_PROP) && !s->tree->value) {
        struct fun *f = method_fun(s, s->at);
        for (struct types *t = f->args; t; t = t->next) {
            args++;
        }
        if (name[0] == '<' ? args == 1 : args == 0 && f->result->kind == T_TEXT) {
            out(", (int)%f", f);
            return;
        }
    }
    out(", 0");
}

void put_class(struct class *c)
{
    struct buffer *kept = to;
    struct sym *maker;
    int count = 0;
    if (c->used == 3) {
        return;
    }
    c->used = 3;
    if (c->kind == C_ROLE || c->kind == C_PACKED) {
        return;
    }
    if (c->parent) {
        put_class(c->parent);
    }
    maker = maker_of(c);
    to = &heads;
    out("struct c_%c { int class;", c->name);
    put_fields(c);
    out(" };\nint i_%c();\nint n_%c();\n", c->name, c->name);
    to = &data;
    put_role_tables(c, c, 0);
    if (is_plain(c)) {
        struct buffer row = { NULL, 0, 0 };
        to = &row;                         /* the types may write something of their own first */
        for (struct sym *s = c->members; s; s = s->below) {
            out("%t, ", s->type);
        }
        out("0 };\n");
        out("%s", "");
        row.at[row.length] = 0;
        to = &data;
        out("static int k_%c_fields[] = { %s", c->name, row.at);
        dos_free(row.at);
    }
    out("static int k_%c_roles[] = { ", c->name);
    put_roles(c, c, 0);
    out("0 };\nstatic int k_%c[] = { (int)\"%s\", ", c->name, c->name->text);
    if (c->parent) {
        out("(int)k_%c", c->parent->name);
    } else {
        out("0");
    }
    out(", (int)k_%c_roles", c->name);
    put_special(c, "text");
    put_special(c, "<=>");
    out(is_plain(c) ? ", %d, (int)k_%c_fields" : ", %d, 0", 2 * count_fields(c), c->name);
    put_methods(c, c);
    out(" };\n");
    debug_class(c);
    to = kept;
    writing = c;
    if (c->kind == C_CLASS) {
        out("int i_%c(int self_)\n{\n", c->name);
        put_class_function(c, init_body);
    }
    if (c->kind == C_CHOICE) {
        return;                            /* nobody makes one: only its cases */
    }
    out("int n_%c(", c->name);
    if (is_plain(c)) {
        for (struct sym *s = c->members; s; s = s->below) {
            count++;
            out(count > 1 ? ", int a%d" : "int a%d", count);
        }
    } else if (maker) {
        for (struct node *p = maker->tree->a; p; p = p->next) {
            count++;
            out(count > 1 ? ", int a%d" : "int a%d", count);
        }
    }
    out(count ? ", int line" : "int line");
    out(")\n{\n    int self = %r(%d, k_%c, line);\n", "t_object", 2 * count_fields(c), c->name);
    if (is_plain(c)) {
        int i = 0;
        for (struct sym *s = c->members; s; s = s->below) {
            out("    ((struct c_%c *)self)->%c_ = a%d;\n", c->name, s->name, ++i);
        }
    } else {
        out("    i_%c(self);\n", c->name);
        if (maker) {
            out("    %f(self", method_fun(maker, maker->at));
            for (int i = 1; i <= count; i++) {
                out(", a%d", i);
            }
            out(");\n");
        }
    }
    put_watched_class(c, "self", 0);
    put_new_object(c, "self", "    ", ";\n");
    out("    return self;\n}\n\n");
}
