/* parse.c - lines, labels and directives. */
#include "asm.h"
#include "shapes.h"
#include <pack.h>
#include <tcd.h>

int section;
char *out;
char *out_end;
char *buffers[3];
int bss_size;
int block = -1;
int statement;
int has_gaps;
struct list blocks;
struct list fixes[3];
struct list spots[3];
struct list marks[3];
struct list groups;
struct list notes[3];
struct sym *labels[3];
int scope_pinned;
int includes_failed;
struct sym *being_defined;

const char *directives[] = {
    ".text", ".data", ".bss", ".org", ".equ", ".tryte", ".word", ".float", ".tcd", ".asciz", ".pack",
    ".space", ".align", ".type", ".global", ".include", ".macro", ".endm", ".func", ".endfunc", ".line",
    ".note", NULL
};

static int sizes[3];                   /* room in the buffers */
static char *ends[3];                  /* where out was when the section was left */
static struct sym *last_label[3];
static int in_function;                /* between .func and .endfunc */
static int section_before;
static int scope = 1;                    /* number of the global label that .names belong to */
static struct sym *scope_symbols;      /* the .names of this scope */
static struct name *scope_label;       /* the global label they belong to */
static int scope_fixes[3];             /* the first fix of the scope */
static int spot_line;                  /* of the newest spot in .text */
static int spot_file;
static int run_end[3];                 /* where values of the kind of the newest mark would go on, or -1 */
static int told[3];                    /* up to here .type has said what stands there */
static int told_block = -1;

/* --- buffers --- */

static void take_section(int number)
{
    section = number;
    out = ends[number];
    out_end = buffers[number] + sizes[number];
}

void save_section(void)
{
    ends[section] = out;
}

int here(void)
{
    return out - buffers[section];
}

int section_size(int number)
{
    save_section();
    return ends[number] - buffers[number];
}

/* .bss has a buffer too, but only an imaginary one: out just counts. */
void make_room(int count)
{
    int used = here();
    int room = sizes[section];
    char *larger;
    if (section == BSS || out + count <= out_end) {
        return;
    }
    room += room / 2 + count;
    larger = get_memory(room);
    memcpy(larger, buffers[section], used);
    free(buffers[section]);
    buffers[section] = larger;
    sizes[section] = room;
    out = larger + used;
    out_end = larger + room;
}

void parse_start(void)
{
    list_start(&blocks, sizeof(struct block), 200);
    for (int i = 0; i < 3; i++) {
        sizes[i] = i == BSS ? 0 : 13122;
        buffers[i] = i == BSS ? NULL : get_memory(sizes[i]);
        ends[i] = buffers[i];
        list_start(&fixes[i], sizeof(struct fix), i == TEXT ? 1000 : 200);
        list_start(&spots[i], sizeof(struct spot), i == TEXT ? 1000 : 100);
        list_start(&marks[i], sizeof(struct mark), 100);
        list_start(&notes[i], sizeof(struct note), 100);
    }
    list_start(&groups, sizeof(struct group), 200);
    take_section(TEXT);
    spot_line = -1;
}

/* Remembers which source line the next tryte comes from. */
void note_spot(void)
{
    struct spot *spot;
    if (section == TEXT) {
        if (at_line == spot_line && at_file == spot_file) {
            return;
        }
        spot_line = at_line;
        spot_file = at_file;
    } else if (spots[section].count) {
        spot = (struct spot *)spots[section].items + spots[section].count - 1;
        if (spot->line == at_line && spot->file == at_file) {
            return;
        }
    }
    spot = add_item(&spots[section]);
    spot->at = here();
    spot->line = at_line;
    spot->file = at_file;
}

/* Notes a place to fill in. It has to be called before anything behind the place is written. */
void add_fix(int kind, int at, struct value *v)
{
    struct fix *fix = add_item(&fixes[section]);
    fix->at = at;
    fix->kind = kind;
    fix->add = v->number;
    fix->target = v->ref;
    fix->to = v->kind == V_SYMBOL ? TO_SYMBOL : v->kind == V_NODE ? TO_NODE : TO_NUMBER;
}

/* --- blocks --- */

static struct block *open_block(struct name *name)
{
    struct block *b = add_item(&blocks);
    save_section();
    b->name = name;
    b->line = at_line;
    b->file = at_file;
    b->kept = 0;
    for (int i = 0; i < 3; i++) {
        b->from[i] = ends[i] - buffers[i];
        b->fix_from[i] = fixes[i].count;
    }
    block = blocks.count - 1;
    spot_line = -1;                    /* blocks can be dropped, so each names its first line itself */
    return b;
}

static void close_block(void)
{
    struct block *b;
    if (block < 0) {
        return;
    }
    b = (struct block *)blocks.items + block;
    save_section();
    for (int i = 0; i < 3; i++) {
        b->to[i] = ends[i] - buffers[i];
        b->fix_to[i] = fixes[i].count;
    }
    block = -1;
}

/* Code outside of .func stands in a nameless block that always stays. */
void need_block(void)
{
    if (block < 0) {
        open_block(NULL);
    }
}

static void begin_function(void)
{
    struct block *b;
    if (in_function) {
        b = (struct block *)blocks.items + block;
        fail(".func %s is still open. Add .endfunc before this line.", b->name->text);
    }
    if (token != T_NAME) {
        fail(".func needs a name: .func print");
    }
    close_block();
    open_block(token_name);
    in_function = 1;
    section_before = section;
    advance();
}

static void end_function(void)
{
    close_block();
    in_function = 0;
    take_section(section_before);
}

/* --- symbols --- */

struct sym *new_symbol(int is_local)
{
    static struct sym *spare;          /* symbols of closed scopes, to be used again */
    struct sym *s;
    if (is_local < 0) {                /* the scope is closed: its symbols are free */
        s = scope_symbols;
        while (s) {
            struct sym *next = s->next;
            s->next = spare;
            spare = s;
            s = next;
        }
        return NULL;
    }
    if (spare) {
        s = spare;
        spare = s->next;
    } else {
        s = keep(sizeof(struct sym));
    }
    memset(s, 0, sizeof(struct sym));
    s->block = -1;
    if (is_local) {
        s->next = scope_symbols;
        scope_symbols = s;
    }
    return s;
}

/* The symbol a name stands for here. It is added when it is new. */
struct sym *symbol_of(struct name *name)
{
    struct sym *s;
    if (name->text[0] == '.') {
        if (name->scope == scope) {
            return name->sym;
        }
        name->scope = scope;
        s = new_symbol(1);
        s->local = 1;
    } else {
        if (name->sym) {
            return name->sym;
        }
        s = new_symbol(0);
    }
    name->sym = s;
    s->name = name;
    s->line = at_line;
    s->file = at_file;
    return s;
}

/* The .names of a scope end with it. What points at them gets the plain offset instead, so the next function can
   use the same names and the same memory. */
void end_scope(void)
{
    struct sym *s;
    for (int i = 0; i < 2; i++) {
        struct fix *fix = (struct fix *)fixes[i].items + scope_fixes[i];
        struct fix *end = (struct fix *)fixes[i].items + fixes[i].count;
        for (; fix < end; fix++) {
            if (fix->to == TO_SYMBOL) {
                s = (struct sym *)fix->target;
                if (!s->local) {
                    continue;
                }
                if (s->kind == S_LABEL) {
                    fix->to = s->section;
                    fix->target = s->value;
                } else {
                    /* layout.c reports it if the block is used, and then wants to know the others of the scope. */
                    scope_pinned = 1;
                    s->value = (int)scope_label;
                    s->expression = (struct node *)scope_symbols;
                }
            }
        }
        scope_fixes[i] = fixes[i].count;
    }
    if (!scope_pinned) {
        new_symbol(-1);
    }
    scope_symbols = NULL;
    scope_pinned = 0;
    scope++;
}

static void define_label(struct name *name)
{
    struct sym *s;
    int is_local = name->text[0] == '.';
    if (!is_local) {
        end_scope();
        scope_label = name;
    }
    s = symbol_of(name);
    if (s->kind != S_UNDEFINED) {
        fail("'%s' is already defined at %s(%d).%s", name->text, file_name(s->file), s->line,
             is_local ? "" : " A name that starts with a dot is local to the label before it.");
    }
    need_block();
    s->kind = S_LABEL;
    s->line = at_line;
    s->file = at_file;
    s->section = section;
    s->value = here();
    s->block = block;
    if (!is_local) {
        if (last_label[section]) {
            last_label[section]->next = s;
        } else {
            labels[section] = s;
        }
        last_label[section] = s;
    }
}

/* --- directives --- */

void expect_end(void)
{
    if (token != T_END) {
        fail("Nothing more was expected here, but found %s. A comment starts with ';'.", token_text());
    }
}

static void no_values_in_bss(void)
{
    if (section == BSS) {
        fail("The .bss section holds no values, only .space. Put this in .data.");
    }
    need_block();
    if (section == TEXT || listing) {
        note_spot();
    }
}

/* In the order of DataKind on the PC. The packings follow in the order of their numbers in pack.h. */
enum { TYPE_TRYTE, TYPE_CHAR, TYPE_TRIT, TYPE_WORD, TYPE_POINTER, TYPE_FLOAT, TYPE_TCD, TYPE_SELF, TYPE_PACKED };

const char *data_kinds[] = {
    "tryte", "char", "trit", "word", "pointer", "float", "tcd", "self",
    "base64dense", "base64", "lower", "upper", "ascii", "unicode", "bytes", "digits", "symbols", "wide", NULL
};

static int kind_size(int kind)
{
    return kind >= TYPE_WORD && kind <= TYPE_TCD ? 2 : 1;
}

static int kind_named(int first)
{
    for (int i = first; token == T_NAME && data_kinds[i]; i++) {
        if (stricmp(token_name->text, data_kinds[i]) == 0) {
            return i;
        }
    }
    return -1;
}

static void add_group(int kind, int count)
{
    struct group *group = add_item(&groups);
    group->kind = kind;
    group->count = count;
}

static struct mark *add_mark(int at)
{
    struct mark *mark = add_item(&marks[section]);
    mark->at = at;
    mark->block = block;
    mark->repeat = 1;
    mark->first = groups.count;
    mark->groups = 1;
    return mark;
}

/* The values from there up to here are of this kind, unless .type knows better. Values in a row are one mark. */
static void mean(int kind, int from)
{
    int count = (here() - from) / kind_size(kind);
    struct mark *last = (struct mark *)marks[section].items + marks[section].count - 1;
    if (told_block == block && from < told[section]) {
        return;
    }
    if (from == run_end[section] && marks[section].count && last->block == block
        && ((struct group *)groups.items + last->first)->kind == kind) {
        ((struct group *)groups.items + last->first)->count += count;
    } else {
        add_mark(from);
        add_group(kind, count);
    }
    run_end[section] = here();
}

static void put_word(int value)
{
    make_room(2);
    *(int *)out = value;
    out += 2;
}

/* Returns 1 when there was text among them. */
static int parse_trytes(void)
{
    struct value v;
    int has_text = 0;
    no_values_in_bss();
    do {
        if (token == T_STRING) {
            has_text = 1;
            make_room(string_length);
            memcpy(out, string_text, string_length);
            out += string_length;
            advance();
            continue;
        }
        parse_expression(&v);
        if (is_real) {
            fail("A number with a point takes a word. Use .float.");
        }
        make_room(1);
        if (v.kind == V_NUMBER) {
            if (v.number < -TRYTE_MAX || v.number > TRYTE_MAX) {
                fail("%d does not fit in a tryte (-%d to %d). Use .word for larger numbers.", v.number, TRYTE_MAX, TRYTE_MAX);
            }
            *out++ = v.number;
        } else {
            note_spot();
            add_fix(K_TRYTE, here(), &v);
            *out++ = 0;
        }
    } while (accept(','));
    return has_text;
}

static void parse_words(void)
{
    struct value v;
    no_values_in_bss();
    do {
        if (token == T_STRING) {
            fail("Text goes into .tryte or .asciz, one tryte per character.");
        }
        parse_expression(&v);
        if (v.kind != V_NUMBER) {
            note_spot();
            add_fix(K_WORD, here(), &v);
        }
        put_word(v.number);
    } while (accept(','));
}

/* A value that is needed now, because it is changed before it is stored. */
static int parse_known(const char *what)
{
    struct value v;
    if (token == T_STRING || token == T_END) {
        fail("Expected %s, but found %s.", what, token_text());
    }
    parse_expression(&v);
    if (v.kind != V_NUMBER) {
        fail("The value must be known here: write %s, not a name.", what);
    }
    return v.number;
}

/* The type float of Tern C, one word each. */
static void parse_floats(void)
{
    no_values_in_bss();
    do {
        int value = parse_known("a number such as 2.5");
        if (!is_real) {
            float converted = value;
            value = *(int *)&converted;
        }
        put_word(value);
    } while (accept(','));
}

static void parse_decimals(void)
{
    no_values_in_bss();
    do {
        int value = parse_known("a whole number");
        if (is_real) {
            fail(".tcd stores whole numbers. For a price, store the cents.");
        }
        if (value < -TCD_MAX || value > TCD_MAX) {
            fail("A word holds six decimal digits, -%d to %d.", TCD_MAX, TCD_MAX);
        }
        put_word(tcd(value));
    } while (accept(','));
}

#define packings (data_kinds + TYPE_PACKED)

struct part {
    int packing;
    int from;                          /* in the list of characters */
};

static int packing_named(void)
{
    int kind = kind_named(TYPE_PACKED);
    return kind < 0 ? -1 : kind - TYPE_PACKED;
}

/* Takes this word and the comma after it. */
static int accept_word(const char *word)
{
    if (token != T_NAME || stricmp(token_name->text, word) != 0) {
        return 0;
    }
    advance();
    if (!accept(',')) {
        fail("A comma was expected after %s.", word);
    }
    return 1;
}

/* The end of a wide text, and characters that do not fit in a tryte: pack() cannot do these. */
static void put_wide(int *c, int count, int flags)
{
    make_room(2 * count + 5);
    if (flags) {
        out[0] = 16400 + PACK_WIDE;
        out[1] = flags & PACK_MORE ? 2 * count : 0;
        out += 2;
    }
    while (count--) {
        put_word(*c++);
    }
    if (!(flags & PACK_MORE)) {
        put_word(0);
    }
}

static void put_packed(int packing, int *c, int count, int flags)
{
    char *text;
    int size;
    int bad = -1;
    for (int i = 0; i < count && bad < 0; i++) {
        if (c[i] < (packing != PACK_BYTES) || c[i] > (packing == PACK_WIDE ? 0x10FFFF : TRYTE_MAX)) {
            bad = i;
        }
    }
    if (bad < 0 && packing == PACK_WIDE) {
        put_wide(c, count, flags & (PACK_SELF | PACK_MORE));
        return;
    }
    if (bad < 0) {
        text = get_memory(count + 1);
        for (int i = 0; i < count; i++) {
            text[i] = c[i];
        }
        make_room(count + 8);
        size = pack(out, text, count, packing, flags);
        free(text);
        if (size >= 0) {
            out += size;
            return;
        }
        bad = -1 - size;
    }
    if (c[bad] == ' ' && (packing == PACK_LOWER || packing == PACK_UPPER || packing == PACK_SYMBOLS)) {
        fail("Three blanks fall into one tryte, which would end the text. Let the text name its packing (self), then it is counted.");
    }
    if (c[bad] > ' ' && c[bad] < 127) {
        fail("The packing %s has no character '%c'.", packings[packing], c[bad]);
    }
    fail("The packing %s has no character U+%04X.%s", packings[packing], c[bad],
         packing == PACK_UNICODE && c[bad] > 0 ? " Use wide." : "");
}

static void read_packed(struct list *text, struct list *parts, int self)
{
    int found = 0;                     /* a text after a packing, even an empty one */
    do {
        int packing = packing_named();
        if (packing >= 0) {
            struct part *part;
            if (parts->count && !self) {
                fail("Only a text that names its packings can change them. Write .pack self, and then the packings and texts.");
            }
            part = add_item(parts);
            part->packing = packing;
            part->from = text->count;
            advance();
        } else if (parts->count == 0) {
            fail("%s%s%sWrite .pack, a packing and a text. The packings are base64dense, base64, lower, upper, ascii, unicode, bytes, digits, symbols, wide.",
                 token == T_NAME ? "There is no packing " : "", token == T_NAME ? token_name->text : "", token == T_NAME ? ". " : "");
        } else if (token == T_STRING) {
            found = 1;                 /* its characters are in the list already */
            advance();
        } else {
            int c = parse_known("a text or the number of a character");
            found = 1;
            *(int *)add_item(text) = c;
        }
    } while (accept(','));
    if (!found) {
        fail("Write a text after the packing: .pack ascii, \"hello\"");
    }
}

/* .pack [repeat,] packing, "text", number, ...
   .pack self, [repeat,] packing, "text", packing, "text" ... names the packings in the text itself. */
static int parse_packed(void)
{
    static struct list text;
    static struct list parts;
    struct part *p;
    int last = -1;
    int flags;
    int self;
    if (!text.items) {
        list_start(&text, sizeof(int), 81);
        list_start(&parts, sizeof(struct part), 9);
    }
    text.count = 0;
    parts.count = 0;
    no_values_in_bss();
    wide_text = &text;
    self = accept_word("self");
    flags = accept_word("repeat") ? PACK_REPEAT : 0;
    self = self || accept_word("self");
    read_packed(&text, &parts, self);
    wide_text = NULL;
    expect_end();
    p = (struct part *)parts.items;
    for (int i = 0; i < parts.count; i++) {
        if ((i + 1 < parts.count ? p[i + 1].from : text.count) > p[i].from) {
            last = i;                  /* the last part that is not empty */
        }
    }
    if (last < 0) {
        put_packed(p->packing, NULL, 0, self ? flags | PACK_SELF : flags);
        return self ? TYPE_SELF : TYPE_PACKED + p->packing;
    }
    for (int i = 0; i <= last; i++) {
        int count = (i + 1 < parts.count ? p[i + 1].from : text.count) - p[i].from;
        if (count) {
            put_packed(p[i].packing, (int *)text.items + p[i].from, count,
                       flags | (i < last ? PACK_MORE : self ? PACK_SELF : 0));
        }
    }
    return self ? TYPE_SELF : TYPE_PACKED + p->packing;
}

static void parse_text(void)
{
    if (token != T_STRING) {
        fail("Write the text between double quotes: .asciz \"hello\"");
    }
    no_values_in_bss();
    make_room(string_length + 1);
    memcpy(out, string_text, string_length + 1);
    out += string_length + 1;
    advance();
}

#define MOST_ZEROS 243                 /* longer gaps are not stored */

static void parse_gap(int kind)
{
    struct value v;
    if (token == T_END) {
        fail("This directive needs a number of trytes.");
    }
    parse_expression(&v);
    if (is_real) {
        fail("This needs a whole number.");
    }
    need_block();
    run_end[section] = -1;
    if (v.kind == V_NUMBER) {
        if (kind == K_SPACE && (v.number < 0 || v.number > SIZE_LIMIT)) {
            fail(".space takes 0 to %d trytes, not %d.", SIZE_LIMIT, v.number);
        }
        if (kind == K_ALIGN && (v.number < 1 || v.number > SIZE_LIMIT)) {
            fail(".align takes 1 to %d trytes, not %d.", SIZE_LIMIT, v.number);
        }
        if (kind == K_SPACE && section == BSS) {
            out += v.number;
            return;
        }
        if (kind == K_SPACE && v.number <= MOST_ZEROS) {
            if (section == TEXT && v.number) {
                note_spot();
            }
            make_room(v.number);
            memset(out, 0, v.number);
            out += v.number;
            return;
        }
    }
    if (v.kind == V_NUMBER && kind == K_SPACE) {
        told[section] -= v.number - 1; /* it is counted in the buffer, where a long gap is one tryte */
    }
    make_room(1);
    note_spot();
    add_fix(kind, here(), &v);
    if (section != BSS) {
        *out = 0;
    }
    out++;
    has_gaps |= section == TEXT;
}

static int parse_count(void)
{
    int count = parse_known("a kind of data or a number of values");
    if (is_real || count < 1 || count > SIZE_LIMIT) {
        fail("The number of values goes from 1 to %d.", SIZE_LIMIT);
    }
    return count;
}

/* .type [repeat,] kind [, count] [, kind [, count]] ... says what stands here, for whoever looks at the memory.
   It changes nothing in the program. */
static void parse_type(void)
{
    struct mark *mark;
    int repeat = 1;
    int size = 0;
    int first = groups.count;
    int goes_on;
    if (token != T_NAME && token != T_END) {
        repeat = parse_count();
        accept(',');
    }
    do {
        int kind = kind_named(0);
        int count = 1;
        if (kind < 0) {
            fail("%s%s%sThe kinds are tryte, char, trit, word, pointer, float, tcd, self, base64dense, base64, lower, upper, ascii, unicode, bytes, digits, symbols, wide.",
                 token == T_NAME ? "There is no kind of data called " : "Name the kind of data",
                 token == T_NAME ? token_name->text : "", ". ");
        }
        advance();
        goes_on = accept(',');
        if (goes_on && token != T_NAME) {
            count = parse_count();
            goes_on = accept(',');
        }
        add_group(kind, count);
        size += count * kind_size(kind);
        if (size > SIZE_LIMIT / repeat) {
            fail("This type is larger than all memory.");
        }
    } while (goes_on);
    need_block();
    mark = add_mark(here());
    mark->repeat = repeat;
    mark->first = first;
    mark->groups = groups.count - first;
    run_end[section] = -1;
    if (told_block != block) {
        told_block = block;
        told[TEXT] = told[DATA] = told[BSS] = 0;
    }
    told[section] = here() + repeat * size;
}

/* .note "V 1 count i p": a line for the .SYM file. It gets the address of this place. */
static void parse_note(void)
{
    struct note *note;
    if (token != T_STRING || string_length == 0 || !strchr("PEVWYG", *string_text) || string_length > 1 && string_text[1] != ' '
        || strchr(string_text, '\n')) {
        fail("Write .note \"X text\" with one of the letters PEVWYG for X. Compilers use it to tell the debugger about variables.");
    }
    need_block();
    note = add_item(&notes[section]);
    note->at = here();
    note->block = block;
    note->length = string_length;
    note->text = keep(string_length);
    memcpy(note->text, string_text, string_length);
    advance();
}

static int same_node(struct node *a, struct node *b)
{
    if (a == NULL || b == NULL) {
        return a == b;
    }
    return a->op == b->op && a->number == b->number && same_node(a->left, b->left) && same_node(a->right, b->right);
}

static void parse_constant(void)
{
    struct sym *s;
    struct value v;
    int is_new;
    if (token != T_NAME) {
        fail("Write a constant as .equ name, value");
    }
    s = symbol_of(token_name);
    if (s->kind == S_LABEL) {
        fail("'%s' is already a label at %s(%d).", s->name->text, file_name(s->file), s->line);
    }
    is_new = s->kind == S_UNDEFINED;
    if (is_new) {
        /* Defined before its value is read, so that a mistake in the value is reported once and not at every use. */
        s->kind = S_CONSTANT;
        s->line = at_line;
        s->file = at_file;
        being_defined = s;
    }
    advance();
    if (!accept(',')) {
        fail("Write a constant as .equ name, value");
    }
    parse_expression(&v);
    being_defined = NULL;
    if (is_new) {
        s->value = v.number;
        s->real = is_real;
        if (v.kind != V_NUMBER) {
            s->kind = S_EXPRESSION;
            s->expression = make_node(&v);
        }
    } else if (v.kind == V_NUMBER ? s->kind != S_CONSTANT || v.number != s->value
               : s->kind != S_EXPRESSION || !same_node(s->expression, make_node(&v))) {
        fail("'%s' is already %d, set at %s(%d), and cannot become %d.", s->name->text, s->value, file_name(s->file),
             s->line, v.number);
    }
}

static void parse_line_mark(void)
{
    static const char *known = "";
    static char written[45];           /* " \"file.c\"" as in the line before */
    static int length;
    int number;
    char *start = cursor;
    if (token != T_NUMBER) {
        fail("Write .line number \"file.c\"");
    }
    number = token_number;
    /* Every third line of compiled code is a .line, nearly always with the same file as before. */
    if (length && overridden && !listing && same_text(start, written, length) && start[length] == '\n') {
        cursor += length;
        token = T_END;
        at_line = number;
        return;
    }
    advance();
    if (token != T_STRING) {
        fail("Write .line number \"file.c\"");
    }
    if (listing) {                     /* a listing is about the assembly file itself */
        advance();
        return;
    }
    if (!overridden || strcmp(known, string_text) != 0) {
        at_file = file_number(string_text);
        known = file_name(at_file);
        overridden = 1;
        length = cursor - start < sizeof(written) ? cursor - start : 0;
        memcpy(written, start, length);
    }
    at_line = number;
    advance();
}

static void parse_include(void)
{
    char path[PATH_MAX];
    char name[PATH_MAX];
    if (token != T_STRING) {
        fail("Write the file name between double quotes: .include \"file.asm\"");
    }
    if (string_length > 80) {
        fail("This file name is too long.");
    }
    strcpy(name, string_text);
    advance();
    expect_end();
    if (strchr(name, ':') || name[0] == '\\' || name[0] == '/') {
        strcpy(path, name);
    } else {
        path_folder(file_name(file), path);
        strlcat(path, name, sizeof(path));
    }
    if (!read_file(path)) {
        path_join(path, library_path, name);
        if (!read_file(path)) {
            includes_failed = 1;
            fail("Cannot find the file \"%s\".", name);
        }
    }
}

static void parse_directive(struct name *name)
{
    if (name->kind != W_DIRECTIVE) {
        const char *near = NULL;
        int best = nearest_limit(name->text);
        for (int i = 0; directives[i]; i++) {
            int d = distance(name->text, directives[i]);
            if (d < best) {
                best = d;
                near = directives[i];
            }
        }
        if (near) {
            fail("Unknown directive %s. Did you mean %s?", name->text, near);
        }
        fail("Unknown directive %s. If it is a local label, put a colon after it.", name->text);
    }
    switch (name->meaning) {
    case D_TEXT:
    case D_DATA:
    case D_BSS:
        save_section();
        take_section(name->meaning - D_TEXT);
        break;
    case D_ORG:
        fail(".org only works in absolute builds (ROM, boot sector, kernel). The loader decides where a program goes.");
    case D_EQU:
        parse_constant();
        break;
    case D_TRYTE:
        if (parse_trytes()) {
            mean(TYPE_CHAR, statement);
        }
        break;
    case D_WORD:
        parse_words();
        mean(TYPE_WORD, statement);
        break;
    case D_FLOAT:
        parse_floats();
        mean(TYPE_FLOAT, statement);
        break;
    case D_TCD:
        parse_decimals();
        mean(TYPE_TCD, statement);
        break;
    case D_PACK:
        mean(parse_packed(), statement);
        break;
    case D_ASCIZ:
        parse_text();
        mean(TYPE_CHAR, statement);
        break;
    case D_SPACE:
        parse_gap(K_SPACE);
        break;
    case D_ALIGN:
        parse_gap(K_ALIGN);
        break;
    case D_TYPE:
        parse_type();
        break;
    case D_GLOBAL:
        do {
            if (token != T_NAME) {
                fail("Write the names after .global, separated by commas.");
            }
            advance();
        } while (accept(','));
        break;
    case D_INCLUDE:
        parse_include();
        return;
    case D_MACRO:
        define_macro();
        return;
    case D_ENDM:
        fail(".endm without a .macro before it.");
    case D_FUNC:
        begin_function();
        break;
    case D_ENDFUNC:
        if (!in_function) {
            fail(".endfunc without a .func before it.");
        }
        end_function();
        break;
    case D_LINE:
        parse_line_mark();
        break;
    case D_NOTE:
        parse_note();
        break;
    }
    expect_end();
}

/* --- lines --- */

void parse_lines(void)
{
    being_defined = NULL;
    wide_text = NULL;                  /* an error may have left it set */
    while (next_line()) {
        advance();
        if (token == T_NAME && (*cursor == ':' || *cursor == ' ' && cursor[1] <= ':' && followed_by(':'))) {
            define_label(token_name);
            advance();
            advance();
        }
        if (token == T_END) {
            continue;
        }
        if (token != T_NAME) {
            fail("A line starts with a label, an instruction or a directive, not with %s.", token_text());
        }
        statement = here();
        if (token_name->kind == W_INSTRUCTION) {
            parse_instruction(token_name);
        } else if (token_name->text[0] == '.') {
            struct name *name = token_name;
            advance();
            parse_directive(name);
        } else {
            use_macro(token_name);
        }
    }
}

/* Every source file starts in .text and outside of any block. */
void source_start(void)
{
    save_section();
    take_section(TEXT);
    overridden = 0;
    end_scope();
    scope_label = NULL;
}

void source_end(void)
{
    if (in_function) {
        struct block *b = (struct block *)blocks.items + block;
        error_at(b->file, b->line, ".func %s is not closed. Add .endfunc after it.", b->name->text);
        end_function();
    }
    close_block();
    end_scope();
}
