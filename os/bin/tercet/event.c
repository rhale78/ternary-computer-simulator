/* event.c - on data(o) as Order: all objects of a type are watched, not one variable. The reaction gets an event, a value
   with parts: o.value, o.how ...

   Here an assignment does not only say that something has changed. It tells the library which object, which field, and what
   was there before; that waits in a queue until the statement is over. Only assignments that can concern the type do so. */
#include "tct.h"

int data_used;                         /* there is such a watch */
int exit_used;
int input_used;
int output_used;
int at_used;
int serial_used;

/* The parts of each kind of event. type: NULL is that of the value, or text for what an object had in a field */
static const struct {
    int kind;
    char *name;
    int place;                         /* word of struct t_event */
    struct type *type;
    char maybe;
    char *from;                        /* E_INPUT: letters of the devices that have it, NULL: all */
} parts[] = {
    { E_DATA, "value", 2, NULL, 0 }, { E_DATA, "how", 3, &t_text, 0 }, { E_DATA, "name", 4, &t_text, 1 },
    { E_DATA, "member", 5, &t_text, 1 }, { E_DATA, "old", 6, NULL, 1 }, { E_DATA, "new", 7, NULL, 1 },
    { E_DATA, "line", 11, &t_int, 0 },
    { E_ACCESS, "how", 3, &t_text, 0 }, { E_ACCESS, "line", 11, &t_int, 0 }, { E_ACCESS, "value", 2, NULL, 0 }, { E_ACCESS, "old", 6, NULL, 0 },
    { E_STATE, "how", 3, &t_text, 0 }, { E_STATE, "line", 11, &t_int, 0 }, { E_STATE, "value", 2, NULL, 0 }, { E_STATE, "old", 6, NULL, 0 },
    { E_ITEM, "how", 3, &t_text, 0 }, { E_ITEM, "line", 11, &t_int, 0 }, { E_ITEM, "value", 2, NULL, 0 }, { E_ITEM, "place", 4, NULL, 0 },
    { E_REGION, "how", 3, &t_text, 0 }, { E_REGION, "line", 11, &t_int, 0 }, { E_REGION, "value", 2, NULL, 0 }, { E_REGION, "place", 4, &t_int, 0 },
    { E_REGION, "by", 5, &t_text, 0 }, { E_REGION, "more", 6, &t_truth, 0 },
    { E_ERROR, "text", 2, &t_text, 0 }, { E_ERROR, "line", 6, &t_int, 0 }, { E_ERROR, "kind", 3, &t_text, 0 },
    { E_ERROR, "code", 7, &t_int, 0 },
    { E_INPUT, "text", 2, &t_text, 0, "kifnr" }, { E_INPUT, "device", 3, &t_text, 0 }, { E_INPUT, "station", 4, &t_int, 0, "n" },
    { E_INPUT, "pin", 4, &t_int, 0, "p" }, { E_INPUT, "level", 5, &t_trit, 0, "p" }, { E_INPUT, "x", 4, &t_int, 0, "mM" },
    { E_INPUT, "y", 5, &t_int, 0, "mM" }, { E_INPUT, "button", 6, &t_int, 0, "mM" }, { E_INPUT, "wheel", 7, &t_int, 0, "mM" },
};
#define PARTS (sizeof(parts) / sizeof(parts[0]))

struct type *event_of(int kind, struct type *value)
{
    struct type *t = type_new(T_EVENT, value, NULL);
    t->event = kind;
    return t;
}

static int comes_from(struct node *devices, char *letters)
{
    for (struct node *d = devices; d; d = d->next) {
        if (strchr(letters, d->op) || d->op == 'a' && strchr("km", *letters)) {
            return 1;
        }
    }
    return 0;
}

struct type *check_event_part(struct node *n, struct type *t)
{
    char all[120];
    int plain = t->a && !takes_all(t->a);
    all[0] = 0;
    for (int i = 0; i < PARTS; i++) {
        if (parts[i].kind != t->event || parts[i].from && !comes_from(t->from, parts[i].from)) {
            continue;
        }
        if (strcmp(parts[i].name, n->name->text) == 0) {
            n->sym = NULL;
            n->value = i;
            if (parts[i].type) {
                return parts[i].maybe ? maybe_of(parts[i].type) : parts[i].type;
            }
            if (t->event >= E_ACCESS) {
                return parts[i].place == 4 ? t->b : parts[i].place == 2 || real_type(t->a)->kind == T_MAYBE ? t->a : maybe_of(t->a);
            }
            return parts[i].place == 2 || plain ? t->a : maybe_of(&t_text);
        }
        strcat(all, all[0] ? ", " : "");
        strcat(all, parts[i].name);
    }
    error(n->at, "the event has no %n; there is %s", n->name, all);
    return &t_error;
}

void put_event_part(struct node *n)
{
    int place = parts[n->value].place;
    struct type *t = real_type(n->a->type);
    if (place == 4 && t->event == E_DATA) {
        out("%r(%v)", "t_event_name", n->a);
    } else if (t->event == E_DATA && place >= 6 && place < 11 && takes_all(t->a)) {
        out("%r(%v, %d)", "t_event_text", n->a, place - 6);
    } else if (t->event >= E_ACCESS && t->event != E_REGION && place == 6) {
        struct type *old = real_type(t->a)->kind == T_MAYBE ? real_type(t->a) : maybe_of(t->a);
        out("%r(%v, %d, %d)", "t_event_old", n->a, nothing_of(old), real_type(t->a)->kind != T_MAYBE && is_boxed(old));
    } else {
        out("((int *)%v)[%d]", n->a, place);
    }
}

/* Objects are watched wherever they are. Of numbers and texts there are too many: they need names. */
int takes_all(struct type *t)
{
    t = real_type(t);
    return t->kind == T_OBJECT || t->kind == T_PACKED || t->kind == T_ERROR;
}

/* Can an object of one class be one of the other, too? */
int related(struct class *a, struct class *b)
{
    if (is_child(a, b) || is_child(b, a)) {
        return 1;
    }
    for (struct class *c = classes; c; c = c->next) {
        if ((a->kind == C_ROLE || b->kind == C_ROLE) && is_child(c, a) && is_child(c, b)) {
            return 1;
        }
    }
    return 0;
}

static int accepts(struct type *watched, struct type *t)
{
    watched = real_type(watched);
    t = real_type(t);
    if (watched->kind == T_OBJECT) {
        if (t->kind == T_MAYBE) {
            t = real_type(t->a);
        }
        return t->kind == T_OBJECT && related(t->class, watched->class);
    }
    return t->kind == watched->kind && same(t, watched);
}

/* --- checking --- */

/* on data(o) as Type named x, y where condition: n->e is the type, n->e->next the names. */
struct type *check_data(struct node *n, struct site *s)
{
    struct type *t = type_from(n->e);
    data_used = 1;
    if (t->kind == T_ERROR) {
        s->dead = 1;
        return t;
    }
    s->type = t;
    s->kinds = KINDS(n);
    if (s->kinds) {
        if (t->kind != T_OBJECT || t->class->kind != C_CLASS && t->class->kind != C_ROLE) {
            error(n->at, "this needs a class or a role, found %t", t);
            s->dead = 1;
        } else if (s->kinds >= KIND_REF) {
            error(n->at, "for all objects of a type there is read, write, access, created and erased");
        }
        system_used |= HAS(s->kinds, KIND_ERASED);         /* the collector finds something: told at the next look */
        return t;
    }
    if (n->e->next == NULL && !takes_all(t)) {
        error(n->at, "there are too many values of the type %t to watch them all; name variables: on data(%n) as %t named x, y", t,
              n->b->a->name, t);
    }
    for (struct node *v = n->e->next; v; v = v->next) {
        struct sym *x = find(v->name);
        if (x == NULL) {
            struct name *near = near_name(v->name);
            if (near) {
                warning(n->at, "nothing is ever called '%n'. Did you mean '%n'?", v->name, near);
            } else {
                warning(n->at, "nothing is ever called '%n'", v->name);
            }
        } else if (x->kind != S_VAR || x->fun || is_live(x)) {
            error(n->at, "'named' takes variables of the program, and %n is %s", v->name,
                  x->kind != S_VAR ? "none" : x->fun ? "one of a function" : "live");
        } else {
            struct type *found = x->type ? x->type : early_type(x, n->at);
            if (!accepts(t, found) && found->kind != T_ERROR) {
                error(n->at, "%n is %t, not %t", v->name, found, t);
            }
            v->sym = x;
            x->used = 1;
        }
    }
    return t;
}

/* Objects under construction are not told about. A field says when they are done. */
void plan_data(void)
{
    struct name *made = name_of("made__");
    if (!data_used) {
        return;
    }
    for (struct class *c = classes; c; c = c->next) {
        struct class *top = c;
        int wanted = 0;
        if (c->kind != C_CLASS) {
            continue;
        }
        for (struct site *s = all_sites; s; s = s->next) {
            wanted |= is_data(s) && s->type->kind == T_OBJECT && related(c, s->type->class);
        }
        while (top->parent) {
            top = top->parent;
        }
        if (wanted && own_member(top, made) == NULL) {
            struct node *field = get(sizeof(struct node));
            struct sym *x = get(sizeof(struct sym));
            field->kind = N_FIELD;
            x->kind = S_FIELD;
            x->name = made;
            x->tree = field;
            x->class = top;
            x->type = &t_int;
            if (top->last) {
                top->last->below = x;
            } else {
                top->members = x;
            }
            top->last = x;
        }
    }
}

int is_data(struct site *s)
{
    return !s->dead && s->node->kind == N_ON && s->node->op >= 0 && s->node->op <= W_ONCE && s->node->e;
}

/* --- input, output, keys ... --- */

static const struct {
    char *name;
    char letter;
    char argument;                     /* ( [ or 0 */
    char how;                          /* 0 both, 1 input, 2 output */
} device_names[] = {
    { "keyboard", 'k', 0, 1 }, { "mouse", 'm', 0, 1 }, { "network", 'n', '(', 0 }, { "file", 'f', '(', 0 }, { "input", 'i', 0, 1 },
    { "pin", 'p', '[', 0 }, { "screen", 's', 0, 2 }, { "any", 'a', 0, 0 }, { "serial", 'r', 0, 0 },
};
#define DEVICES (sizeof(device_names) / sizeof(device_names[0]))

struct node *devices(int output)
{
    struct node *list = NULL;
    struct node **last = &list;
    do {
        struct node *d = node(N_ARG);
        int i = 0;
        int open;
        while (i < DEVICES && (tk.kind != K_NAME || strcmp(tk.name->text, device_names[i].name) || device_names[i].how == 2 - output)) {
            i++;
        }
        if (i == DEVICES) {
            fail(output ? "there is no output to %s; there is screen, file(name), network(port), serial, pin[n] and any"
                 : "there is no input from %s; there is keyboard, mouse, network(port), serial, file(name), input, pin[n] and any", found());
        }
        d->op = device_names[i].letter;
        next();
        open = device_names[i].argument;
        if (open) {
            if (tk.kind != (open == '(' ? K_LEFT : K_OPEN)) {
                fail(open == '(' ? "'(' is needed behind '%s', found %s" : "'[' is needed behind '%s', found %s", device_names[i].name, found());
            }
            deeper(1);
            next();
            d->a = expression();
            deeper(-1);
            need(open == '(' ? K_RIGHT : K_CLOSE, "behind the device");
        }
        *last = d;
        last = &d->next;
    } while (took(K_COMMA));
    return list;
}

static void check_control(struct node *d, struct type *t);

/* on key, on input, on output, on exit, on idle, on interrupt(break) */
void check_event_watch(struct node *n, struct site *s, struct site *kept)
{
    struct type *plain = type_new(T_FN, NULL, &t_none);
    s->type = &t_int;
    if (n->b->a) {
        struct type *t = &t_text;
        if (n->op == W_INPUT) {
            if (!strchr("KU", n->e->op)) {
                t = event_of(E_INPUT, NULL);
                t->from = n->e;
            }
        }
        plain->list = types_add(NULL, t);
    }
    if (n->op == W_EXIT) {
        exit_used = 1;
    } else if (n->op == W_OUTPUT) {
        output_used = 1;
    } else {
        system_used = 1;
        input_used |= n->op != W_IDLE;
        for (struct node *d = n->op == W_INPUT ? n->e : NULL; d; d = d->next) {
            serial_used |= d->op == 'r';
        }
    }
    if (n->c) {                            /* what stands in the brackets behind the devices, and a 0 at the end */
        struct node *value;
        check(&n->c, NULL);
        value = n->c->b->a->a;             /* only now: the check may put another node there */
        for (struct node *d = n->e; d; d = d->next, value = value->next) {
            struct type *want;
            if (d->op < 'a') {
                if (value->type) {
                    check_control(d, value->type);
                }
                continue;
            }
            want = d->op == 'f' ? &t_text : &t_int;
            if (value->type && value->type->kind != T_ERROR && fits(value->type, want) != 1) {
                error(d->at, "%s needs %t, found %t", d->op == 'f' ? "file(...)" : d->op == 'p' ? "pin[...]" : "network(...)", want, value->type);
            }
        }
    }
    if (n->a) {
        check(&n->a, plain);
    }
    if (n->name && s->class == NULL) {
        n->sym = new_variable(n, n->name, &t_watch, 1);
    }
    check(&n->b, plain);
}

void put_devices(struct site *s)
{
    out("static int x%d_names[] = { ", s->number);
    for (struct node *d = s->node->e; d; d = d->next) {
        out("%d, ", d->op);
    }
    out("0 };\n");
}

/* --- on more.clicked, on picture.mouse(m) --- */

static const struct { char *name; char letter; char *classes; } control_events[] = {
    { "clicked", 'C', " Button " }, { "changed", 'G', " Check Choice Field List " }, { "entered", 'E', " Field " },
    { "taken", 'T', " List " }, { "mouse", 'M', " Canvas " }, { "key", 'K', " Window " }, { "menu", 'U', " Window " },
    { "closing", 'X', " Window " }, { "resized", 'Z', " Window " },
};
#define CONTROL_EVENTS (sizeof(control_events) / sizeof(control_events[0]))

/* Events of the window itself, which its members name without a place. */
int window_event(const char *name)
{
    for (int i = 5; i < CONTROL_EVENTS; i++) {
        if (strcmp(control_events[i].name, name) == 0) {
            return 1;
        }
    }
    return 0;
}

struct node *control_event(struct node *n, struct node *place, struct node **event)
{
    struct node *d = node_at(N_ARG, n->at);
    int i = 0;
    *event = place->kind == N_MEMBER ? place->e : NULL;
    if (place->kind == N_CALL && place->b && !place->b->next && place->b->kind == N_NAME) {
        *event = node_at(N_PARAM, place->b->at);
        (*event)->name = place->b->name;
        place = place->a;
    }
    while (i < CONTROL_EVENTS && (place->kind != N_MEMBER || strcmp(place->name->text, control_events[i].name))) {
        i++;
    }
    if (i == CONTROL_EVENTS) {
        tk.at = n->at;
        fail("behind 'on' stands a control and what happens to it: clicked, changed, entered, taken, mouse(m), key(k), menu(m), closing or resized");
    }
    if (*event && !strchr("MKU", control_events[i].letter)) {
        tk.at = n->at;
        fail("'%s' brings no value along", control_events[i].name);
    }
    d->op = control_events[i].letter;
    d->a = place->a;
    d->value = i;
    return d;
}

static void check_control(struct node *d, struct type *t)
{
    char classes[60];
    char *p = classes;
    if (t->kind == T_OBJECT) {
        strcpy(classes, control_events[d->value].classes);
        for (p = strtok(classes, " "); p; p = strtok(NULL, " ")) {
            struct sym *s = find(name_of(p));
            if (s && s->kind == S_CLASS && is_child(t->class, s->class)) {
                return;
            }
        }
    }
    if (t->kind != T_ERROR) {
        strcpy(classes, control_events[d->value].classes + 1);
        for (p = classes; *p; p++) {
            if (*p == ' ') {
                *p = p[1] ? '/' : 0;
            }
        }
        error(d->at, "'%s' happens to a %s, and this is a %t", control_events[d->value].name, classes, t);
    }
}

/* --- as C --- */

/* The variable, or the field of an object, in which something changes: a.b[3].c[1] is a.b when the rest is not an object. */
struct node *base_of(struct node *n)
{
    while (n->kind == N_INDEX && real_type(n->a->type)->kind != T_POINTER || n->kind == N_MEMBER && real_type(n->a->type)->kind == T_PACKED) {
        n = n->a;
    }
    return n;
}

static struct sym *variable_of(struct node *n)
{
    struct sym *s = n->kind == N_NAME ? n->sym : NULL;
    while (s && s->from && s->kind == S_VAR) {
        s = s->from;
    }
    return s;
}

static int named(struct site *s, struct sym *x)
{
    if (s->node->e->next == NULL) {
        return 1;
    }
    for (struct node *v = s->node->e->next; v; v = v->next) {
        if (v->sym && v->sym == x) {
            return 1;
        }
    }
    return 0;
}

static struct node *string_of(struct name *name)
{
    struct node *n = get(sizeof(struct node));
    n->kind = N_STRING;
    n->type = &t_text;
    n->text = name->text;
    n->value = strlen(name->text);
    return n;
}

void put_text_value(struct name *name)
{
    out("%v", string_of(name));
}

/* What an assignment has to tell. */
enum { TELL_NOT, TELL_FIELD, TELL_INSIDE, TELL_SET, TELL_WRITE };

static int tells(struct site *s, struct node *target, struct node *base, struct type *value)
{
    if (s->node->kind == N_ON && s->node->op == W_ACCESS && !s->dead) {
        struct sym *x = base->kind == N_MEMBER ? base->sym : variable_of(base);
        return x && x == s->target && HAS(s->kinds, KIND_WRITE) ? TELL_WRITE : TELL_NOT;
    }
    if (!is_data(s) || s->kinds && !HAS(s->kinds, KIND_WRITE)) {
        return TELL_NOT;
    }
    if (base->kind == N_MEMBER && s->type->kind == T_OBJECT && real_type(base->a->type)->kind == T_OBJECT && base->sym
        && related(real_type(base->a->type)->class, s->type->class)) {
        return TELL_FIELD;
    }
    if (s->kinds) {
        return TELL_NOT;
    }
    if (value && accepts(s->type, value)) {
        return named(s, target == base ? variable_of(base) : NULL) ? TELL_SET : TELL_NOT;
    }
    if (target != base && accepts(s->type, base->type)) {
        return named(s, variable_of(base)) ? TELL_INSIDE : TELL_NOT;
    }
    return TELL_NOT;
}

/* One change that is told: made before the change, and written behind it. */
static struct {
    struct node *target;
    struct node *base;
    struct node *object;               /* where the object came from; it is a temporary meanwhile */
    struct node before;
    int holder;                        /* temporaries: the object, */
    int value;
    int old;                           /* what was there; 0: not known, the content of something has changed */
    struct type *type;                 /* of the value; NULL: no new one */
} change;

static const char *ending;

static void set_temp(struct node *n, int number, struct type *t)
{
    struct node *next = n->next;
    memset(n, 0, sizeof(struct node));
    n->kind = N_TEMP;
    n->value = number;
    n->type = t;
    n->next = next;
}

/* if (x1[1] || x2[1]) - does somebody want to know of this assignment at the moment? 0: nobody in the whole program.
   write 0: only the answer. */
int who_tells(struct node *target, int write)
{
    struct node *base = base_of(target);
    int any = 0;
    if (!data_used && !kinds_used) {
        return 0;
    }
    if (base->kind == N_TEMP && base_before) {
        base = base_before;
    }
    for (struct site *s = all_sites; s; s = s->next) {
        if (tells(s, target, base, target->type) != TELL_NOT) {
            if (!write) {
                return 1;
            }
            if (any++ == 0) {
                begin_line();
            }
            out(any > 1 ? " || x%d[1]" : "if (x%d[1]", s->number);
        }
    }
    out(any ? ")" : "");
    return any;
}

struct node *base_before;              /* see put_assign: the real base, while a part of the target stands in a temporary */

/* target gets *value, or (value NULL) something in it changes. after: what stands behind each part. Returns 1 when
   there is something to tell; then *value stands in a temporary, and data_after() has to follow. */
int data_before(struct node *target, struct node *value, int inside_too, const char *after)
{
    int count = 0;
    struct node *base = base_of(target);
    const char *before = "(";
    if (!data_used && !kinds_used) {
        return 0;
    }
    if (base->kind == N_TEMP && base_before) {
        base = base_before;
    }
    keep_quiet(base);
    if (inside_too) {                      /* target is a list that something happens to: a place in it, so to say */
        static struct node place;
        memset(&place, 0, sizeof(place));
        place.kind = N_INDEX;
        place.a = target;
        place.type = value ? value->type : &t_error;
        target = &place;
    }
    change.type = value ? target->type : NULL;
    for (struct site *s = all_sites; s; s = s->next) {
        count += tells(s, target, base, change.type) != TELL_NOT;
    }
    if (count == 0) {
        return 0;
    }
    ending = after;
    change.target = target;
    change.base = base;
    change.object = NULL;
    change.holder = change.value = change.old = 0;
    for (struct site *s = all_sites; s; s = s->next) {
        if (tells(s, target, base, change.type) != TELL_NOT) {
            out("%sx%d[1]", before, s->number);
            before = " || ";
        }
    }
    out(") && %r(%d)%s", "t_ready", count, after);
    if (base->kind == N_MEMBER) {
        change.object = base->a;
        change.before = *base->a;
        change.holder = temporary();
        out("t%d = %v%s", change.holder, base->a, after);
        set_temp(base->a, change.holder, change.before.type);
    }
    if (value) {
        change.value = temporary();
        out("t%d = %v%s", change.value, value, after);
        set_temp(value, change.value, value->type);
        if (target == base) {
            change.old = temporary();
            out("t%d = %v%s", change.old, target, after);
        }
    }
    return 1;
}

void data_after(void)
{
    struct node *base = change.base;
    int direct = base == change.target;
    for (struct site *s = all_sites; s; s = s->next) {
        int what = tells(s, change.target, base, change.type);
        struct node *name;
        if (what == TELL_NOT) {
            continue;
        }
        touch_site(s);
        out("x%d[1] && ", s->number);
        if (what == TELL_WRITE) {
            out("%r((int)x%d, %d, ", "t_wrote", s->number, line_now);
            if (direct) {
                out("t%d", change.value);
            } else {
                out("%v", base);
            }
            if (base->kind == N_MEMBER) {
                out(", t%d", change.holder);
            } else if (s->target->boxed) {
                out(", %n", base->sym);
            } else {
                out(", 0");
            }
            out(direct ? ", 1, t%d)%s" : ", 0, %d)%s", change.old, ending);
            continue;
        }
        if (what == TELL_FIELD) {
            struct class *top = real_type(change.before.type)->class;
            while (top->parent) {
                top = top->parent;
            }
            if (own_member(top, name_of("made__"))) {
                out("((struct c_%c *)t%d)->made___ && ", top->name, change.holder);
            }
            name = string_of(base->sym->name);
            out("%r((int)x%d, %d, t%d, %d, 0, %v, ", "t_data", s->number, line_now, change.holder, direct ? 1 : 2, name);
            if (direct) {
                out("t%d, t%d, %t)%s", change.old, change.value, base->type, ending);
            } else {
                out("0, %v, %t)%s", base, base->type, ending);
            }
        } else if (what == TELL_INSIDE) {
            out("%r((int)x%d, %d, %v, 2, ", "t_data", s->number, line_now, base);
            if (base->kind == N_NAME) {
                out("%v, ", string_of(base->sym->name));
            } else {
                out("0, ");
            }
            if (change.target->kind == N_MEMBER) {
                out("%v, ", string_of(change.target->sym->name));
            } else {
                out("0, ");
            }
            out("0, %v, %t)%s", base, base->type, ending);
        } else {
            out("%r((int)x%d, %d, t%d, 0, ", "t_data", s->number, line_now, change.value);
            if (direct && base->kind == N_NAME) {
                name = string_of(base->sym->name);
                out("%v, 0, ", name);
            } else if (direct && base->sym) {
                name = string_of(base->sym->name);
                out("0, %v, ", name);
            } else {
                out("0, 0, ");
            }
            out(direct ? "t%d, t%d, %t)%s" : "%d, t%d, %t)%s", change.old, change.value, change.type, ending);
        }
    }
    if (change.object) {
        *change.object = change.before;
    }
}

/* Its value is still needed there, but nobody has read it. */
void keep_quiet(struct node *target)
{
    struct node *base = base_of(target);
    if (base->kind == N_NAME || base->kind == N_MEMBER) {
        base->high = 1;
    }
}

/* (x1[1] && t_read(...), and what follows is the value itself. For a field the object goes into a temporary: its number comes back. */
int put_reads(struct node *n)
{
    int any = 0;
    int holder = 0;
    struct sym *x = n->kind == N_NAME ? variable_of(n) : n->sym;
    if (!data_used && !kinds_used || n->high || x == NULL) {
        return 0;
    }
    if (n->kind == N_NAME) {
        for (struct sites *l = x->reads; l; l = l->next) {
            touch_site(l->site);
            out(any++ ? "" : "(");
            out("x%d[1] && %r((int)x%d, %d, %a, ", l->site->number, "t_read", l->site->number, line_now, n->sym);
            out(x->boxed ? "%n), " : "0), ", n->sym);
        }
        return any;
    }
    for (struct site *s = all_sites; s; s = s->next) {
        int of_type = is_data(s) && HAS(s->kinds, KIND_READ) && related(n->a->type->class, s->type->class);
        int of_field = !s->dead && s->node->kind == N_ON && s->node->op == W_ACCESS && s->target == x && HAS(s->kinds, KIND_READ);
        if (!of_type && !of_field) {
            continue;
        }
        touch_site(s);
        if (!holder) {
            holder = temporary();
            out("(t%d = %v, ", holder, n->a);
        }
        out("x%d[1] && ", s->number);
        if (of_type) {
            struct class *top = n->a->type->class;
            while (top->parent) {
                top = top->parent;
            }
            if (own_member(top, name_of("made__"))) {
                want_class(top);
                out("((struct c_%c *)t%d)->made___ && ", top->name, holder);
            }
            out("%r((int)x%d, %d, t%d, %v, ((struct c_%c *)t%d)->%c_, %t), ", "t_read_field", s->number, line_now, holder, string_of(x->name),
                n->a->type->class->name, holder, x->name, x->type);
        } else {
            out("%r((int)x%d, %d, ((struct c_%c *)t%d)->%c_, t%d), ", "t_read", s->number, line_now, n->a->type->class->name, holder,
                x->name, holder);
        }
    }
    return holder;
}

/* A list or map method: what is told about its list, and about a new item. */
int data_call_before(struct node *n, const char *after)
{
    struct node *last = n->d->next;
    if (!data_used && !kinds_used) {
        return 0;
    }
    if (n->value != M_ADD && n->value != M_INSERT) {
        return data_before(n->d->a, NULL, 1, after);
    }
    while (last->next) {
        last = last->next;
    }
    return data_before(n->d->a, last->a, 1, after);
}

static int tells_made(struct site *s, struct class *c)
{
    return is_data(s) && s->type->kind == T_OBJECT && is_child(c, s->type->class)
        && (s->kinds == 0 || HAS(s->kinds, KIND_CREATED) || HAS(s->kinds, KIND_ERASED));
}

/* The class has watches of its type: a new object is told when it is complete. */
int tells_new(struct class *c)
{
    for (struct site *s = all_sites; s && c->kind == C_CLASS; s = s->next) {
        if (tells_made(s, c)) {
            return 1;
        }
    }
    return 0;
}

/* before and after: what stands around each call. The function that makes an object has it in `self`, and gets the line. */
void put_new_object(struct class *c, const char *object, const char *before, const char *after)
{
    struct class *top = c;
    while (top->parent) {
        top = top->parent;
    }
    if (!data_used || c->kind != C_CLASS || own_member(top, name_of("made__")) == NULL) {
        return;
    }
    want_class(top);
    out("%s((struct c_%c *)%s)->made___ = 1%s", before, top->name, object, after);
    for (struct site *s = all_sites; s; s = s->next) {
        if (tells_made(s, c)) {
            out("%sx%d[1] && %r((int)x%d, ", before, s->number, "t_made", s->number);
            if (strcmp(object, "self") == 0) {
                out("line, self)%s", after);
            } else {
                out("%d, %s)%s", line_now, object, after);
            }
        }
    }
}

/* The variables that an object can be in, for o.name; and those behind 'named'. */
void put_names(struct site *s)
{
    struct class *c = s->type->kind == T_OBJECT ? s->type->class : NULL;
    struct class *top = c;
    int by_name = s->node->e->next != NULL;
    struct sym *list[243];
    int count = 0;
    for (struct sym *x = globals; x && count < 243; x = x->below) {
        if (x->kind == S_VAR && x->type && !is_live(x) && accepts(s->type, x->type) && named(s, x)) {
            list[count++] = x;
        }
    }
    out("static int x%d_names[] = { ", s->number);
    if (c && c->kind != C_ROLE) {
        out("(int)k_%c, ", c->name);
    } else {
        out("0, ");
    }
    while (top && top->parent) {
        top = top->parent;
    }
    /* Only the objects of classes are always blocks of the collector. The library must not take another word for an address. */
    out("%d, %d, %d, %d, ", c && c->kind == C_ROLE ? c->number : 0, by_name, !c || c->kind != C_CLASS && c->kind != C_ROLE,
        c && (c->kind == C_CLASS || c->kind == C_ROLE));
    while (count--) {
        out("(int)\"\\u{%s}\\0\" \"%s\", (int)&%n, ", hex(strlen(list[count]->name->text)), list[count]->name->text, list[count]);
    }
    out("0 };\n");
}
