/* class.c - classes with their parents and roles, packed records, and the rows of tables. */
#include "tct.h"

struct class *classes;                 /* the newest first */
static struct class *newest;           /* the last one in the list, as soon as check_classes() has turned it round */
static int role_count;

int is_plain(struct class *c)
{
    return c->kind == C_ROW || c->kind == C_CHOICE || c->kind == C_CASE;
}

struct class *class_new(int kind, struct name *name, struct node *tree)
{
    struct class *c = get(sizeof(struct class));
    c->kind = kind;
    c->name = name;
    c->tree = tree;
    if (kind == C_ROW || strchr(name->text, ' ')) {
        c->sym = get(sizeof(struct sym));      /* the name belongs to the list, see declare_globals; or it is "Stack of int" */
        c->sym->kind = S_CLASS;
        c->sym->name = name;
        c->sym->at = tree->at;
    } else {
        c->sym = declare(S_CLASS, name, tree->at);
    }
    c->sym->class = c;
    c->sym->tree = tree;
    if (kind == C_ROLE) {
        c->number = ++role_count;
    }
    if (kind == C_GENERIC) {
        return c;                      /* only a pattern */
    }
    if (newest) {
        newest->next = c;              /* check_classes() will come to it */
        newest = c;
        return c;
    }
    c->next = classes;
    classes = c;
    return c;
}

struct sym *own_member(struct class *c, struct name *name)
{
    for (struct sym *s = c->members; s; s = s->below) {
        if (s->name == name) {
            return s;
        }
    }
    return NULL;
}

struct sym *member(struct class *c, struct name *name)
{
    struct sym *s;
    prepare_class(c);
    for (struct class *p = c; p; p = p->parent) {
        s = own_member(p, name);
        if (s) {
            return s;
        }
    }
    for (struct class *p = c; p; p = p->parent) {
        for (struct classes *r = p->roles; r; r = r->next) {
            s = own_member(r->class, name);
            if (s) {
                return s;
            }
        }
    }
    return NULL;
}

int is_child(struct class *c, struct class *of)
{
    prepare_class(c);
    for (; c; c = c->parent) {
        if (c == of) {
            return 1;
        }
        for (struct classes *r = c->roles; r; r = r->next) {
            if (r->class == of) {
                return 1;
            }
        }
    }
    return 0;
}

struct sym *maker_of(struct class *c)
{
    prepare_class(c);
    while (c && c->maker == NULL) {
        c = c->parent;
    }
    return c ? c->maker : NULL;
}

/* --- members --- */

/* A class behind `is` or `with`. */
static struct class *class_from(struct node *n, int role)
{
    struct sym *s = n->kind == N_T_NAME ? n->name->sym : NULL;
    if (n->kind == N_T_OF && !role) {
        struct type *t = type_from(n);
        return t->kind == T_ERROR ? NULL : t->class;
    }
    if (s && s->kind == S_CLASS && s->class->kind == C_GENERIC) {
        error(n->at, "%n needs its types: %n of int", n->name, n->name);
        return NULL;
    }
    if (s == NULL || s->kind != S_CLASS || s->class->kind != (role ? C_ROLE : C_CLASS)) {
        if (s && s->kind == S_CLASS && s->class->kind == C_ROLE) {
            error(n->at, "%n is a role; it stands behind 'with'", n->name);
        } else if (n->name) {
            error(n->at, role ? "there is no role %n" : "there is no class %n", n->name);
        } else {
            error(n->at, role ? "a role is needed here" : "a class is needed here");
        }
        return NULL;
    }
    return s->class;
}

struct classes *with_class(struct classes *list, struct class *c)
{
    struct classes *one = get(sizeof(struct classes));
    struct classes *last = list;
    one->class = c;
    if (list == NULL) {
        return one;
    }
    while (last->next) {
        last = last->next;
    }
    last->next = one;
    return list;
}

void add_case(struct class *choice, struct class *one)
{
    one->parent = choice;
    choice->children = with_class(choice->children, one);
}

static struct sym *add_member(struct class *c, struct node *n)
{
    struct sym *s = own_member(c, n->name);
    if (s) {
        error(n->at, "%n is there already, in line %d", n->name, LINE_OF(s->at));
    }
    s = get(sizeof(struct sym));
    s->name = n->name;
    s->at = n->at;
    s->tree = n;
    s->class = c;
    s->hidden = n->high;
    s->kind = n->kind == N_FIELD ? S_FIELD : n->kind == N_PROP ? S_PROP : n->kind == N_EVENT ? S_EVENT : S_METHOD;
    s->constant = n->kind == N_FIELD && n->op != K_VAR;
    if (n->kind == N_NEW) {
        if (c->maker) {
            error(n->at, "this class has a 'new' already, in line %d", LINE_OF(c->maker->at));
        }
        c->maker = s;
        return s;
    }
    if (c->last) {
        c->last->below = s;
    } else {
        c->members = s;
    }
    c->last = s;
    return s;
}

void prepare_class(struct class *c)
{
    int trits = 0;
    if (c->state) {
        return;
    }
    c->state = 1;
    if (c->tree->b) {
        c->parent = class_from(c->tree->b, 0);
        if (c->parent) {
            prepare_class(c->parent);
            for (struct class *p = c->parent; p; p = p->parent) {
                if (p == c || p->state == 1) {
                    error(c->tree->at, "%n is its own parent", c->name);
                    c->parent = NULL;
                    break;
                }
            }
        }
        if (c->parent) {
            c->parent->children = with_class(c->parent->children, c);
        }
    }
    for (struct node *n = c->tree->c; n; n = n->next) {
        struct class *role = class_from(n, 1);
        if (role) {
            prepare_class(role);
            c->roles = with_class(c->roles, role);
        }
    }
    for (struct node *n = c->tree->a; n; n = n->next) {
        struct sym *s = add_member(c, n);
        if (c->kind == C_PACKED) {
            trits += n->value;
        }
        if (n->kind == N_FIELD && c->parent) {
            struct sym *before = member(c->parent, n->name);
            if (before) {
                error(n->at, "%n has a member %n already, in line %d", before->class->name, n->name, LINE_OF(before->at));
            }
        }
        s->type = NULL;
    }
    c->trits = trits;
    if (trits > 18) {
        error(c->tree->at, "%n needs %d trits, and a word has 18", c->name, trits);
    }
    for (struct sym *s = c->members; s && c->kind == C_PACKED; s = s->below) {
        trits -= s->tree->value;
        s->number = trits;             /* how far it is from the right end: the first field stands on the left */
        s->type = s->tree->value == 1 ? &t_trit : s->tree->value <= 9 ? &t_tryte : &t_int;
        s->constant = 0;
    }
    c->init = get(sizeof(struct fun)); /* not in the list of functions: put_class writes it */
    c->init->kind = F_NEW;
    c->init->class = c;
    c->init->tree = c->tree;
    c->init->result = &t_none;
    c->state = 2;
}

/* --- fields and properties --- */

/* The value of a field is looked at as if it stood in a function of the class. */
static struct type *check_first_value(struct sym *s, struct type *as)
{
    struct left *kept = scope_leave();
    struct fun *outer = here;
    struct class *outer_class = inside;
    struct type *t;
    here = s->class->init;
    inside = s->class;
    declare_variable(name_of("self"), object_of(s->class), 1, s->at);
    if (as) {
        check_as(&s->tree->a, as, s->name->text);
        t = as;
    } else {
        t = check_plain(&s->tree->a);
    }
    here = outer;
    inside = outer_class;
    scope_return(kept);
    return t;
}

/* The values in a column of a table have one type. */
static struct type *column_type(struct sym *s)
{
    struct type *t = NULL;
    int column = 0;
    for (struct sym *m = s->class->members; m != s; m = m->below) {
        column++;
    }
    for (struct node *row = s->class->tree->d->a; row; row = row->next) {
        struct node **p = &row->a;
        struct type *one;
        struct type *both;
        for (int i = 0; i < column; i++) {
            p = &(*p)->next;
        }
        one = check_plain(p);
        both = t ? common(t, one) : one;
        if (both == NULL) {
            error((*p)->at, "the values in a column have one type: %n was %t, and here it is %t", s->name, t, one);
            return &t_error;
        }
        t = both;
    }
    if (t == NULL) {
        error(s->class->tree->at, "this table has no rows");
        return &t_error;
    }
    if (t->kind == T_NOTHING) {
        error(s->at, "nothing says what else can be in the column %n", s->name);
        return &t_error;
    }
    return t;
}

struct type *field_type(struct sym *s)
{
    if (s->type) {
        return real_type(s->type);
    }
    if (s->state) {
        error(s->at, "the type of %n depends on itself; write its type", s->name);
        return &t_error;
    }
    s->state = 1;
    if (s->tree->b) {
        s->type = type_from(s->tree->b);
    } else if (s->class->kind == C_ROW) {
        s->type = column_type(s);
    } else {
        s->type = check_first_value(s, NULL);
        if (s->type->kind == T_NOTHING) {
            error(s->at, "nothing does not say what else %n can be; write its type: %n: text? = nothing", s->name, s->name);
            s->type = &t_error;
        } else if (s->type->kind == T_RANGE) {
            s->type = list_of(&t_int);
        }
    }
    s->state = 0;
    return real_type(s->type);
}

struct fun *method_fun(struct sym *s, int at)
{
    struct types *args = NULL;
    if (s->instances) {
        struct fun *f = s->instances;
        return instance(s, f->args, at);
    }
    for (struct node *p = s->tree->a; p && s->kind != S_PROP; p = p->next) {
        struct sym *field = s->tree->kind == N_NEW ? member(s->class, p->name) : NULL;
        struct type *t = p->a ? type_from(p->a) : NULL;
        if (field && field->kind == S_FIELD) {
            p->op = 1;                     /* sets it */
            if (t && fits(t, field_type(field)) != 1) {
                error(p->at, "the argument %n sets the field %n, which is %t and not %t", p->name, p->name, field_type(field), t);
            }
            t = field_type(field);
        } else if (t == NULL) {
            error(p->at, "the argument %n needs a type: %n: int", p->name, p->name);
            t = &t_error;
        }
        args = types_add(args, t);
    }
    return instance(s, args, at);
}

struct type *prop_type(struct sym *s, int at)
{
    struct type *t = method_fun(s, at)->result;
    if (t && t->kind == T_NONE) {
        error(at, "%n has no value", s->name);
        return &t_error;
    }
    return t ? real_type(t) : &t_error;
}

/* --- rules --- */

static int same_args(struct types *a, struct types *b)
{
    while (a && b && same(a->type, b->type)) {
        a = a->next;
        b = b->next;
    }
    return a == NULL && b == NULL;
}

/* A method takes the place of another one: it has to look the same from outside. */
static void check_replaces(struct sym *s, struct sym *old)
{
    struct fun *f;
    struct fun *g;
    if (s->kind != old->kind) {
        error(s->at, "%n is something else in %n, line %d", s->name, old->class->name, LINE_OF(old->at));
        return;
    }
    f = method_fun(s, s->at);
    g = method_fun(old, s->at);
    if (!same_args(f->args, g->args)) {
        error(s->at, "%n has other arguments in %n, line %d", s->name, old->class->name, LINE_OF(old->at));
    } else if (f->result->kind != g->result->kind && (f->result->kind == T_NONE || g->result->kind == T_NONE)
               || fits(f->result, g->result) != 1) {
        error(s->at, "%n gives %t here, and %t in %n, line %d", s->name, f->result, g->result, old->class->name, LINE_OF(old->at));
    }
}

/* Does the body of new give this field a value, at least somewhere? */
static int sets_field(struct node *s, struct name *name)
{
    for (; s; s = s->next) {
        if (s->kind == N_ASSIGN && s->a->kind == N_MEMBER && s->a->a->kind == N_SELF && s->a->name == name) {
            return 1;
        }
        if (s->kind == N_IF) {
            for (struct node *arm = s->a; arm; arm = arm->next) {
                if (sets_field(arm->b, name)) {
                    return 1;
                }
            }
            if (sets_field(s->c, name) || sets_field(s->d, name)) {
                return 1;
            }
        }
        if (s->kind == N_TRY && (sets_field(s->a, name) || s->op < 2 && sets_field(s->b, name) || sets_field(s->c, name))) {
            return 1;
        }
        if (s->kind == N_MATCH) {
            for (struct node *arm = s->b; arm; arm = arm->next) {
                if (sets_field(arm->b, name)) {
                    return 1;
                }
            }
        }
    }
    return 0;
}

static int calls_parent(struct node *s)
{
    for (; s; s = s->next) {
        if (s->kind == N_DO && s->a->kind == N_CALL && s->a->a->kind == N_MEMBER && s->a->a->a->kind == N_SUPER
            && strcmp(s->a->a->name->text, "new") == 0) {
            return 1;
        }
    }
    return 0;
}

/* Every field has a value when `new` is through. */
static void check_fields(struct class *c)
{
    struct sym *maker = maker_of(c);
    struct class *from = c;
    if (maker) {
        method_fun(maker, maker->at);
    }
    if (maker && maker->class != c) {
        from = maker->class;           /* the new of the parent has seen to the fields up to there */
    }
    for (struct class *p = c; p; p = p->parent) {
        if (p == from && p != c || p != c && maker && maker->class == c && calls_parent(maker->tree->b)) {
            break;
        }
        for (struct sym *s = p->members; s; s = s->below) {
            int set = 0;
            if (s->kind != S_FIELD || s->tree->a || field_type(s)->kind == T_MAYBE || s->type->kind == T_WATCH || s->type->kind == T_ERROR) {
                continue;
            }
            if (maker && maker->class == c) {
                for (struct node *a = maker->tree->a; a; a = a->next) {
                    set |= a->op && a->name == s->name;
                }
                set |= sets_field(maker->tree->b, s->name);
            }
            if (!set) {
                error(p == c ? s->at : maker && maker->class == c ? maker->at : c->tree->at,
                      "%n has no value: write one behind =, or let new(%n) set it", s->name, s->name);
            }
        }
    }
}

static void check_class(struct class *c)
{
    for (struct sym *s = c->members; s; s = s->below) {
        note_class(c);                 /* each time: other functions were checked meanwhile */
        if (s->kind == S_FIELD) {
            struct type *t = field_type(s);
            if (s->tree->a && c->kind == C_CLASS) {
                check_first_value(s, t);
            }
            if (!known(t) && t->kind != T_ERROR) {
                error(s->at, "the type of %n is not known: nothing says what is in it; write %n: list of int, or whatever it is",
                      s->name, s->name);
            }
            continue;
        }
        if (s->kind == S_METHOD || s->kind == S_PROP) {
            method_fun(s, s->at);
            if (c->parent) {
                struct sym *old = member(c->parent, s->name);
                if (old && old->hidden) {
                    error(s->at, "%n is hidden inside of %n and cannot be replaced; take another name", s->name, old->class->name);
                } else if (old && old->class->kind == C_CLASS) {
                    check_replaces(s, old);
                }
            }
        }
    }
    for (struct classes *r = c->roles; r; r = r->next) {
        for (struct sym *s = r->class->members; s; s = s->below) {
            struct sym *mine = member(c, s->name);
            if (mine->class->kind == C_ROLE) {
                if (mine->tree->value) {
                    error(c->tree->at, "%n has the role %n, and so it needs fun %n", c->name, r->class->name, s->name);
                }
            } else {
                check_replaces(mine, s);
            }
        }
    }
    if (c->kind == C_CLASS) {
        note_class(c);
        check_fields(c);
    }
    note_call(NULL);
}

/* What messages about "Stack of int" say beside their line. */
void note_class(struct class *c)
{
    static char note[300];
    if (c && c->pattern) {
        sprintf(note, " (in %s, as line %d has it)", c->name->text, LINE_OF(c->made_at));
        note_call(note);
    } else {
        note_call(NULL);
    }
}

void check_classes(void)
{
    /* Those that stand first come first. */
    struct class *turned = NULL;
    while (classes) {
        struct class *next = classes->next;
        classes->next = turned;
        turned = classes;
        classes = next;
    }
    classes = turned;
    newest = classes;
    while (newest && newest->next) {
        newest = newest->next;
    }
    for (struct class *c = classes; c; c = c->next) {
        prepare_class(c);
        check_class(c);
    }
}
