/* data.c - variables and strings, and what the library already calls its own. */
#include "cc.h"

int decorate;
char unit[40];

/* --- numbers and text --- */

static int column;

static void put_item(void)
{
    put(column ? ", " : "\t.tryte\t");
}

/* Trytes, as text where they are readable. */
static void put_trytes(const char *s, int count)
{
    int i = 0;
    column = 0;
    while (i < count) {
        int end = i;
        while (end < count && end - i < 60 && s[end] >= ' ' && s[end] < 127) {
            end++;
        }
        put_item();
        if (end - i > 1) {
            put_character('"');
            column += end - i;
            while (i < end) {
                int c = s[i++];
                if (c == '"' || c == '\\') {
                    put_character('\\');
                }
                put_character(c);
            }
            put_character('"');
        } else {
            put_number(s[i++]);
            column += 5;
        }
        if (column >= 60) {
            put_character('\n');
            column = 0;
        }
    }
    if (column) {
        put_character('\n');
    }
}

static void put_space(int count)
{
    if (count > 0) {
        put("\t.space\t");
        put_number(count);
        put_character('\n');
    }
}

/* --- what .type says about a variable, for whoever looks at the memory --- */

#define MOST_GROUPS 20                 /* more would only fill the symbol file: the rest is shown as trytes */

enum { TYPE_TRYTE, TYPE_CHAR, TYPE_TRIT, TYPE_WORD, TYPE_POINTER, TYPE_FLOAT };

static const char *kinds[] = { "tryte", "char", "trit", "word", "pointer", "float" };
static char group_kind[MOST_GROUPS];
static int group_count[MOST_GROUPS];
static int groups;
static int described;                  /* trytes */

/* Returns 0 when there is no room for more. Then everything behind is left out. */
static int add_group(int kind, int count, int size)
{
    if (count == 0) {
        return 1;
    }
    if (groups && group_kind[groups - 1] == kind) {
        group_count[groups - 1] += count;
    } else if (groups < MOST_GROUPS - 1) {
        group_kind[groups] = kind;
        group_count[groups++] = count;
    } else {
        return 0;
    }
    described += size;
    return 1;
}

static int kind_of(struct type *t)
{
    switch (t->kind) {
    case Y_CHAR:  return TYPE_CHAR;
    case Y_TRIT:  return TYPE_TRIT;
    case Y_INT:   return TYPE_WORD;
    case Y_FLOAT: return TYPE_FLOAT;
    }
    return TYPE_POINTER;
}

static int add_type(struct type *t)
{
    if (size_of(t) == 0) {
        return 1;
    }
    if (t->kind == Y_ARRAY) {
        if (t->to->kind != Y_ARRAY && t->to->kind != Y_STRUCT) {
            return add_group(kind_of(t->to), t->length, size_of(t));
        }
        for (int i = 0; i < t->length; i++) {
            int before = groups;
            int count = groups ? group_count[groups - 1] : 0;
            if (!add_type(t->to)) {
                return 0;
            }
            if (i && groups == before) { /* all of them are more of the same */
                int left = t->length - 1 - i;
                group_count[groups - 1] += left * (group_count[groups - 1] - count);
                described += left * size_of(t->to);
                return 1;
            }
        }
        return 1;
    }
    if (t->kind != Y_STRUCT) {
        return add_group(kind_of(t), 1, size_of(t));
    }
    if (t->is_union) {                 /* which member counts is known to the program alone */
        return add_group(TYPE_TRYTE, t->size, t->size);
    }
    for (struct member *m = t->members; m; m = m->next) {
        if (!add_type(m->type)) {
            return 0;
        }
    }
    return 1;
}

static void put_type(struct type *t)
{
    int repeat = 1;
    while (t->kind == Y_ARRAY && t->length > 0) {
        repeat *= t->length;
        t = t->to;
    }
    if (size_of(t) == 0) {
        return;
    }
    groups = 0;
    described = 0;
    add_type(t);
    if (described < size_of(t)) {
        group_kind[groups] = TYPE_TRYTE;
        group_count[groups++] = size_of(t) - described;
    }
    put("\t.type\t");
    if (groups == 1) {
        group_count[0] *= repeat;
    } else if (repeat > 1) {
        put_number(repeat);
        put(", ");
    }
    for (int i = 0; i < groups; i++) {
        put(i ? ", " : "");
        put(kinds[group_kind[i]]);
        if (group_count[i] > 1) {
            put(", ");
            put_number(group_count[i]);
        }
    }
    put_character('\n');
}

static int is_zero(struct value *v)
{
    if (v->text) {
        for (int i = 0; i < v->text->length; i++) {
            if (v->text->s[i]) {
                return 0;
            }
        }
        return 1;
    }
    return v->node == NULL && v->number == 0;
}

/* A variable with its first value. The values are in the order of their offsets. */
void write_object(struct sym *s, struct value *first)
{
    int size = size_of(s->type);
    int at = 0;
    struct value *v;
    for (v = first; v && is_zero(v); v = v->next) {
    }
    if (v == NULL) {
        begin_block(s, ".bss");
        put_type(s->type);
        if (s->name) {
            note_global(s->type);
        }
        put_space(size);
        put("\t.endfunc\n");
        return;
    }
    begin_block(s, ".data");
    put_type(s->type);
    if (s->name) {
        note_global(s->type);
    }
    v = first;
    while (v) {
        put_space(v->offset - at);
        at = v->offset;
        if (v->text) {
            int length = size_of(v->type);
            int written = v->text->length < length ? v->text->length : length;
            put_trytes(v->text->s, written);
            put_space(length - written);
            at += length;
            v = v->next;
        } else if (size_of(v->type) == 1) {
            char part[27];
            int count = 0;
            while (v && v->text == NULL && size_of(v->type) == 1 && v->offset == at && count < 27) {
                part[count++] = v->number;
                at++;
                v = v->next;
            }
            put_trytes(part, count);
        } else {
            int count = 0;
            while (v && v->text == NULL && size_of(v->type) == 2 && v->offset == at && count < 9) {
                put(count++ ? ", " : "\t.word\t");
                if (v->node) {
                    put_symbol(v->node->sym, v->node->value);
                } else {
                    put_number(v->number);
                }
                at += 2;
                v = v->next;
            }
            put_character('\n');
        }
    }
    put_space(size - at);
    put("\t.endfunc\n");
}

/* Where failed index checks of one source file go: the index is on the stack, A has the number of elements, B the line. */
static void write_helper(int file)
{
    const char *name = file_name(file);
    helped[file] = 0;
    put("\n\t.func\t");
    put_helper(file);
    put("f\n\t.data\n");
    put_helper(file);
    put("f:\n");
    put_trytes(name, strlen(name) + 1);
    put("\t.endfunc\n\n\t.func\t");
    put_helper(file);
    put("\n\t.text\n");
    put_helper(file);
    put(":\n\tMOV\tC, ");
    put_helper(file);
    put("f\n\tPUSH\tC\n\tPUSH\tB\n\tPUSH\tA\n\tLD\tA, [SP+8]\n\tPUSH\tA\n\tCALL\t__bad_index\n\t.endfunc\n");
}

void write_data(void)
{
    for (struct sym *s = globals; s; s = s->next) {
        if (s->kind == S_GLOBAL && s->defined) {
            write_object(s, s->first);
        }
    }
    for (struct sym *s = strings; s; s = s->next) {
        struct text *text = (struct text *)s->label;
        begin_block(s, ".data");
        text->s[text->length] = 0;
        put_trytes(text->s, text->length + 1);
        put("\t.endfunc\n");
    }
    for (int i = 0; i < 243; i++) {
        if (helped[i]) {
            write_helper(i);
        }
    }
    note_structs();
}

/* --- the library --- */

static char *index_text;               /* C:\LIB\LIBC.IDX: lines "name offset length", sorted by name */
static int index_length;
static char *start_names;              /* the labels of CRT0.ASM: each with a 0 behind it, and another 0 at the end */

/* A whole file with a 0 behind it, or an empty text. */
static char *read_whole(const char *name, int *length)
{
    char path[PATH_MAX];
    int handle;
    char *text;
    path_join(path, library_folder, name);
    handle = dos_open(path, O_READ);
    *length = handle < 0 ? 0 : dos_seek(handle, 0, SEEK_END);
    text = get_memory(*length + 2);
    if (handle >= 0) {
        dos_seek(handle, 0, SEEK_SET);
        dos_read(handle, text, *length);
        dos_close(handle);
    }
    text[*length] = 0;
    return text;
}

static void read_library(void)
{
    int length;
    char *from;
    char *to;
    index_text = read_whole("LIBC.IDX", &index_length);
    start_names = read_whole("CRT0.ASM", &length);
    /* Only the labels stay: words at the start of a line. */
    from = start_names;
    to = start_names;
    while (*from) {
        char *start = to;
        while (isalnum(*from) || *from == '_') {
            *to++ = *from++;
        }
        if (*from == ':' && to > start) {
            *to++ = 0;
        } else {
            to = start;
        }
        while (*from && *from++ != '\n') {
        }
    }
    *to = 0;
}

/* A static function called like one of the library gets another name, or the library would call it. */
int library_has(const char *name)
{
    int low = 0;
    int high;
    if (index_text == NULL) {
        read_library();
    }
    for (char *known = start_names; *known; known += strlen(known) + 1) {
        if (strcmp(known, name) == 0) {
            return 1;
        }
    }
    high = index_length;
    while (low < high) {
        int middle = (low + high) / 2;
        const char *a;
        const char *b = name;
        while (middle > low && index_text[middle - 1] != '\n') {
            middle--;
        }
        a = index_text + middle;
        while (*a == *b && *b) {
            a++;
            b++;
        }
        if (*b == 0 && *a == ' ') {
            return 1;
        }
        if ((*a == ' ' ? 0 : *a) > *b) {
            high = middle;
        } else {
            low = middle;
            while (low < high && index_text[low++] != '\n') {
            }
        }
    }
    return 0;
}

/* CC needs the memory for ASM. */
void forget_index(void)
{
    if (index_text) {
        free(index_text);
        free(start_names);
    }
    index_text = NULL;
}
