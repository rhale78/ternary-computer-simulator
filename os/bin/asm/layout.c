/* layout.c - three questions between reading and writing: which blocks are used, which jumps need the long form,
   and where does everything go.

   Offsets in the buffers and addresses in the program differ because blocks are left out, jumps grow and gaps are
   not stored. A list of points per section says by how much, from which offset on. */
#include "asm.h"

struct point {
    int at;                            /* from this offset on ... */
    int move;                          /* ... add this to get the address */
};

int text_end;
int data_end;
int bss_end;
int fixing = -1;                       /* offset of the fix being worked on, for messages */
int fixing_section;
int stack_size = 6561;
int trusted;
int checked;
int has_windows;

static struct list points[3];
static struct list used;               /* numbers of the blocks that stay */
static int placed;                     /* addresses are known */
static int near_point[3];              /* the point used last: questions come mostly in order */
static int grown;

/* Which line does this offset come from? For messages about fixes. */
void find_spot(void)
{
    struct spot *spot = (struct spot *)spots[fixing_section].items;
    int low = 0;
    int high = spots[fixing_section].count;
    while (low < high) {
        int middle = (low + high) / 2;
        if (spot[middle].at <= fixing) {
            low = middle + 1;
        } else {
            high = middle;
        }
    }
    at_line = low ? spot[low - 1].line : 0;
    at_file = low ? spot[low - 1].file : 0;
    overridden = 0;
    in_macro = NULL;
    fixing = -1;
}

/* --- what is used --- */

static void keep_block(int number)
{
    struct block *b = (struct block *)blocks.items + number;
    if (!b->kept) {
        b->kept = 1;
        *(int *)add_item(&used) = number;
    }
}

static const char *near_name;
static int near_distance;

static void compare(const char *word, int length, struct name *other)
{
    int d = other->length - length;
    if (d <= 2 && d >= -2 && (d = distance(word, other->text)) < near_distance) {
        near_distance = d;
        near_name = other->text;
    }
}

static void undefined(struct sym *s)
{
    const char *word = s->name->text;
    int length = s->name->length;
    near_name = NULL;
    near_distance = nearest_limit(word);
    if (s->local) {
        for (struct sym *other = (struct sym *)s->expression; other; other = other->next) {
            if (other->kind != S_UNDEFINED && other->name) {
                compare(word, length, other->name);
            }
        }
    }
    for (int i = 0; i < blocks.count; i++) {
        struct block *b = (struct block *)blocks.items + i;
        if (b->name == s->name) {
            fail("'%s' is not defined. There is a .func %s, but it needs the label %s: inside.", word, word, word);
        }
    }
    for (int i = 0; i < 3 && !s->local; i++) {
        for (struct sym *other = labels[i]; other; other = other->next) {
            compare(word, length, other->name);
        }
    }
    if (near_name) {
        fail("'%s' is not defined. Did you mean '%s'?%s", word, near_name,
             near_distance == 0 ? " Capital and small letters differ in symbols." : "");
    }
    if (s->local && s->value) {
        fail("'%s' is not defined under the label %s.", word, ((struct name *)s->value)->text);
    }
    fail("'%s' is not defined.", word);
}

static void follow_node(struct node *node);

static void follow(struct sym *s)
{
    if (s->seen) {
        return;
    }
    s->seen = 1;
    if (s->kind == S_UNDEFINED) {
        int at = fixing;
        int in = fixing_section;
        fixing = -1;
        if (!s->local && !(sharing && shared_find(s))) {
            library_fetch(s->name);
        }
        fixing = at;
        fixing_section = in;
        if (s->kind == S_UNDEFINED) {
            undefined(s);
        }
    }
    if (s->kind == S_LABEL) {
        keep_block(s->block);
    } else if (s->kind == S_EXPRESSION) {
        follow_node(s->expression);
    }
}

static void follow_node(struct node *node)
{
    if (node->op == N_SYMBOL) {
        follow((struct sym *)node->number);
    }
    if (node->left) {
        follow_node(node->left);
    }
    if (node->right) {
        follow_node(node->right);
    }
}

static int next_section;
static int next_fix;
static int next_used;

/* Follows everything the used blocks mention. Fetching from the library adds to all lists, so nothing here may hold
   on to a pointer. The position is global because an error comes back here through longjmp. */
static void follow_all(void)
{
    while (next_used < used.count) {
        int number = ((int *)used.items)[next_used];
        while (next_section < 3) {
            struct block *b = (struct block *)blocks.items + number;
            if (next_fix < b->fix_from[next_section]) {
                next_fix = b->fix_from[next_section];
            }
            while (next_fix < ((struct block *)blocks.items + number)->fix_to[next_section]) {
                struct fix *fix = (struct fix *)fixes[next_section].items + next_fix++;
                if (fix->to == TO_SYMBOL) {
                    struct sym *s = (struct sym *)fix->target;
                    if (!s->seen) {
                        fixing = fix->at;
                        fixing_section = next_section;
                        follow(s);
                    }
                } else if (fix->to == TO_NODE) {
                    fixing = fix->at;
                    fixing_section = next_section;
                    follow_node((struct node *)fix->target);
                }
            }
            next_section++;
            next_fix = 0;
        }
        next_section = 0;
        next_used++;
    }
    fixing = -1;
}

void find_used(void)
{
    jmp_buf again;
    struct sym *start = name_of("_start")->sym;
    list_start(&used, sizeof(int), 200);
    for (int i = 0; i < blocks.count; i++) {
        if (((struct block *)blocks.items + i)->name == NULL) {
            keep_block(i);
        }
    }
    if (start && start->kind == S_LABEL) {
        keep_block(start->block);
    }
    recover = &again;
    setjmp(again);
    follow_all();
}

/* --- where it goes --- */

static void add_point(int section, int at, int move)
{
    struct list *list = &points[section];
    struct point *point = (struct point *)list->items + list->count - 1;
    if (list->count == 0 || point->at != at) {
        point = add_item(list);
        point->at = at;
    }
    point->move = move;
}

int final_address(int section, int offset)
{
    struct point *low;
    int count;
    if (!placed) {
        fail("This needs a plain constant. A label does not have its final address yet when the space is set aside.");
    }
    low = (struct point *)points[section].items + near_point[section];
    count = points[section].count - near_point[section];
    if (low->at <= offset) {
        if (count == 1 || offset < low[1].at) {
            return offset + low->move;
        }
        if (count == 2 || offset < low[2].at) {
            near_point[section]++;
            return offset + low[1].move;
        }
    }
    low = (struct point *)points[section].items;
    count = points[section].count;
    while (count > 1) {                /* the point we want is among count points from low on */
        int half = count / 2;
        if (low[half].at <= offset) {
            low += half;
            count -= half;
        } else {
            count = half;
        }
    }
    near_point[section] = low - (struct point *)points[section].items;
    return offset + low->move;
}

/* Gives every block its address, with the sizes as they are now. */
static void place(void)
{
    int base = 0;
    for (int s = 0; s < 3; s++) {
        int move = base;
        int size = section_size(s);
        int gaps = s == TEXT ? has_gaps || grown : 1;
        points[s].count = 0;
        near_point[s] = 0;
        add_point(s, 0, move);
        for (int i = 0; i < blocks.count; i++) {
            struct block *b = (struct block *)blocks.items + i;
            if (b->from[s] == b->to[s]) {
                continue;
            }
            if (!b->kept) {
                move -= b->to[s] - b->from[s];
                add_point(s, b->to[s], move);
                continue;
            }
            if (gaps) {
                struct fix *fix = (struct fix *)fixes[s].items + b->fix_from[s];
                struct fix *end = (struct fix *)fixes[s].items + b->fix_to[s];
                for (; fix < end; fix++) {
                    if (fix->kind == K_GROWN) {
                        move++;
                        add_point(s, fix->at + 2, move);
                    } else if (fix->kind == K_SPACE) {
                        move += fix->add - 1;
                        add_point(s, fix->at + 1, move);
                    } else if (fix->kind == K_ALIGN) {
                        int rest = (fix->at + move - base) % fix->add;
                        move += (rest ? fix->add - rest : 0) - 1;
                        add_point(s, fix->at + 1, move);
                    }
                }
            }
        }
        base = size + move;
        if (base > SIZE_LIMIT) {
            fatal("The program is larger than the whole memory of %d trytes.", SIZE_LIMIT);
        }
        if (s == TEXT) {
            text_end = base;
        } else if (s == DATA) {
            data_end = base;
        } else {
            bss_end = base;
        }
    }
}

/* Where a fix points to. bases says how often the load address is contained in the result: 1 for an address. */
int fix_value(struct fix *fix, int *bases)
{
    *bases = 0;
    space = 0;
    switch (fix->to) {
    case TO_SYMBOL:
        return symbol_value((struct sym *)fix->target, bases) + fix->add;
    case TO_NODE:
        return evaluate((struct node *)fix->target, bases);
    case TO_NUMBER:
        return fix->add;
    }
    *bases = 1;
    space = 0;
    return final_address(fix->to, fix->target) + fix->add;
}

/* Jumps shorter than this in the buffer always reach: at worst every jump between grows from 2 trytes to 3. */
#define SURELY_NEAR 6500

/* Lengthens the jumps that do not reach their target. Returns how many there were. */
static int grow_jumps(void)
{
    int count = 0;
    for (int i = 0; i < blocks.count; i++) {
        struct block *b = (struct block *)blocks.items + i;
        struct fix *fix = (struct fix *)fixes[TEXT].items + b->fix_from[TEXT];
        struct fix *end = (struct fix *)fixes[TEXT].items + b->fix_to[TEXT];
        if (!b->kept) {
            continue;
        }
        for (; fix < end; fix++) {
            int away;
            int bases;
            if (fix->kind != K_JUMP) {
                continue;
            }
            if (!has_gaps && fix->to <= TO_SYMBOL) {
                int target = fix->target;
                int in = fix->to;
                if (in == TO_SYMBOL) {
                    struct sym *s = (struct sym *)target;
                    in = s->kind == S_LABEL ? s->section : BSS;
                    target = s->value;
                }
                away = target + fix->add - fix->at;
                if (in == TEXT && away < SURELY_NEAR && away > -SURELY_NEAR) {
                    continue;
                }
            }
            fixing = fix->at;
            fixing_section = TEXT;
            away = fix_value(fix, &bases) - (final_address(TEXT, fix->at) + 2);
            if (space || away > TRYTE_MAX || away < -TRYTE_MAX) {       /* a library is always far away */
                fix->kind = K_GROWN;
                count++;
            }
        }
    }
    fixing = -1;
    return count;
}

/* .space and .align with a constant that was defined later. */
static void settle_gaps(void)
{
    for (int s = 0; s < 3; s++) {
        struct fix *fix = (struct fix *)fixes[s].items;
        if (s == TEXT && !has_gaps) {
            continue;
        }
        for (int i = fixes[s].count; i > 0; i--) {
            if (fix->kind >= K_SPACE && fix->to != TO_NUMBER) {
                int bases;
                fixing = fix->at;
                fixing_section = s;
                fix->add = fix_value(fix, &bases);
                if (bases) {
                    fail("This needs a plain constant. An address in a shared library is none.");
                }
                fix->to = TO_NUMBER;
                if (fix->add < (fix->kind == K_ALIGN) || fix->add > SIZE_LIMIT) {
                    fail("%s takes %d to %d trytes, not %d.", fix->kind == K_ALIGN ? ".align" : ".space",
                         fix->kind == K_ALIGN, SIZE_LIMIT, fix->add);
                }
            }
            fix++;
        }
    }
    fixing = -1;
}

/* What a program asks of the loader: .equ __stack, n for more stack than usual, and .equ __trusted, 1 for instructions
   and memory that ordinary programs may not use. WIN looks for .equ __windows, 1, which comes with gui_start().
   CC /B writes .equ __checked, 1, and WHICH shows it. */
static void find_setting(char *name, int *setting, int limit, int example)
{
    struct sym *s = name_of(name)->sym;
    int bases = 0;
    if (s == NULL || s->kind == S_UNDEFINED) {
        return;
    }
    at_file = s->file;
    at_line = s->line;
    overridden = 0;
    in_macro = NULL;
    *setting = symbol_value(s, &bases);
    if (bases || s->kind == S_LABEL) {
        fail("%s is a number and not an address: .equ %s, %d", name, name, example);
    }
    if (*setting < 0 || *setting > limit) {
        fail("%s takes 0 to %d, not %d.", name, limit, *setting);
    }
}

/* Returns 0 after an error. */
int lay_out(void)
{
    jmp_buf failed;
    struct sym *windows = name_of("gui_start")->sym;
    recover = &failed;
    if (setjmp(failed)) {
        return 0;
    }
    for (int s = 0; s < 3; s++) {
        list_start(&points[s], sizeof(struct point), s == BSS ? 27 : 200);
    }
    settle_gaps();
    placed = 1;
    place();
    while (grow_jumps()) {
        grown = 1;
        place();
    }
    find_setting("__stack", &stack_size, SIZE_LIMIT, 6561);
    find_setting("__trusted", &trusted, 1, 1);
    has_windows = windows != NULL && windows->kind == S_IMPORT;        /* then the .equ went into the library */
    find_setting("__windows", &has_windows, 1, 1);
    find_setting("__checked", &checked, 1, 1);
    return 1;
}
