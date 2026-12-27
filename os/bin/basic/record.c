/* record.c - TYPE ... END TYPE. There are no records while a program runs: a variable P of a TYPE with the fields NAME and AGE
   is simply two variables, P.NAME and P.AGE, and an array of records is an array for each field. Whole records are copied,
   exchanged, handed to a SUB and written to files field by field, and the code for that is made here. */
#include "basic.h"

#define MOST_RECORDS 40
#define MOST_FIELDS  500

/* The fields of a field that is a record itself are there too, as HOME.X. The field HOME has a `record` then. */
struct field {
    char name[NAME_MAX];
    char character;                    /* of its type: % & $ or 0 */
    char record;
    int  fixed;
};
struct record {
    char name[NAME_MAX];
    int  first;
    int  count;
    int  size;                         /* in a file; -1 when a text has no fixed length */
};

static struct record records[MOST_RECORDS + 1];
static struct field fields[MOST_FIELDS];
int record_count;                      /* number 0 is not used */
static int field_count;

/* --- TYPE --- */

void records_clear(void)
{
    record_count = 0;
    field_count = 0;
}

int find_record(const char *name)
{
    for (int i = 1; i <= record_count; i++) {
        if (strcmp(records[i].name, name) == 0) {
            return i;
        }
    }
    return 0;
}

const char *record_name(int record)
{
    return records[record].name;
}

static struct field *add_field(const char *before, const char *name)
{
    struct record *r = &records[record_count];
    struct field *f = &fields[field_count];
    int length = strlen(before);
    if (field_count == MOST_FIELDS) {
        fail("There are too many fields in the TYPEs of this program");
    }
    if (length + strlen(name) + 1 >= NAME_MAX - 1) {
        failf("%s.%s is too long for a name", before, name);
    }
    strcpy(f->name, before);
    if (length) {
        strcat(f->name, ".");
    }
    strcat(f->name, name);
    for (int i = r->first; i < field_count; i++) {
        if (strcmp(fields[i].name, f->name) == 0) {
            failf("%s is there twice", f->name);
        }
    }
    f->record = 0;
    f->fixed = 0;
    f->character = 0;
    field_count++;
    r->count++;
    return f;
}

static int size_of(int character, int fixed)
{
    return character == '$' ? (fixed ? fixed : -1) : fixed == IS_TRIT ? 1 : character ? 2 : 4;
}

/* The first line of a TYPE. Its fields follow on lines of their own, see field_line(). */
void record_begin(void)
{
    struct record *r = &records[record_count + 1];
    next();
    if (token.kind != T_NAME || !token.bare) {
        fail("I expected a name for the TYPE here");
    }
    if (find_record(token.name)) {
        failf("%s is there twice", token.name);
    }
    if (record_count == MOST_RECORDS) {
        fail("There are too many TYPEs");
    }
    strcpy(r->name, token.name);
    r->first = field_count;
    r->count = 0;
    r->size = 0;
    next();
    if (token.kind != T_END) {
        fail("The fields of a TYPE stand on the lines behind it");
    }
    record_count++;
}

/* "age AS INTEGER". Returns 0 for END TYPE. */
int field_line(void)
{
    struct record *r = &records[record_count];
    char name[NAME_MAX];
    struct field *f;
    int size;
    if (token.kind == T_END) {
        return 1;
    }
    if (is_key(K_END)) {
        next();
        if (!is_word("TYPE")) {
            fail("I expected END TYPE here");
        }
        next();
        if (r->count == 0) {
            failf("The TYPE %s has no fields", r->name);
        }
        return 0;
    }
    if (token.kind != T_NAME && token.kind != T_KEY) {
        fail("I expected the name of a field here");
    }
    if (token.kind == T_NAME && !token.bare || strchr(token.name, '.')) {
        fail("A field has a simple name. Its type stands behind AS");
    }
    strcpy(name, token.name);
    next();
    need_key(K_AS, "AS");
    f = add_field("", name);
    f->character = as_type();
    f->fixed = as_fixed;
    f->record = as_record;
    size = as_record ? records[as_record].size : size_of(f->character, f->fixed);
    r->size = size < 0 || r->size < 0 ? -1 : r->size + size;
    if (as_record) {
        struct record *inner = &records[as_record];
        for (int i = 0; i < inner->count; i++) {
            struct field *from = &fields[inner->first + i];
            struct field *to = add_field(name, from->name);
            to->character = from->character;
            to->fixed = from->fixed;
            to->record = from->record;
        }
    }
    if (token.kind != T_END) {
        fail("Each field stands on a line of its own");
    }
    return 1;
}

/* --- variables --- */

/* Skips blanks and what stands in brackets here, if anything does. */
char *behind_brackets(char *p)
{
    int open = 0;
    p += strspn(p, " \t");
    if (*p != '(') {
        return p;
    }
    for (; *p; p++) {
        if (*p == '"') {
            p++;
            p += strcspn(p, "\"");
            if (*p == 0) {
                break;
            }
        }
        open += *p == '(';
        if (*p == ')' && --open == 0) {
            p++;
            break;
        }
    }
    return p + strspn(p, " \t");
}

/* Does "(...) AS NAME" or "AS NAME" follow here, with the name of a TYPE? */
int record_ahead(char *p)
{
    char name[NAME_MAX];
    int length = 0;
    if (record_count == 0) {
        return 0;
    }
    p = behind_brackets(p);
    if (strnicmp(p, "AS", 2) != 0 || p[2] != ' ' && p[2] != '\t') {
        return 0;
    }
    p += 2;
    p += strspn(p, " \t");
    while ((isalnum(p[length]) || p[length] == '_') && length < NAME_MAX - 1) {
        name[length] = toupper(p[length]);
        length++;
    }
    name[length] = 0;
    return find_record(name);
}

static void full_name(char *to, const char *base, const char *name)
{
    if (strlen(base) + strlen(name) + 1 >= NAME_MAX - 1) {
        failf("%s.%s is too long for a name", base, name);
    }
    strcpy(to, base);
    strcat(to, ".");
    strcat(to, name);
}

/* Notes that this name stands for a whole record. */
static void mark_record(const char *name, int record, int kind, int shared)
{
    struct name *n = find_name(name, kind);
    if (n && n->owner == current_routine) {
        if (n->fixed != record) {
            failf("%s has another type already", name);
        }
    } else {
        n = new_name(name, NOTHING, kind, current_routine);
        n->fixed = record;
        n->borrowed = 1;               /* there is nothing to give back */
    }
    n->shared |= shared;
}

/* The variable for a field of a new record. NULL: the field is a record itself, and its own fields follow. */
struct name *record_field(const char *base, int record, int index, int shared, int kind)
{
    static char name[NAME_MAX];
    struct field *f = &fields[records[record].first + index];
    struct name *n;
    int type;
    full_name(name, base, f->name);
    if (f->record) {
        mark_record(name, f->record, kind == N_ARRAY ? N_RECORDS : N_RECORD, shared);
        return NULL;
    }
    declare(name, f->character, shared);
    type = typed_name(name);
    n = find_name(name, kind);
    if (n == NULL || n->owner != current_routine) {
        n = new_name(name, type, kind, current_routine);
    }
    n->fixed = f->fixed;
    n->shared |= shared;
    return n;
}

void record_made(const char *base, int record, int shared, int kind)
{
    mark_record(base, record, kind == N_ARRAY ? N_RECORDS : N_RECORD, shared);
}

/* Is this field a record itself? Then its own fields follow. */
int is_record_field(int record, int index)
{
    return fields[records[record].first + index].record != 0;
}

int record_fields(int record)
{
    return records[record].count;
}

/* The parameters of a SUB for the fields */
void record_types(int record, int is_array, struct routine *r)
{
    struct field *f = &fields[records[record].first];
    for (int i = records[record].count; i > 0; i--, f++) {
        if (f->record == 0) {
            r->param_type[r->params] = f->character == '$' ? TEXT : f->character ? WHOLE : REAL;
            r->param_array[r->params] = is_array;
            r->param_record[r->params++] = 0;
        }
    }
}

int record_size(int record)
{
    if (records[record].size < 0) {
        failf("The texts of %s need a fixed length here, as in name AS STRING * 20", records[record].name);
    }
    return records[record].size;
}

/* --- whole records in a statement --- */

/* Is the token a whole record: P, P.HOME, PEOPLE(3) or PEOPLE(3).HOME? Then it is taken. */
int record_here(struct whole *w)
{
    struct name *n;
    char *p = source;
    if (record_count == 0 || token.kind != T_NAME || !token.bare) {
        return 0;
    }
    w->index = NULL;
    w->path[0] = 0;
    strcpy(w->base, token.name);
    if (*(p + strspn(p, " ")) != '(') {
        n = find_name(token.name, N_RECORD);
        if (n == NULL) {
            return 0;
        }
        next();
    } else {
        int length = 0;
        n = find_name(token.name, N_RECORDS);
        if (n == NULL) {
            return 0;
        }
        w->index = p + strspn(p, " ");
        p = behind_brackets(p);
        if (*p == '.') {
            char name[NAME_MAX];
            p++;
            while ((isalnum(p[length]) || p[length] == '_' || p[length] == '.') && length < NAME_MAX - 1) {
                w->path[length] = toupper(p[length]);
                length++;
            }
            w->path[length] = 0;
            full_name(name, w->base, w->path);
            n = find_name(name, N_RECORDS);
            if (n == NULL) {
                return 0;              /* it is a single field, or nothing we know */
            }
        }
        source = p + length;
        next();
    }
    w->record = n->fixed;
    return 1;
}

/* Field number `index` of it, or NULL for one that is a record itself: its own fields follow. For an array the address of the
   element is pushed. */
struct name *whole_field(struct whole *w, int index)
{
    struct field *f = &fields[records[w->record].first + index];
    char name[NAME_MAX];
    struct name *n;
    if (f->record) {
        return NULL;
    }
    full_name(name, w->base, w->path);
    if (w->path[0] == 0) {
        name[strlen(name) - 1] = 0;
    }
    full_name(name, name, f->name);
    typed_name(name);
    n = find_name(name, w->index ? N_ARRAY : N_VARIABLE);
    if (n == NULL) {
        failf("%s is not known here", name);
    }
    if (w->index) {
        struct token kept;
        char *place = source;
        kept = token;
        source = w->index;
        next();
        element(n, index_values());
        source = place;
        token = kept;
    }
    return n;
}

/* a = b, when a is a record */
void record_assignment(struct whole *to)
{
    struct whole from;
    char *start;
    need_sign('=');
    start = token.start;
    if (!record_here(&from) || from.record != to->record) {
        source = start;                /* the message shall point there */
        next();
        fail("Both records must have the same TYPE");
    }
    for (int i = 0; i < records[to->record].count; i++) {
        struct name *n = whole_field(to, i);
        if (n) {
            fetch_field(&from, i);
            if (to->index) {
                emit_op(n->type == TEXT ? O_STORETEXT : n->type == REAL ? O_STOREREAL : O_STORE);
            } else {
                emit1(n->type == TEXT ? O_PUTTEXT : O_PUT, n->ref);
            }
        }
    }
}

/* Leaves the value of a field on the stack. */
void fetch_field(struct whole *w, int index)
{
    struct name *n = whole_field(w, index);
    if (n == NULL) {
        return;
    }
    if (w->index) {
        fetch_value(n);
    } else {
        get_value(n);
    }
}

/* SWAP a, b, behind the first of them */
void record_swap(struct whole *a)
{
    struct whole b;
    char *start = token.start;
    if (!record_here(&b) || b.record != a->record) {
        source = start;
        next();
        fail("Both records must have the same TYPE");
    }
    for (int i = 0; i < records[a->record].count; i++) {
        struct name *n = whole_field(a, i);
        if (n) {
            if (!a->index) {
                emit1(O_ADDRESS, n->ref);
            }
            n = whole_field(&b, i);
            if (!b.index) {
                emit1(O_ADDRESS, n->ref);
            }
            emit1(O_PUSH, n->type);
            emit_do(do_exchange);
        }
    }
}

/* PRINT p does not say which field. */
void no_record(const char *name, int kind, char *start)
{
    struct name *n = record_count ? find_name(name, kind) : NULL;
    if (n) {
        source = start;                /* the message shall point there */
        next();
        failf("%s is a whole record. Name one of its fields, as in %s%s.%s", name, name, kind == N_RECORDS ? "(1)" : "",
              fields[records[n->fixed].first].name);
    }
}

/* people(3).AGE: the token is the sign behind the brackets. Returns the array with this field. */
struct name *field_of(const char *base, struct name *whole)
{
    char name[NAME_MAX];
    struct name *n;
    if (!is_sign('.')) {
        no_record(base, N_RECORDS, token.start);
    }
    next();
    if (token.kind != T_NAME && token.kind != T_KEY) {
        fail("I expected the name of a field here");
    }
    full_name(name, base, token.name);
    if (token.kind == T_KEY || token.bare) {
        typed_name(name);
    }
    n = find_name(name, N_ARRAY);
    if (n == NULL) {
        if (find_name(name, N_RECORDS)) {
            failf("%s is a whole record. Name one of its fields", name);
        }
        failf("%s has no field %s", records[whole->fixed].name, token.name);
    }
    next();
    return n;
}
