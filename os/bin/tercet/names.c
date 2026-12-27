/* names.c - what names mean, and functions as things that are made from the source. */
#include "tct.h"

struct fun *here;
struct class *inside;
struct fun *funs;
struct sym *globals;

static struct fun *last_fun;
static struct sym *variables;          /* all that are declared now, the newest first; those of the program are not here */

struct sym *declare(int kind, struct name *name, int at)
{
    struct sym *s = name->sym;
    if (s && s->fun == NULL) {
        if (FILE_OF(at) == FILE_OF(s->at)) {
            error(at, "%n is there already, in line %d", name, LINE_OF(s->at));
        } else {
            error(at, "%n is there already, in line %d of %s", name, LINE_OF(s->at), file_name[FILE_OF(s->at)]);
        }
    }
    s = get(sizeof(struct sym));
    s->kind = kind;
    s->name = name;
    s->at = at;
    s->outer = name->sym;
    s->constant = 1;
    s->below = globals;
    globals = s;
    name->sym = s;
    return s;
}

/* A variable of the function that is checked now, or of the program when it is declared outside of all blocks. */
struct sym *declare_variable(struct name *name, struct type *type, int constant, int at)
{
    static int numbers;
    struct sym *s = name->sym;
    struct sym *new;
    if (s && s->fun == here) {
        error(at, "%n is there already, in line %d", name, LINE_OF(s->at));
    }
    new = get(sizeof(struct sym));
    new->kind = S_VAR;
    new->name = name;
    new->at = at;
    new->type = type;
    new->now = type;
    new->constant = constant;
    new->fun = here;
    new->depth = block_depth + 1;          /* arguments, and the names of `for`: they belong to the block that begins */
    new->outer = s;
    new->below = variables;
    if (s && s->fun) {
        new->number = ++numbers;       /* two of this name in one C function would hide each other */
    }
    variables = new;
    name->sym = new;
    return new;
}

struct sym *scope_mark(void)
{
    return variables;
}

void scope_end(struct sym *mark)
{
    while (variables != mark) {
        variables->name->sym = variables->outer;
        variables = variables->below;
    }
}

struct know {
    struct know *next;
    struct sym *sym;
    struct type *before;
    struct type *after;
};

struct left {
    struct sym *variables;
    struct know *globals;
};

static struct know *with_known(struct know *list, struct sym *s)
{
    if (s->type && (s->type->kind == T_MAYBE || s->type->kind == T_OBJECT)) {
        struct know *k = get(sizeof(struct know));
        k->sym = s;
        k->before = s->now;
        k->next = list;
        return k;
    }
    return list;
}

struct left *scope_leave(void)
{
    struct left *kept = get(sizeof(struct left));
    kept->variables = variables;
    kept->globals = get(sizeof(struct know));
    for (struct sym *s = globals; s; s = s->below) {
        if (s->now != s->type) {
            kept->globals = with_known(kept->globals, s);
            s->now = s->type;
        }
    }
    scope_end(NULL);
    return kept;
}

static void bring_back(struct sym *s)
{
    struct sym *turned = NULL;
    /* The oldest first: turn the list round, and back while going through it. */
    while (s) {
        struct sym *below = s->below;
        s->below = turned;
        turned = s;
        s = below;
    }
    while (turned) {
        struct sym *next = turned->below;
        turned->below = variables;
        variables = turned;
        turned->name->sym = turned;
        turned = next;
    }
}

void scope_return(struct left *kept)
{
    scope_end(NULL);
    bring_back(kept->variables);
    for (struct know *k = kept->globals; k->sym; k = k->next) {
        k->sym->now = k->before;
    }
}

void forget_changed(void)
{
    for (struct sym *s = globals; s && all_sites; s = s->below) {
        if (!s->constant && s->name->inner_set) {
            s->now = s->type;
        }
    }
}

void forget_globals(void)
{
    for (struct sym *s = globals; s; s = s->below) {
        if (!s->constant) {
            s->now = s->type;
        }
    }
}

void forget_now(void)
{
    for (struct sym *s = variables; s; s = s->below) {
        if (!s->constant) {
            s->now = s->type;
        }
    }
    forget_globals();
}

struct know *know_start(void)
{
    struct know *list = get(sizeof(struct know));          /* never empty, so NULL cannot come out */
    for (struct sym *s = variables; s; s = s->below) {
        list = with_known(list, s);
    }
    for (struct sym *s = globals; s; s = s->below) {
        list = with_known(list, s);
    }
    return list;
}

void know_end(struct know *k, int leaves)
{
    for (; k->sym; k = k->next) {
        if (!leaves) {
            k->after = k->after == NULL || k->after == k->sym->now ? k->sym->now : k->sym->type;
        }
        k->sym->now = k->before;
    }
}

void know_join(struct know *k)
{
    for (; k->sym; k = k->next) {
        k->sym->now = k->after ? k->after : k->before;
    }
}

void know_begin(struct know *k)
{
    for (; k->sym; k = k->next) {
        k->before = k->sym->now;
    }
}

void know_set(struct know *k, struct sym *s)
{
    for (; k->sym; k = k->next) {
        if (k->sym == s) {
            k->before = s->now;
        }
    }
}

/* A variable from the functions around: a function value takes it along, through all functions in between. */
static struct sym *take_along(struct fun *f, struct sym *s)
{
    struct sym *inner;
    struct capture *c;
    if (s->fun == f) {
        return s;
    }
    for (c = f->captures; c; c = c->next) {
        if (c->outer == s) {
            return c->inner;
        }
    }
    s = take_along(f->outer, s);
    for (c = f->captures; c; c = c->next) {
        if (c->outer == s) {
            return c->inner;
        }
    }
    inner = get(sizeof(struct sym));
    *inner = *s;
    inner->fun = f;
    inner->from = s;
    inner->type = s->type;
    inner->now = s->constant ? s->now : s->type;
    inner->boxed = 0;
    c = get(sizeof(struct capture));
    c->outer = s;
    c->inner = inner;
    c->next = f->captures;
    f->captures = c;
    if (!s->constant && f->kind != F_EACH) {
        for (; s; s = s->from) {
            s->boxed = 1;              /* both sides see what the other one changes */
            s->now = s->type;
        }
        inner->boxed = 1;
    }
    return inner;
}

struct sym *find(struct name *name)
{
    struct sym *s = name->sym;
    if (s && s->fun && s->fun != here) {
        return take_along(here, s);
    }
    if (s && s->hidden && here && FILE_OF(s->at) != FILE_OF(here->tree ? here->tree->at : s->at)) {
        return NULL;
    }
    return s;
}

/* One letter more, less or different, or two exchanged? */
static int nearly(struct name *a, struct name *b)
{
    int i = 0;
    int from_end = 0;
    int least = a->length < b->length ? a->length : b->length;
    if (stricmp(a->text, b->text) == 0) {
        return 1;
    }
    if (least < 3 || a->length - b->length > 1 || b->length - a->length > 1) {
        return 0;
    }
    while (i < least && a->text[i] == b->text[i]) {
        i++;
    }
    while (from_end < least - i && a->text[a->length - 1 - from_end] == b->text[b->length - 1 - from_end]) {
        from_end++;
    }
    if (a->length == b->length && i + from_end == least - 2) {
        return a->text[i] == b->text[i + 1] && a->text[i + 1] == b->text[i];
    }
    return i + from_end >= (a->length > b->length ? a->length : b->length) - 1;
}

struct name *near_name(struct name *name)
{
    struct sym *s;
    for (s = variables; s; s = s->below) {
        if (nearly(name, s->name)) {
            return s->name;
        }
    }
    for (struct class *in = inside; in; in = in->parent) {
        for (s = in->members; s; s = s->below) {
            if (nearly(name, s->name)) {
                return s->name;
            }
        }
    }
    return near_known(name, nearly);
}

/* --- functions --- */

struct fun *fun_new(int kind, struct sym *sym, struct node *tree)
{
    struct fun *f = get(sizeof(struct fun));
    f->kind = kind;
    f->sym = sym;
    f->tree = tree;
    if (last_fun) {
        last_fun->next = f;
    } else {
        funs = f;
    }
    last_fun = f;
    return f;
}

void note_use(struct sym *sym, struct fun *fun, int at, int system)
{
    struct use *u;
    for (u = here->uses; u; u = u->next) {
        if (u->sym == sym && u->fun == fun && u->system == system && here->kind != F_PROGRAM) {
            return;
        }
    }
    u = get(sizeof(struct use));
    u->sym = sym;
    u->fun = fun;
    u->system = system;
    u->at = at;
    u->next = here->uses;
    here->uses = u;
}
