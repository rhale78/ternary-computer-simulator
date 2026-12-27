/* registers.c - gives the variables that are used most a register of their own.
   X and Y survive calls, so any function can use them, at the price of saving them. In a function that calls nobody
   D and E are free as well. Two variables can share a register when they do not exist at the same time. */
#include "cc.h"

int scratch;
int frame;
int saves_x;
int saves_y;
int has_frame;

static struct sym *owners[4];          /* the variables in each register, linked through ->same_scope */

static int is_free(int which, struct sym *s)
{
    struct sym *other;
    for (other = owners[which]; other; other = other->same_scope) {
        if (other->from < s->to && s->from < other->to) {
            return 0;
        }
    }
    return 1;
}

void choose_registers(struct sym *f)
{
    static const char registers[4] = { R_E, R_D, R_X, R_Y };
    int first = function_calls ? 2 : 0;
    struct sym *s;
    int all_in = 1;
    scratch = 5;
    frame = 0;
    memset(owners, 0, sizeof(owners));
    while (!has_assembly) {
        struct sym *best = NULL;
        int which;
        for (s = locals; s; s = s->next) {
            /* Something used once is as good in memory, but without variables there a function needs no frame. */
            if (s->weight >= (function_calls || !s->parameter ? 2 : 1) && s->home == R_NONE && !s->taken && !s->type->is_volatile && IS_SCALAR(s->type)
                && (best == NULL || s->weight > best->weight)) {
                best = s;
            }
        }
        if (best == NULL) {
            break;
        }
        for (which = first; which < 4 && !is_free(which, best); which++) {
        }
        if (which >= 2 && which < 4 && owners[which] == NULL && best->weight < 4) {
            which = 4;                 /* saving X costs more than it brings */
        }
        if (which == 4) {
            best->taken = 2;           /* stays in memory */
            continue;
        }
        best->home = registers[which];
        best->same_scope = owners[which];
        owners[which] = best;
        if (which < 2 && scratch > registers[which]) {
            scratch = registers[which];
        }
    }
    saves_x = owners[2] != NULL;
    saves_y = owners[3] != NULL;
    for (s = locals; s; s = s->next) {
        if (s->home != R_NONE || s->weight == 0 && !s->taken) {
            continue;
        }
        if (s->parameter) {
            all_in = 0;
            continue;
        }
        /* The place on the stack is free again when the variables of an inner block are gone. */
        s->value = size_of(s->type);
        for (struct sym *other = locals; other != s; other = other->next) {
            if (!other->parameter && other->value < 0 && other->to > s->from && s->value < size_of(s->type) - other->value) {
                s->value = size_of(s->type) - other->value;
            }
        }
        if (s->value > frame) {
            frame = s->value;
        }
        s->value = -s->value;
    }
    has_frame = frame || !all_in || has_assembly || f->type->variadic;
}
