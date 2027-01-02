/* value.c - expressions to instructions.
   A value is worked out in the register "to". Whatever else is needed on the way takes the registers from "free" on.
   When those run out, or a call would destroy the values that wait in A to E, the waiting ones go on the stack. */
#include "cc.h"

struct place {                         /* where something is in memory */
    struct sym *sym;                   /* label, or NULL */
    int  base;                         /* register, or R_NONE */
    int  offset;
    int  step;                         /* 1: [X]+  -1: -[X] */
};

static const char *const instructions[] = {
    "ADD", "SUB", "MUL", "MULH", "DIV", "MOD", "AND", "OR", "XOR", "MSK", "CNS", "DOT", "SHL", "SHR"
};
static const char *const sets[] = { "SETEQ", "SETNE", "SETLT", "SETLE", "SETGT", "SETGE" };
static const char *const jumps_true[] = { "JEQ", "JNE", "JLT", "JLE", "JGT", "JGE" };
static const char *const jumps_false[] = { "JNE", "JEQ", "JGE", "JGT", "JLE", "JLT" };

#define IS_SCRATCH(r) ((r) >= 0 && (r) < scratch)
#define AFTER(to, free) (IS_SCRATCH(to) && (to) >= (free) ? (to) + 1 : (free))
#define IS_NUMBER(e) ((e)->op == N_NUMBER)

static void move(int to, int from)
{
    if (to != from) {
        op_two("MOV", to, from);
    }
}

static void load_number(int to, int value)
{
    op_number("MOV", to, to, value);
}

/* The register a variable lives in, when e is such a variable. */
static int own_register(struct node *e)
{
    return e->op == N_VARIABLE && e->sym->kind == S_LOCAL ? e->sym->home : R_NONE;
}

/* Does this expression read or write the variable in register r? */
static int mentions(struct node *e, int r)
{
    while (e) {
        if (e->op == N_VARIABLE) {
            return own_register(e) == r;
        }
        if (e->c && mentions(e->c, r) || e->d && mentions(e->d, r) || e->b && mentions(e->b, r)) {
            return 1;
        }
        e = e->a;
    }
    return 0;
}

/* --- index checks --- */

struct way_out {                       /* the code for a wrong index stands behind the function: the right ones do not pass it */
    struct way_out *next;
    struct node *check;
    int label;
    int index;                         /* the register it is in */
};

static struct way_out *ways_out;
char helped[243];

static void check_index(struct node *e, int r)
{
    struct way_out *w = take(sizeof(struct way_out));
    w->next = ways_out;
    w->check = e;
    w->label = ++jumps;
    w->index = r;
    ways_out = w;
    op_one("TST", r);
    jump("JLT", w->label);
    op_number("CMP", r, r, e->value + e->old);
    jump("JGE", w->label);
}

/* They are in the memory of the function before. */
void forget_ways_out(void)
{
    ways_out = NULL;
}

/* The index goes first, for it may be in A or B. The helper of the file goes on, see write_data. */
void write_ways_out(void)
{
    for (; ways_out; ways_out = ways_out->next) {
        struct node *e = ways_out->check;
        place_label(ways_out->label);
        put_line(e->at);
        op_one("PUSH", ways_out->index);
        load_number(R_A, e->value);
        load_number(R_B, LINE_OF(e->at));
        call_helper(FILE_OF(e->at));
        helped[FILE_OF(e->at)] = 1;
    }
}

/* --- places --- */

/* Finds out how to address a place. Only a pointer that has to be worked out first needs the register r. */
static void reach(struct node *e, struct place *p, int r, int free)
{
    struct node *a;
    p->sym = NULL;
    p->base = R_NONE;
    p->offset = 0;
    p->step = 0;
    if (e->op == N_VARIABLE) {
        if (e->sym->kind == S_LOCAL) {
            p->base = R_FP;
            p->offset = e->sym->value;
        } else {
            p->sym = e->sym;
        }
        return;
    }
    if (e->op != N_DEREF) {
        p->base = value_in(e, r, free);          /* a struct that is a value: its address */
        return;
    }
    a = e->a;
    p->offset = e->value;
    while (a->op == N_CAST) {
        a = a->a;
    }
    switch (a->op) {
    case N_NUMBER:
        p->offset += a->value;
        return;
    case N_ADDRESS:
        p->sym = a->sym;
        p->offset += a->value;
        return;
    case N_FRAME:
        p->base = R_FP;
        p->offset += a->value + a->sym->value;
        return;
    case N_ADD:
        if (a->a->op == N_ADDRESS) {
            p->base = value_in(a->b, r, free);
            p->sym = a->a->sym;
            p->offset += a->a->value;
            return;
        }
        if (a->a->op == N_FRAME) {
            value_to(a->b, r, free);
            op_two("ADD", r, R_FP);
            p->base = r;
            p->offset += a->a->value + a->a->sym->value;
            return;
        }
        break;
    case N_UPDATE:
        if (p->offset == 0 && IS_NUMBER(a->a) && (a->how == N_ADD || a->how == N_SUB)) {
            int home = own_register(a->b);
            int by = a->how == N_ADD ? a->a->value : -a->a->value;
            int size = size_of(e->type);
            if (home != R_NONE && IS_SCALAR(e->type) && by == (a->old ? size : -size)) {
                p->base = home;
                p->step = a->old ? 1 : -1;
                return;
            }
        }
        break;
    }
    p->base = value_in(a, r, free);
}

static void access(int is_store, int r, struct place *p, struct type *type)
{
    int small = type->kind == Y_CHAR || type->kind == Y_TRIT;
    op_memory(is_store ? small ? "STT" : "ST" : small ? "LDT" : "LD", r, p->step < 0 ? "-" : "", p->base, p->sym,
              p->offset, p->step > 0 ? "+" : "");
}

#define LOAD(r, p, type) access(0, r, p, type)
#define STORE(r, p, type) access(1, r, p, type)

/* The address of a place as an expression. */
static struct node *place_node(struct node *e)
{
    struct node *n;
    if (e->op == N_VARIABLE) {
        n = new_node(e->sym->kind == S_LOCAL ? N_FRAME : N_ADDRESS, void_pointer, NULL, NULL);
        n->sym = e->sym;
        return n;
    }
    if (e->op != N_DEREF) {
        return e;
    }
    return e->value ? new_node(N_ADD, void_pointer, e->a, number(e->value, &type_int)) : e->a;
}

/* --- arithmetic with a constant --- */

/* The digits of a number in balanced ternary that are not zero, at most four are counted. */
static int digits_of(int n)
{
    int count = 0;
    while (n && count < 4) {
        count += (n @ 1) != 0;
        n >>= 1;
    }
    return count;
}

/* The instruction only counts to 13. */
static void shift_left(int to, int l, int count)
{
    if (count > 13) {
        op_number("SHL", to, l, 13);
        l = to;
        count -= 13;
    }
    op_number("SHL", to, l, count);
}

/* to = l * n. A multiplication takes 20 cycles, a shift or an addition one. */
static void multiply(int to, int l, int n, int free)
{
    int shift = 0;
    int own = l;
    if (n == 0) {
        load_number(to, 0);
        return;
    }
    while (n % 3 == 0) {
        n /= 3;
        shift++;
    }
    if (n == 2) {
        if (shift) {
            shift_left(to, l, shift);
            l = to;
        }
        move(to, l);
        op_two("ADD", to, to);
        return;
    }
    if (n == 1) {
        if (shift) {
            shift_left(to, l, shift);
        } else {
            move(to, l);
        }
        return;
    }
    if (n == -1) {
        op_two("NEG", to, l);
        if (shift) {
            shift_left(to, to, shift);
        }
        return;
    }
    if (!IS_SCRATCH(to) && free < scratch) {
        multiply(free, l, shift ? n << shift : n, free);
        move(to, free);
        return;
    }
    free = AFTER(to, free);
    if (digits_of(n) > 3 || own == to && free >= scratch || !IS_SCRATCH(to)) {
        op_number("MUL", to, l, shift ? n << shift : n);
        return;
    }
    if (own == to) {
        own = free;
        op_two("MOV", own, to);
    }
    {
        /* From the highest digit down: shift, then add or subtract the number itself. */
        int top = 0;
        int rest = n;
        int waiting = 0;
        while (rest != 1 && rest != -1) {
            rest >>= 1;
            top++;
        }
        if (rest < 0) {
            op_two("NEG", to, own);
        } else {
            move(to, own);
        }
        while (top > 0) {
            int digit = (n >> --top) @ 1;
            waiting++;
            if (digit) {
                op_number("SHL", to, to, waiting);
                op_two(digit > 0 ? "ADD" : "SUB", to, own);
                waiting = 0;
            }
        }
    }
    if (shift) {
        shift_left(to, to, shift);
    }
}

/* to = l op n */
static void with_number(int op, int to, int l, int n, int free)
{
    switch (op) {
    case N_ADD:
    case N_SUB:
        if (n == 0) {
            move(to, l);
            return;
        }
        if (n < 0) {
            op = N_ADD + N_SUB - op;
            n = -n;
        }
        break;
    case N_MUL:
        multiply(to, l, n, free);
        return;
    case N_SHL:
    case N_SHR:
        if (n < 0) {
            op = N_SHL + N_SHR - op;
            n = -n;
        }
        if (n >= 18) {
            load_number(to, 0);
            return;
        }
        if (n > 13) {
            op_number(instructions[op - N_ADD], to, l, 13);
            l = to;
            n -= 13;
        }
        break;
    }
    op_number(instructions[op - N_ADD], to, l, n);
}

/* Cuts a value to what the type can hold. */
static void narrow(int to, int from, struct type *type)
{
    if (type->kind == Y_CHAR) {
        op_number("MSK", to, from, TRYTE_MAX);
    } else if (type->kind == Y_TRIT) {
        op_number("MSK", to, from, 1);
    }
}

/* --- assignments --- */

/* [B]+ = [A]+ until size trytes are done */
static void copy_words(int size)
{
    int again = ++jumps;
    load_number(R_C, size / 2);
    ask_label(again);
    place_label(again);
    op_plain("LD\tD, [A]+");
    op_plain("ST\t[B]+, D");
    op_label("DJNZ", R_C, again);
    if (size % 2) {
        op_plain("LDT\tD, [A]");
        op_plain("STT\t[B], D");
    }
}

static void copy_struct(struct node *e, int to, int free, int wanted)
{
    struct place from;
    struct place into;
    int size = size_of(e->type);
    int t;
    if (size > 12) {
        /* Everything that waited is on the stack, so all registers are free. */
        value_to(e->a, R_A, 0);
        value_to(place_node(e->b), R_B, 1);
        if (wanted) {
            op_one("PUSH", R_B);
        }
        copy_words(size);
        if (wanted) {
            op_one("POP", to);
        }
        return;
    }
    t = wanted ? AFTER(to, free) : free;
    reach(e->a, &from, t, t);
    if (from.base == t) {
        t++;
    }
    if (wanted) {
        value_to(place_node(e->b), to, t);
        into.sym = NULL;
        into.base = to;
        into.offset = 0;
        into.step = 0;
    } else {
        reach(e->b, &into, t, t);
        if (into.base == t) {
            t++;
        }
    }
    for (int i = 0; i < size; i += 2) {
        struct type *part = i + 1 < size ? &type_int : &type_char;
        LOAD(t, &from, part);
        STORE(t, &into, part);
        from.offset += 2;
        into.offset += 2;
    }
}

/* Returns the register that holds the result, when it is wanted. */
static int assign_to(struct node *e, int to, int free, int wanted)
{
    struct node *value = e->a;
    struct place p;
    struct sym *local = e->b->op == N_VARIABLE && e->b->sym->kind == S_LOCAL ? e->b->sym : NULL;
    int home = own_register(e->b);
    int outer = local ? start_change(local) : 0;
    int r;
    if (e->type->kind == Y_STRUCT) {
        copy_struct(e, to, free, wanted);
        return to;
    }
    if (home != R_NONE) {
        value_to(value, home, free);
        end_change(local, outer);
        return home;
    }
    if (!wanted && value->op == N_NARROW && value->type->kind == Y_CHAR) {
        value = value->a;              /* storing a tryte cuts it anyway */
    }
    r = e->b->effect ? (value_to(value, to, free), to) : value_in(value, to, free);
    free = AFTER(to, free);
    reach(e->b, &p, free, free);
    STORE(r, &p, e->type);
    if (local) {
        end_change(local, outer);
    }
    return r;
}

/* x += 3, x++ ... */
static int update_to(struct node *e, int to, int free, int wanted)
{
    struct node *value = e->a;
    struct type *type = e->type;
    struct place p;
    int home = own_register(e->b);
    int old = e->old && wanted;
    int next = home != R_NONE && !old ? free : AFTER(to, free);
    int constant = IS_NUMBER(value);
    int r = R_NONE;
    int into;
    int step;
    if (value->calls) {
        value_to(value, R_A, 0);       /* everything that waited is on the stack already */
        r = next++;
        move(r, R_A);
    } else if (!constant) {
        r = value->effect || e->b->effect ? (value_to(value, next, next), next) : value_in(value, next, next);
        if (r == next) {
            next++;
        }
    }
    if (home != R_NONE) {
        int outer = start_change(e->b->sym);
        if (old) {
            move(to, home);
        }
        if (constant) {
            with_number(e->how, home, home, value->value, next);
        } else {
            op_two(instructions[e->how - N_ADD], home, r);
        }
        narrow(home, home, type);
        end_change(e->b->sym, outer);
        return old ? to : home;
    }
    reach(e->b, &p, next, next);
    if (p.base == next) {
        next++;
    }
    /* *p++ += 1: p moves when the value is stored, *--p when it is read. */
    step = p.step;
    p.step = step < 0 ? step : 0;
    LOAD(to, &p, type);
    p.step = step > 0 ? step : 0;
    into = old ? next : to;
    if (constant) {
        with_number(e->how, into, to, value->value, old ? next + 1 : next);
    } else {
        move(into, to);
        op_two(instructions[e->how - N_ADD], into, r);
    }
    if (type->kind == Y_TRIT || type->kind == Y_CHAR && wanted && !old) {
        narrow(into, into, type);
    }
    STORE(into, &p, type);
    return to;
}

/* --- calls --- */

/* Last one first, as the function expects to find them. */
static void push_arguments(struct node *list)
{
    if (list) {
        push_arguments(list->b);
        op_one("PUSH", value_in(list->a, R_A, 0));
    }
}

static void call_function(struct node *e)
{
    push_arguments(e->b);
    if (e->a->op == N_ADDRESS && e->a->value == 0) {
        if (!unreachable) {
            SAY_PLACES();
            put("\tCALL\t");
            put_symbol(e->a->sym, 0);
            put_character('\n');
        }
    } else {
        op_through("CALL", value_in(e->a, R_A, 0));
    }
    if (e->value) {
        op_number("ADD", R_SP, R_SP, 2 * e->value);
    }
}

static void system_call(struct node *e)
{
    int r = 0;
    for (struct node *n = e->b; n; n = n->b) {
        value_to(n->a, r, r);
        r++;
    }
    op_plain("INT\t33");
}

/* --- conditions --- */

/* IN to, port  or  OUT port, value */
static void port(const char *op, int r, struct node *number, int to, int free)
{
    int from = IS_NUMBER(number) ? R_NONE : value_in(number, to, free);
    if (!unreachable) {
        SAY_PLACES();
        put_character('\t');
        put(op);
        put_character('\t');
        if (*op == 'I') {
            put_register(r);
            put(", ");
        }
        if (from == R_NONE) {
            put_number(number->value);
        } else {
            put_register(from);
        }
        if (*op == 'O') {
            put(", ");
            put_register(r);
        }
        put_character('\n');
        if (*op == 'I') {
            CHANGED(op, r);
        }
    }
}

/* __swap(&place, value): SWP exchanges the word and a register in one step. It has no fixed address and does not step. */
static void swap(struct node *e, int to, int free)
{
    struct place p;
    int r;
    value_to(e->b, to, free);
    r = AFTER(to, free);
    if (e->a->op == N_DEREF && e->a->a->op == N_UPDATE) {
        p.base = value_in(e->a->a, r, r);
        p.sym = NULL;
        p.offset = e->a->value;
    } else {
        reach(e->a, &p, r, r);
    }
    if (p.base == R_NONE) {
        if (p.sym) {
            op_address("MOV", r, p.sym, p.offset);
        } else {
            load_number(r, p.offset);
        }
        p.base = r;
        p.sym = NULL;
        p.offset = 0;
    }
    op_memory("SWP", to, "", p.base, p.sym, p.offset, "");
}

/* Can b be worked out first without changing a? */
static int is_stable(struct node *a, struct node *b)
{
    if (a->op == N_VARIABLE) {
        return a->sym->kind == S_LOCAL && !a->sym->taken && !b->effect;
    }
    return a->op == N_NUMBER || a->op == N_ADDRESS || a->op == N_FRAME;
}

/* Sets the flags to a - b. */
static void compare_in(struct node *a, struct node *b, int to, int free)
{
    int l;
    int next;
    if (!IS_SCRATCH(to)) {
        to = free;
    }
    if (IS_NUMBER(b)) {
        if (b->value == 0) {
            l = value_in(a, to, free);
            /* These end with an instruction that sets the flags for its result. */
            if (l != to || a->op < N_NARROW || a->op > N_MASK || a->op == N_CAST || a->op >= N_ADD && a->op <= N_MUL) {
                op_one("TST", l);
            }
        } else {
            l = value_in(a, to, free);
            op_number("CMP", l, l, b->value);
        }
        return;
    }
    if (b->calls && free == 0 && is_stable(a, b)) {
        value_to(b, R_A, 0);
        op_two("CMP", value_in(a, R_B, 1), R_A);
        return;
    }
    l = b->effect ? (value_to(a, to, free), to) : value_in(a, to, free);
    next = l == to ? AFTER(to, free) : free;
    op_two("CMP", l, value_in(b, next, next));
}

void sign_of(struct node *e, int free)
{
    static struct node zero;
    while (e->op == N_CAST) {
        e = e->a;
    }
    if (e->op == N_COMPARE) {
        compare_in(e->a, e->b, free, free);
    } else {
        compare_in(e, &zero, free, free);
    }
}

/* a + b + c is a tree that leans to the left, as long as the line in the source. Calling ourselves for every step of it
   would take a lot of stack, so the steps are noted here: from e down to the last one with the operation op. */
static struct node **steps_of(struct node *e, int op, int *count)
{
    struct node **steps;
    struct node *n = e;
    int i = 0;
    while (n->op == op) {
        i++;
        n = n->a;
    }
    steps = take(i * sizeof(struct node *));
    *count = i;
    for (n = e, i = 0; i < *count; n = n->a) {
        steps[i++] = n;
    }
    return steps;
}

/* Goes to label when e is true (wanted 1) or false (wanted 0). */
void jump_if(struct node *e, int wanted, int label, int free)
{
    CHECK_STACK();
    int skip;
    while (1) {
        if (e->op == N_CAST) {
            e = e->a;
        } else if ((e->op == N_EQ || e->op == N_NE) && IS_NUMBER(e->b) && e->b->value == 0) {
            if (e->op == N_EQ) {
                wanted = !wanted;
            }
            e = e->a;
        } else if (e->op == N_COMMA) {
            effect(e->a, free);
            e = e->b;
        } else {
            break;
        }
    }
    if (IS_NUMBER(e)) {
        if ((e->value != 0) == wanted) {
            jump("JMP", label);
        }
        return;
    }
    if (e->op == N_ANDAND || e->op == N_OROR) {
        if ((e->op == N_OROR) == wanted) {
            int count;
            struct node **steps = steps_of(e, e->op, &count);
            jump_if(steps[count - 1]->a, wanted, label, free);
            while (--count >= 0) {
                jump_if(steps[count]->b, wanted, label, free);
            }
            return;
        }
        skip = ++jumps;
        jump_if(e->a, !wanted, skip, free);
        jump_if(e->b, wanted, label, free);
        place_label(skip);
        return;
    }
    if (e->op >= N_EQ && e->op <= N_GE) {
        compare_in(e->a, e->b, free, free);
        jump((wanted ? jumps_true : jumps_false)[e->op - N_EQ], label);
        return;
    }
    sign_of(e, free);
    jump(wanted ? "JNE" : "JEQ", label);
}

/* --- values --- */

static void select_to(struct node *e, int to, int free)
{
    int less = ++jumps;
    int greater = ++jumps;
    int end = ++jumps;
    sign_of(e->c, free);
    jump("JLT", less);
    jump("JGT", greater);
    value_to(e->b, to, free);
    jump("JMP", end);
    place_label(less);
    value_to(e->a, to, free);
    jump("JMP", end);
    place_label(greater);
    value_to(e->d, to, free);
    place_label(end);
}

/* The operator inside of e, when nothing but its result in "to" is needed to go on with e. */
static struct node *inner_step(struct node *e, int to)
{
    struct node *a = e->a;
    if (e->b->op == N_ADDRESS && e->op == N_ADD || IS_NUMBER(e->b) && !IS_SCRATCH(to)) {
        return NULL;
    }
    while (a->op == N_CAST) {
        a = a->a;
    }
    return a->op >= N_ADD && a->op <= N_SHR && (IS_SCRATCH(to) || !mentions(a->b, to)) ? a : NULL;
}

static void binary_to(struct node *e, int to, int free);

/* a + b - c * d + ...: works out the innermost operator and then one after the other, see steps_of. */
static int long_binary_to(struct node *e, int to, int free)
{
    struct node **steps;
    struct node *n;
    int next = AFTER(to, free);
    int count = 0;
    for (n = inner_step(e, to); n; n = inner_step(n, to)) {
        count++;
    }
    if (count == 0) {
        return 0;
    }
    steps = take(count * sizeof(struct node *));
    n = e;
    for (int i = 0; i < count; i++) {
        steps[i] = n;
        n = inner_step(n, to);
    }
    binary_to(n, to, free);
    while (--count >= 0) {
        n = steps[count];
        if (IS_NUMBER(n->b)) {
            with_number(n->op, to, to, n->b->value, free);
        } else {
            op_two(instructions[n->op - N_ADD], to, value_in(n->b, next, next));
        }
    }
    return 1;
}

static void binary_to(struct node *e, int to, int free)
{
    struct node *a = e->a;
    struct node *b = e->b;
    const char *op = instructions[e->op - N_ADD];
    int next;
    if (long_binary_to(e, to, free)) {
        return;
    }
    if (IS_NUMBER(b)) {
        with_number(e->op, to, value_in(a, IS_SCRATCH(to) ? to : free < scratch ? free : to, free), b->value, free);
        return;
    }
    if ((b->op == N_ADDRESS || a->op == N_ADDRESS) && e->op == N_ADD) {
        /* base + index with a fixed base */
        struct node *fixed = a->op == N_ADDRESS ? a : b;
        value_to(a->op == N_ADDRESS ? b : a, to, free);
        op_address(op, to, fixed->sym, fixed->value);
        return;
    }
    if (a->op == N_FRAME && e->op == N_ADD) {
        value_to(b, to, free);
        op_two("ADD", to, R_FP);
        with_number(N_ADD, to, to, a->value + a->sym->value, free);
        return;
    }
    if (b->calls && free == 0 && IS_SCRATCH(to) && is_stable(a, b)) {
        value_to(b, R_B, 0);           /* nothing has to be saved this way */
        value_to(a, R_A, 2);
        op_two(op, R_A, R_B);
        move(to, R_A);
        return;
    }
    value_to(a, to, free);
    next = AFTER(to, free);
    op_two(op, to, value_in(b, next, next));
}

/* Puts the waiting registers on the stack, works out e in A with all registers free, and brings them back. */
static void value_aside(struct node *e, int to, int free)
{
    for (int r = 0; r < free; r++) {
        if (r != to) {
            op_one("PUSH", r);
        }
    }
    value_to(e, R_A, 0);
    move(to, R_A);
    while (--free >= 0) {
        if (free != to) {
            op_one("POP", free);
        }
    }
}

/* Are there enough registers for e while the ones below free wait? */
static int has_room(struct node *e, int to, int free)
{
    return free == 0 || !e->calls && e->need + !IS_SCRATCH(to) <= scratch - AFTER(to, free);
}

void value_to(struct node *e, int to, int free)
{
    CHECK_STACK();
    struct place p;
    int r;
    int end;
    if (free > 1 || free == 1 && to != R_A) {
        if (!has_room(e, to, free)) {
            value_aside(e, to, free);
            return;
        }
    }
    if (!IS_SCRATCH(to) && e->b && e->op != N_CALL && e->op != N_CHOOSE && e->op != N_SELECT && mentions(e->b, to)) {
        /* The variable is still needed while its new value is worked out. */
        value_to(e, free, free);
        move(to, free);
        return;
    }
    switch (e->op) {
    case N_NUMBER:
        load_number(to, e->value);
        return;
    case N_ADDRESS:
        op_address("MOV", to, e->sym, e->value);
        return;
    case N_FRAME:
        with_number(N_ADD, to, R_FP, e->sym->value + e->value, free);
        return;
    case N_VARIABLE:
        if (own_register(e) != R_NONE) {
            move(to, e->sym->home);
            return;
        }
        /* fall through */
    case N_DEREF:
        if (e->type->kind == Y_STRUCT) {
            value_to(place_node(e), to, free);
            return;
        }
        r = IS_SCRATCH(to) || free >= scratch ? to : free;
        reach(e, &p, r, free);
        LOAD(to, &p, e->type);
        return;
    case N_CAST:
        value_to(e->a, to, free);
        return;
    case N_NARROW:
        narrow(to, value_in(e->a, IS_SCRATCH(to) || free >= scratch ? to : free, free), e->type);
        return;
    case N_NEG:
    case N_NTI:
    case N_PTI:
        op_two(e->op == N_NEG ? "NEG" : e->op == N_NTI ? "NTI" : "PTI", to, value_in(e->a, to, free));
        return;
    case N_COMPARE:
        if (IS_NUMBER(e->b) && e->b->value == 0) {
            op_two("SGN", to, value_in(e->a, to, free));
            return;
        }
        compare_in(e->a, e->b, to, free);
        op_plain(to == R_A ? "MFS\tA, FLAGS" : to == R_B ? "MFS\tB, FLAGS" : to == R_C ? "MFS\tC, FLAGS"
                 : to == R_D ? "MFS\tD, FLAGS" : to == R_E ? "MFS\tE, FLAGS" : to == R_X ? "MFS\tX, FLAGS" : "MFS\tY, FLAGS");
        CHANGED("MFS", to);
        op_number("MSK", to, to, 1);
        return;
    case N_EQ:
    case N_NE:
    case N_LT:
    case N_LE:
    case N_GT:
    case N_GE:
        if (e->a->op != N_ANDAND && e->a->op != N_OROR) {
            compare_in(e->a, e->b, to, free);
            op_one(sets[e->op - N_EQ], to);
            return;
        }
        /* fall through */
    case N_ANDAND:
    case N_OROR:
        r = ++jumps;
        end = ++jumps;
        jump_if(e, 0, r, free);
        load_number(to, 1);
        jump("JMP", end);
        place_label(r);
        load_number(to, 0);
        place_label(end);
        return;
    case N_CHOOSE:
        r = ++jumps;
        end = ++jumps;
        jump_if(e->c, 0, r, free);
        value_to(e->a, to, free);
        jump("JMP", end);
        place_label(r);
        value_to(e->b, to, free);
        place_label(end);
        return;
    case N_SELECT:
        select_to(e, to, free);
        return;
    case N_ASSIGN:
        move(to, assign_to(e, to, free, 1));
        return;
    case N_UPDATE:
        move(to, update_to(e, to, free, 1));
        return;
    case N_COMMA:
        effect(e->a, free);
        value_to(e->b, to, free);
        return;
    case N_CALL:
        call_function(e);
        move(to, R_A);
        return;
    case N_SYSCALL:
        system_call(e);
        move(to, R_A);
        return;
    case N_IN:
        port("IN", to, e->a, to, free);
        return;
    case N_OUT:
        value_to(e->b, to, free);
        r = AFTER(to, free);
        port("OUT", to, e->a, r, r);
        return;
    case N_SWAP:
        swap(e, to, free);
        return;
    case N_TRIT:
        /* A shift only counts to 13, so the way to trit 17 is made in two steps. */
        value_to(e->a, to, free);
        r = AFTER(to, free);
        value_to(e->b, r, r);
        op_number("SHR", r + 1, r, 1);
        op_two("SHR", to, r + 1);
        op_two("SUB", r, r + 1);
        op_two("SHR", to, r);
        op_number("MSK", to, to, 1);
        return;
    case N_CHECK:
        r = value_in(e->a, IS_SCRATCH(to) || free >= scratch ? to : free, free);
        check_index(e, r);
        move(to, r);
        return;
    case N_VA_START:
        op_number("ADD", to, R_FP, 4 + 2 * function->type->length);
        return;
    }
    binary_to(e, to, free);
}

int value_in(struct node *e, int to, int free)
{
    int home;
    while (e->op == N_CAST) {
        e = e->a;
    }
    home = own_register(e);
    if (home != R_NONE) {
        return home;
    }
    if (e->op == N_CHECK) {
        home = own_register(e->a);
        if (home != R_NONE) {
            check_index(e, home);
            return home;
        }
    }
    if ((e->op == N_ASSIGN || e->op == N_UPDATE && !e->old) && own_register(e->b) != R_NONE) {
        if (has_room(e, free, free)) {
            return e->op == N_ASSIGN ? assign_to(e, free, free, 1) : update_to(e, free, free, 1);
        }
    }
    value_to(e, to, free);
    return to;
}

/* Only what e does counts, not its value. */
void effect(struct node *e, int free)
{
    CHECK_STACK();
    struct node **steps;
    int skip;
    int end;
    while (e->op == N_CAST || e->op == N_NARROW) {
        e = e->a;
    }
    if (free > 0 && (e->calls || e->need > scratch - 1 - free)) {
        for (int r = 0; r < free; r++) {
            op_one("PUSH", r);
        }
        effect(e, 0);
        while (--free >= 0) {
            op_one("POP", free);
        }
        return;
    }
    switch (e->op) {
    case N_ASSIGN:
        assign_to(e, free, free, 0);
        return;
    case N_UPDATE:
        update_to(e, free, free, 0);
        return;
    case N_CALL:
        call_function(e);
        return;
    case N_COMMA:
        steps = steps_of(e, N_COMMA, &end);
        effect(steps[end - 1]->a, free);
        while (--end >= 0) {
            effect(steps[end]->b, free);
        }
        return;
    case N_ANDAND:
    case N_OROR:
        skip = ++jumps;
        jump_if(e->a, e->op == N_OROR, skip, free);
        effect(e->b, free);
        place_label(skip);
        return;
    case N_CHOOSE:
        skip = ++jumps;
        end = ++jumps;
        jump_if(e->c, 0, skip, free);
        effect(e->a, free);
        jump("JMP", end);
        place_label(skip);
        effect(e->b, free);
        place_label(end);
        return;
    }
    if (e->effect || e->type->is_volatile) {
        value_to(e, free, free);
    }
}

/* --- first values of local variables --- */

void clear(struct sym *s, int size)
{
    int offset = s->value;
    if (size > 12) {
        int again = ++jumps;
        op_number("ADD", R_A, R_FP, offset);
        load_number(R_B, 0);
        load_number(R_C, size / 2);
        ask_label(again);
        place_label(again);
        op_plain("ST\t[A]+, B");
        op_label("DJNZ", R_C, again);
        if (size % 2) {
            op_plain("STT\t[A], B");
        }
        return;
    }
    load_number(R_A, 0);
    for (; size > 1; size -= 2) {
        op_memory("ST", R_A, "", R_FP, NULL, offset, "");
        offset += 2;
    }
    if (size) {
        op_memory("STT", R_A, "", R_FP, NULL, offset, "");
    }
}

void copy_to_local(struct sym *s, struct sym *image, int size)
{
    op_address("MOV", R_A, image, 0);
    op_number("ADD", R_B, R_FP, s->value);
    copy_words(size);
}

/* Stores one value into its part of the variable s. */
void store_first(struct sym *s, struct value *v)
{
    struct node *place = new_node(N_VARIABLE, v->type, NULL, NULL);
    struct node *n;
    place->sym = s;
    if (!IS_SCALAR(s->type) && s->type->kind != Y_STRUCT || v->offset || v->type != s->type) {
        place = new_node(N_FRAME, pointer_to(v->type), NULL, NULL);
        place->sym = s;
        place = new_node(N_DEREF, v->type, place, NULL);
        place->value = v->offset;
    }
    n = new_node(N_ASSIGN, v->type, v->node ? v->node : number(v->number, v->type), place);
    n->effect = 1;
    if (v->type->kind == Y_STRUCT) {
        n->need += 2;
        n->calls |= size_of(v->type) > 12;
    }
    effect(n, 0);
}
