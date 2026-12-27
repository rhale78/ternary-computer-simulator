/* flow.c - statements to instructions. */
#include "cc.h"

#define STACK_STEP 720                 /* less than a page of 729 trytes: the next call writes a little below SP */

static int break_label;
static int continue_label;
static int return_label;               /* 0: RET can stand everywhere */
static int image_count;

struct image {                         /* the first value of a local array or struct, kept in the data section */
    struct image *next;
    struct sym sym;
    struct value *first;
};
static struct image *images;

static void write_states(struct state *s, int is_last);

/* --- first values --- */

/* Known before the program runs? */
static int is_fixed(struct value *v)
{
    return v->node == NULL || v->node->op == N_ADDRESS;
}

static int text_length(struct value *v)
{
    int length = size_of(v->type);
    return v->text->length < length ? v->text->length : length;
}

/* An object for the data section with the fixed values of a local variable; the others are 0 there. */
static struct sym *make_image(struct sym *s)
{
    struct image *image = take(sizeof(struct image));
    struct value **last = &image->first;
    memset(image, 0, sizeof(struct image));
    image->sym.type = s->type;
    image->sym.at = s->at;
    image->sym.label = take(24 + strlen(unit));
    sprintf(image->sym.label, "__init_%s_%d", unit, ++image_count);
    for (struct value *v = s->first; v; v = v->next) {
        if (is_fixed(v)) {
            *last = take(sizeof(struct value));
            **last = *v;
            last = &(*last)->next;
        }
    }
    *last = NULL;
    image->next = images;
    images = image;
    return &image->sym;
}

static void declare_first(struct sym *s)
{
    struct value *v = s->first;
    struct value *i;
    int size = size_of(s->type);
    int count = 0;                     /* fixed values that are not 0 */
    int zeros = 0;
    int covered = 0;
    int cleared = 0;
    if (IS_SCALAR(s->type)) {
        if (v) {
            store_first(s, v);
        }
        return;
    }
    for (i = v; i; i = i->next) {
        if (i->text) {
            count += text_length(i);
            covered += text_length(i);
        } else {
            count += is_fixed(i) && (i->node || i->number);
            zeros += i->node == NULL && i->number == 0;
            covered += size_of(i->type);
        }
    }
    if (count > 6) {
        copy_to_local(s, make_image(s), size);
        for (i = v; i; i = i->next) {
            if (!is_fixed(i)) {
                store_first(s, i);
            }
        }
        return;
    }
    if (covered < size || zeros > 6) {
        clear(s, size);
        cleared = 1;
    }
    for (i = v; i; i = i->next) {
        if (i->text) {
            struct value part;
            memset(&part, 0, sizeof(part));
            part.type = &type_char;
            for (int k = 0; k < text_length(i); k++) {
                part.offset = i->offset + k;
                part.number = i->text->s[k];
                store_first(s, &part);
            }
        } else if (i->node || i->number || !cleared) {
            store_first(s, i);
        }
    }
}

/* --- switch --- */

static struct state **cases;           /* those of the switch being written */

static void sort_cases(int count)
{
    for (int i = 1; i < count; i++) {
        struct state *s = cases[i];
        int k = i;
        while (k > 0 && cases[k - 1]->value > s->value) {
            cases[k] = cases[k - 1];
            k--;
        }
        cases[k] = s;
    }
}

/* Halves the sorted cases until only a few are left to compare one after the other. */
static void search_case(int r, int from, int to, int none)
{
    int middle;
    int less;
    if (to - from < 4) {
        while (from < to) {
            op_number("CMP", r, r, cases[from]->value);
            jump("JEQ", cases[from]->end);
            from++;
        }
        jump("JMP", none);
        return;
    }
    middle = (from + to) / 2;
    less = ++jumps;
    op_number("CMP", r, r, cases[middle]->value);
    jump("JEQ", cases[middle]->end);
    jump("JLT", less);
    search_case(r, middle + 1, to, none);
    place_label(less);
    search_case(r, from, middle, none);
}

static void jump_through_table(int r, int count, int none)
{
    int table = ++jumps;
    int next = 0;
    int low = cases[0]->value;
    int high = cases[count - 1]->value;
    op_number("CMP", r, r, low);
    jump("JLT", none);
    op_number("CMP", r, r, high);
    jump("JGT", none);
    if (r != R_A) {
        op_two("MOV", R_A, r);
    }
    op_two("ADD", R_A, R_A);
    if (unreachable) {
        return;
    }
    ask_label(none);
    ask_label(table);
    note_jump(none);
    SAY_PLACES();
    put("\tLD\tA, [A+.L");
    put_number(table);
    put_offset(-2 * low);
    put("]\n\tJMP\t[A]\n\t.data\n");
    place_label(table);
    for (int i = 0; i <= high - low; i++) {
        int label = none;
        if (low + i == cases[next]->value) {
            label = cases[next++]->end;
        }
        put(i % 9 ? ", .L" : i == 0 ? "\t.word\t.L" : "\n\t.word\t.L");
        put_number(label);
        ask_label(label);
        note_jump(label);
    }
    put("\n\t.text\n");
    unreachable = 1;
}

static void write_switch(struct state *s)
{
    int count = 0;
    int outer_break = break_label;
    int end = ++jumps;
    int none = end;
    int span;
    int r;
    break_label = end;
    for (struct state *c = s->third; c; c = c->third) {
        count++;
    }
    cases = take(count * sizeof(struct state *) + 1);
    count = 0;
    for (struct state *c = s->third; c; c = c->third) {
        c->end = ++jumps;
        if (c->a == NULL) {
            none = c->end;
        } else {
            cases[count++] = c;
        }
    }
    r = value_in(s->a, R_A, 0);
    sort_cases(count);
    /* From one end of the numbers to the other is more than a word holds: then span comes out negative. */
    span = count ? cases[count - 1]->value - cases[0]->value : 0;
    if (count > 4 && span >= 0 && span < 3 * count) {
        jump_through_table(r, count, none);
    } else {
        search_case(r, 0, count, none);
    }
    write_states(s->body, 0);
    place_label(end);
    break_label = outer_break;
}

/* --- the other statements --- */

static void write_branch(struct state *s)
{
    int end = ++jumps;
    int less = s->body ? ++jumps : end;
    int greater = s->third ? ++jumps : end;
    sign_of(s->a, 0);
    /* BR3 only reaches 9841 trytes. */
    if (s->value < 800 && !has_assembly) {
        jump_three(less, greater);
    } else {
        jump("JLT", less);
        jump("JGT", greater);
    }
    write_states(s->other, 0);
    jump("JMP", end);
    if (s->body) {
        place_label(less);
        write_states(s->body, 0);
        jump("JMP", end);
    }
    if (s->third) {
        place_label(greater);
        write_states(s->third, 0);
    }
    place_label(end);
}

/* The condition stands behind the body, so a round costs one jump and not two. */
static void write_loop(struct state *s)
{
    int outer_break = break_label;
    int outer_continue = continue_label;
    int top = ++jumps;
    int test = ++jumps;
    int step = ++jumps;
    int end = ++jumps;
    int always = s->a == NULL || s->a->op == N_NUMBER && s->a->value != 0;
    break_label = end;
    continue_label = s->op == X_FOR ? step : test;
    if (s->op == X_FOR) {
        write_states(s->other, 0);
    }
    if (!always && s->op != X_DO) {
        jump("JMP", test);
    }
    ask_label(top);
    place_label(top);
    note_return(s->value);
    write_states(s->body, 0);
    put_line(s->end);
    if (s->op == X_FOR) {
        place_label(step);
        if (s->b) {
            effect(s->b, 0);
        }
    }
    place_label(test);
    if (always) {
        jump("JMP", top);
    } else {
        jump_if(s->a, 1, top, 0);
    }
    place_label(end);
    break_label = outer_break;
    continue_label = outer_continue;
}

static void leave(void)
{
    if (saves_y) {
        op_one("POP", R_Y);
        note_leaving(R_Y);
    }
    if (saves_x) {
        op_one("POP", R_X);
        note_leaving(R_X);
    }
    if (has_frame) {
        if (frame) {
            op_two("MOV", R_SP, R_FP);
            note_leaving(R_SP);
        }
        op_one("POP", R_FP);
    }
    op_plain("RET");
    unreachable = 1;
}

static void write_state(struct state *s, int is_last)
{
    int other;
    int end;
    switch (s->op) {
    case X_EXPRESSION:
        effect(s->a, 0);
        break;
    case X_BLOCK:
        write_states(s->body, is_last);
        break;
    case X_DECLARE:
        note_declared(s->sym);
        if (s->value == 0) {
            declare_first(s->sym);
        }
        break;
    case X_IF:
        other = ++jumps;
        jump_if(s->a, 0, other, 0);
        write_states(s->body, is_last && s->other == NULL);
        if (s->other) {
            end = ++jumps;
            jump("JMP", end);
            place_label(other);
            write_states(s->other, is_last);
            place_label(end);
        } else {
            place_label(other);
        }
        break;
    case X_LOOP:
    case X_FOR:
    case X_DO:
        write_loop(s);
        break;
    case X_SWITCH:
        write_switch(s);
        break;
    case X_BRANCH:
        write_branch(s);
        break;
    case X_CASE:
        place_label(s->end);
        break;
    case X_LABEL:
        ask_label(s->sym->value);
        place_label(s->sym->value);
        if (s->sym->taken) {
            note_return(0);
        }
        break;
    case X_GOTO:
        jump("JMP", s->sym->value);
        break;
    case X_BREAK:
        jump("JMP", break_label);
        break;
    case X_CONTINUE:
        jump("JMP", continue_label);
        break;
    case X_ASM:
        if (!unreachable) {
            SAY_PLACES();
            put(s->text);
            put_character('\n');
            note_assembly();
        }
        break;
    default:
        if (s->a) {
            if (s->a->type->kind == Y_VOID) {
                effect(s->a, 0);
            } else {
                value_to(s->a, R_A, 0);
            }
        }
        if (return_label) {
            jump("JMP", return_label);
        } else if (!is_last) {
            leave();                   /* only a RET */
        }
    }
}

static void write_states(struct state *s, int is_last)
{
    for (; s; s = s->next) {
        if (s->op != X_LABEL && s->op != X_CASE && s->op != X_BLOCK && s->op != X_LOOP && s->op != X_FOR && s->op != X_DO
            && !(s->op == X_DECLARE && s->value)) {
            put_line(s->at);
        }
        write_state(s, is_last && s->next == NULL);
    }
}

/* The globals from "older" on are not from this function. */
void write_function(struct sym *f, struct state *body, struct sym *older)
{
    struct sym *s;
    int goto_labels = jumps;
    forget_labels();
    jumps = goto_labels;               /* the labels of goto have the first numbers */
    begin_block(f, ".text");
    put_line(0);
    put_line(f->at);
    put(f->label);
    put(":\n");
    notes_begin(f, older);
    if (has_frame) {
        op_one("PUSH", R_FP);
        op_two("MOV", R_FP, R_SP);
        if (frame) {
            op_number("SUB", R_SP, R_SP, frame);
        }
        /* Large variables could jump over the page below the stack, where nobody lives. Touch every page on the way. */
        for (int down = STACK_STEP; down < frame; down += STACK_STEP) {
            op_memory("ST", R_FP, "", R_FP, NULL, -down, "");
        }
    }
    if (saves_x) {
        op_one("PUSH", R_X);
    }
    if (saves_y) {
        op_one("PUSH", R_Y);
    }
    for (s = locals; s; s = s->next) {
        if (s->parameter && s->home != R_NONE) {
            int small = size_of(s->type) == 1;
            if (has_frame) {
                op_memory(small ? "LDT" : "LD", s->home, "", R_FP, NULL, s->value, "");
            } else {
                op_memory(small ? "LDT" : "LD", s->home, "", R_SP, NULL, s->value - 2 + 2 * (saves_x + saves_y), "");
            }
            end_change(s, 0);
        }
    }
    return_label = has_frame || saves_x || saves_y ? ++jumps : 0;
    images = NULL;
    forget_ways_out();
    write_states(body, 1);
    if (return_label) {
        place_label(return_label);
    }
    leave();
    write_ways_out();
    settle();                          /* the JMP of an endless loop at the end: behind .endfunc it is lost */
    notes_end();
    put("\t.endfunc\n");
    for (struct image *image = images; image; image = image->next) {
        write_object(&image->sym, image->first);
    }
    jumps = 0;
}
