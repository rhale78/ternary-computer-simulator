/* notes.c - tells the debugger about variables, with lines .note "..." that ASM puts into the .SYM file. What stands in them
   is in docs/toolchain/file-formats.md.
   A variable has one home, a register or a place on the stack, as long as it exists. So there is little to say: when it
   has got a value, and when its home holds something else for a while. Where that is not certain, the note says that
   nobody knows: no value is better than a wrong one. */
#include "cc.h"

#define MOST_WORDS 6                   /* with 18 variables each; more than that are not mentioned */

enum { NOT_YET, NOWHERE, IN_MEMORY, IN_REGISTER };     /* sym->shown */
enum { NOT_DECLARED, DECLARED, SETTLED, PUSHED_OUT };  /* sym->stage, in the order of the text */

int want_notes;
int notes_due;
char changing[9];

struct arrival {                       /* what is known at a label, from all jumps to it so far */
    struct arrival *next;
    int  label;
    int  given[MOST_WORDS];
    int  maybe[MOST_WORDS];
};

/* One trit for every variable. */
static int given[MOST_WORDS];          /* 1: it has a value, on whatever way the program came here */
static int maybe[MOST_WORDS];          /* 1: it has one on some of the ways */
static int words;
static int frame_gone;
static struct arrival *arrivals;
static struct arrival *spare;

/* --- types --- */

struct noted {
    struct noted *next;
    struct type *type;
};
static struct noted *noted;            /* the structs that were mentioned */
static struct noted **noted_end;
static int noted_count;

void notes_start(void)
{
    noted = NULL;
    noted_end = &noted;
    noted_count = 0;
}

static void put_code(struct type *t)
{
    static const char codes[] = "vctif";
    while (t->kind == Y_POINTER || t->kind == Y_ARRAY) {
        if (t->kind == Y_POINTER) {
            put_character('*');
        } else {
            put_character('[');
            put_number(t->length < 0 ? 0 : t->length);
            put_character(']');
        }
        t = t->to;
    }
    if (t->kind != Y_STRUCT) {
        put_character(t->kind <= Y_FLOAT ? codes[t->kind] : 'x');
        return;
    }
    if (t->length == 0) {              /* structs do not use it otherwise: their number */
        struct noted *n = keep(sizeof(struct noted));
        n->next = NULL;
        n->type = t;
        *noted_end = n;
        noted_end = &n->next;
        t->length = ++noted_count;
    }
    put_character('#');
    if (parts > 1) {                   /* every file counts from 1 */
        put_number(parts);
        put_character('.');
    }
    put_number(t->length);
}

/* .type cannot say what is in a struct or behind a pointer. */
void note_global(struct type *t)
{
    struct type *inner = t->kind == Y_ARRAY ? t->to : t;
    if (want_notes && inner->kind >= Y_POINTER) {
        put("\t.note\t\"G ");
        put_code(t);
        put("\"\n");
    }
}

/* At the end of the file. The list grows while it is written, since structs contain others. */
void note_structs(void)
{
    if (noted) {
        put("\n\t.text\n");
    }
    for (struct noted *n = noted; n; n = n->next) {
        struct type *t = n->type;
        if (!t->complete) {
            continue;
        }
        put("\t.note\t\"Y ");
        put_code(t);
        put(t->is_union ? " u " : " s ");
        put_number(t->size);
        put_character(' ');
        put(t->name ? t->name->text : "-");
        for (struct member *m = t->members; m; m = m->next) {
            put_character(' ');
            put(m->name ? m->name->text : "-");
            put_character(' ');
            put_number(m->offset);
            put_character(' ');
            put_code(m->type);
        }
        put("\"\n");
    }
}

/* --- where the variables are --- */

/* Only assignments give it a value; the others can also get one through a pointer. */
static int is_followed(struct sym *s)
{
    return s->taken != 1 && IS_SCALAR(s->type);
}

static int place_of(struct sym *s)
{
    if (s->home == R_NONE) {
        if (s->parameter) {
            return IN_MEMORY;
        }
        if (s->value == 0) {
            return NOT_YET;            /* nobody uses it */
        }
        if (frame_gone) {
            return NOWHERE;
        }
        if (!is_followed(s)) {
            return s->stage == NOT_DECLARED ? NOT_YET : s->stage == PUSHED_OUT ? NOWHERE : IN_MEMORY;
        }
    }
    if (given[s->word] & s->bit) {
        return s->home == R_NONE ? IN_MEMORY : changing[s->home + 4] == 2 ? NOWHERE : IN_REGISTER;
    }
    if (s->parameter) {
        return IN_MEMORY;              /* not loaded yet */
    }
    return maybe[s->word] & s->bit ? NOWHERE : NOT_YET;
}

/* The next instruction is about to be written. */
void write_places(void)
{
    int count = 0;
    notes_due = 0;
    for (struct sym *s = locals; s; s = s->next) {
        int place;
        if (s->number < 0) {
            continue;
        }
        place = place_of(s);
        if (place == s->shown) {
            continue;
        }
        s->shown = place;
        put(count++ ? " " : "\t.note\t\"W ");
        put_number(s->number);
        put_character(' ');
        if (place == IN_REGISTER) {
            put_register(s->home);
        } else if (place == IN_MEMORY) {
            put_number(s->value - 2);  /* from the return address */
        } else {
            put_character(place == NOWHERE ? '-' : '?');
        }
    }
    if (count) {
        put("\"\n");
    }
}

static void take_away(struct sym *s)
{
    if (given[s->word] & s->bit) {
        given[s->word] -= s->bit;
        notes_due = 1;
    }
}

/* s moves into a home that others have left: their blocks have ended. */
static void push_out(struct sym *s)
{
    int end = s->value + size_of(s->type);
    for (struct sym *other = locals; other; other = other->next) {
        if (other == s || other->number < 0 || other->stage < DECLARED || other->home != s->home
            || s->home == R_NONE && (other->value >= end || other->value + size_of(other->type) <= s->value)) {
            continue;
        }
        if (is_followed(other)) {
            take_away(other);
        } else {
            other->stage = PUSHED_OUT;
            notes_due = 1;
        }
    }
}

void note_declared(struct sym *s)
{
    if (!want_notes) {
        return;
    }
    s->stage = DECLARED;
    if (!is_followed(s) && s->value) {
        s->stage = SETTLED;
        push_out(s);
        notes_due = 1;
    }
}

/* Before the first instruction of an assignment to s. While it is worked out in its own register, nobody knows it. */
int start_change(struct sym *s)
{
    int outer;
    if (!want_notes) {
        return 0;
    }
    if (s->stage != SETTLED) {
        s->stage = SETTLED;
        push_out(s);
    }
    if (s->home == R_NONE) {
        return 0;
    }
    outer = changing[s->home + 4];
    if (outer == 0) {
        changing[s->home + 4] = 1;
    }
    return outer;
}

/* Now it has its value. x = (x = 3) + 1 is an assignment inside of another: "outer" is what start_change gave back. */
void end_change(struct sym *s, int outer)
{
    if (!want_notes) {
        return;
    }
    if (s->home != R_NONE) {
        if (changing[s->home + 4] == 2) {
            notes_due = 1;
        }
        changing[s->home + 4] = outer != 0;
    }
    if (s->number >= 0 && !(given[s->word] & s->bit)) {
        given[s->word] |= s->bit;
        maybe[s->word] |= s->bit;
        notes_due = 1;
    }
}

/* An instruction wrote into a register whose variable is being changed. If it was not the last one, the next one says so. */
void register_changed(const char *op, int r)
{
    if (strcmp(op, "CMP") != 0 && strcmp(op, "TST") != 0 && strcmp(op, "PUSH") != 0) {
        changing[r + 4] = 2;
        notes_due = 1;
    }
}

/* The function gives back what it borrowed: a register, or with R_SP its place on the stack. */
void note_leaving(int r)
{
    if (want_notes) {
        if (r == R_SP) {
            frame_gone = 1;
        } else {
            changing[r + 4] = 2;
        }
        notes_due = 1;
    }
}

/* --- ways that meet --- */

/* Somebody jumps to this label from here. */
void note_jump(int label)
{
    struct arrival *a;
    if (!want_notes || words == 0) {
        return;
    }
    for (a = arrivals; a && a->label != label; a = a->next) {
    }
    if (a) {
        for (int i = 0; i < words; i++) {
            a->given[i] &= given[i];
            a->maybe[i] |= maybe[i];
        }
        return;
    }
    a = spare;
    if (a) {
        spare = a->next;
    } else {
        a = take(sizeof(struct arrival));
    }
    a->label = label;
    a->next = arrivals;
    arrivals = a;
    for (int i = 0; i < words; i++) {
        a->given[i] = given[i];
        a->maybe[i] = maybe[i];
    }
}

/* The label stands here. "reached" is 1 when the instruction before it also leads here. */
void note_label(int label, int reached)
{
    struct arrival **from = &arrivals;
    struct arrival *a;
    while (*from && (*from)->label != label) {
        from = &(*from)->next;
    }
    a = *from;
    if (a == NULL) {
        return;
    }
    *from = a->next;
    a->next = spare;
    spare = a;
    for (int i = 0; i < words; i++) {
        int all = reached ? given[i] & a->given[i] : a->given[i];
        int some = reached ? maybe[i] | a->maybe[i] : a->maybe[i];
        if (all != given[i] || some != maybe[i]) {
            given[i] = all;
            maybe[i] = some;
            notes_due = 1;
        }
    }
}

/* From below, the end of a loop or a goto leads here too. The loop has given more values until then, and it may have used the
   homes of all variables whose blocks ended before "began". A goto can come from anywhere: then "began" is 0. */
void note_return(int began)
{
    if (!want_notes) {
        return;
    }
    for (struct sym *s = locals; s; s = s->next) {
        if (s->number >= 0 && s->stage != NOT_DECLARED) {
            if (!(maybe[s->word] & s->bit)) {
                maybe[s->word] |= s->bit;
                notes_due = 1;
            }
            if (!s->parameter && (began == 0 || s->to <= began)) {
                take_away(s);
            }
        }
    }
}

/* asm("...") may have written into every variable; all of them are in memory then. */
void note_assembly(void)
{
    for (struct sym *s = locals; want_notes && s; s = s->next) {
        if (s->number >= 0 && s->stage != NOT_DECLARED) {
            end_change(s, 0);
        }
    }
}

/* --- a function --- */

static void put_variable(struct sym *s, int kind)
{
    put("\t.note\t\"V ");
    put(s->name->text);
    put_character(' ');
    put_code(s->type);
    put_character(' ');
    put_character(kind);
    if (kind != 'p') {
        put_character(' ');
        put_number(LINE_OF(s->at));
        put_character(' ');
        put_number(s->last);
    }
    if (kind == 's') {
        put_character(' ');
        put(s->label);
    }
    put("\"\n");
}

/* The static variables of a function are the newest globals, the last one first. */
static void put_statics(struct sym *s, struct sym *end)
{
    if (s != end) {
        put_statics(s->next, end);
        if (s->kind == S_GLOBAL && s->depth) {
            put_variable(s, 's');
        }
    }
}

/* Behind the label of the function f. The globals from "end" on are older than it. */
void notes_begin(struct sym *f, struct sym *end)
{
    int count = 0;
    int bit = 1;
    if (!want_notes) {
        return;
    }
    put("\t.note\t\"P");
    if (strcmp(f->name->text, f->label) != 0) {
        put_character(' ');
        put(f->name->text);
    }
    put("\"\n");
    for (struct sym *s = locals; s; s = s->next) {
        s->number = s->name->text[0] && count < 18 * MOST_WORDS ? count++ : -1;
        s->stage = s->parameter ? SETTLED : NOT_DECLARED;
        s->shown = s->parameter ? IN_MEMORY : NOT_YET;
        if (s->number >= 0) {
            s->word = s->number / 18;
            if (s->number % 18 == 0) {
                bit = 1;
            }
            s->bit = bit;
            bit *= 3;                  /* a shift only counts to 13 */
            put_variable(s, s->parameter ? 'p' : 'l');
        }
    }
    put_statics(globals, end);
    words = (count + 17) / 18;
    memset(given, 0, sizeof(given));
    memset(maybe, 0, sizeof(maybe));
    memset(changing, 0, sizeof(changing));
    arrivals = NULL;
    spare = NULL;
    frame_gone = 0;
    notes_due = 0;
}

void notes_end(void)
{
    if (want_notes) {
        put("\t.note\t\"E\"\n");
    }
    memset(changing, 0, sizeof(changing));
    notes_due = 0;
}
