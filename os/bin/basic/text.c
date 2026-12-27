/* text.c - texts and arrays: everything that needs memory of its own while a program runs. */
#include "basic.h"

#define LONGEST 19683

static struct text *texts;             /* the two chains */
static struct array *arrays;

struct text *text_make(int length)
{
    struct text *t;
    if (length > LONGEST) {
        fail("The text is too long (19683 characters are the limit)");
    }
    t = malloc(sizeof(struct text) + length);
    if (t == NULL) {
        fail("There is not enough memory for this text");
    }
    t->uses = 1;
    t->length = length;
    t->at[length] = 0;
    t->prev = NULL;
    t->next = texts;
    if (texts) {
        texts->prev = t;
    }
    texts = t;
    return t;
}

struct text *text_from(const char *from, int length)
{
    struct text *t;
    if (length <= 0) {
        return NULL;
    }
    t = text_make(length);
    memcpy(t->at, from, length);
    return t;
}

void text_drop(struct text *t)
{
    if (t == NULL || --t->uses > 0) {
        return;
    }
    if (t->next) {
        t->next->prev = t->prev;
    }
    if (t->prev) {
        t->prev->next = t->next;
    } else {
        texts = t->next;
    }
    free(t);
}

int text_length(struct text *t)
{
    return t ? t->length : 0;
}

char *text_at(struct text *t)
{
    return t ? t->at : "";
}

struct text *text_join(struct text *a, struct text *b)
{
    struct text *t;
    if (a == NULL || b == NULL) {
        return a ? a : b;
    }
    t = text_make(a->length + b->length);
    memcpy(t->at, a->at, a->length);
    memcpy(t->at + a->length, b->at, b->length);
    text_drop(a);
    text_drop(b);
    return t;
}

int text_compare(struct text *a, struct text *b)
{
    int length = text_length(a);
    int other = text_length(b);
    const char *p = text_at(a);
    const char *q = text_at(b);
    int both = length < other ? length : other;
    while (both-- > 0) {
        if (*p != *q) {
            return *p <=> *q;
        }
        p++;
        q++;
    }
    return length <=> other;
}

static void hang_in(struct array *a)
{
    a->prev = NULL;
    a->next = arrays;
    if (arrays) {
        arrays->prev = a;
    }
    arrays = a;
}

/* Gives up the elements. An address of one of them may still lie on the stack, as in a(1) = F(2) when F changes the size
   of a. With `keep` the memory therefore stays until the program ends, as an array that nobody knows. */
static void drop_elements(struct array *a, int keep)
{
    if (a->type == TEXT) {
        struct text **p = (struct text **)a->data;
        for (int i = a->total; i > 0; i--) {
            text_drop(*p);
            *p++ = NULL;
        }
    }
    if (keep && a->data) {
        struct array *old = malloc(sizeof(struct array));
        if (old) {
            *old = *a;
            old->type = WHOLE;
            hang_in(old);
        }
    } else {
        free(a->data);
    }
    a->data = NULL;
    a->total = 0;
    a->count[0] = 0;
}

#define MOST_ARRAY 4782969                /* the upper RAM */

/* The same array with another size and empty elements. Everybody who knows it - a SUB may have it as a parameter - goes on
   knowing it. */
void array_resize(struct array *a, int dims, const int *bounds, int keep_old)
{
    int size = a->type == REAL ? 4 : 2;
    int total = 1;
    for (int i = 0; i < dims; i++) {
        int count = bounds[2 * i + 1] - bounds[2 * i] + 1;
        if (bounds[2 * i + 1] < bounds[2 * i]) {
            fail("The last index of an array cannot be smaller than the first");
        }
        if (count < 1 || count > MOST_ARRAY || total * size > MOST_ARRAY / count) {
            fail("There is not enough memory for an array of this size");
        }
        total *= count;
    }
    drop_elements(a, keep_old);
    a->data = malloc(total * size);
    if (a->data == NULL) {
        fail("There is not enough memory for an array of this size");
    }
    memset(a->data, 0, total * size);
    a->dims = dims;
    a->total = total;
    for (int i = 0; i < dims; i++) {
        a->low[i] = bounds[2 * i];
        a->count[i] = bounds[2 * i + 1] - bounds[2 * i] + 1;
    }
}

struct array *array_new(int type, int dims, const int *bounds)
{
    struct array *a = calloc(1, sizeof(struct array));
    if (a == NULL) {
        fail("There is not enough memory for this array");
    }
    a->type = type;
    a->dims = 1;
    hang_in(a);
    array_resize(a, dims, bounds, 0);
    return a;
}

void array_free(struct array *a)
{
    if (a == NULL) {
        return;
    }
    drop_elements(a, 0);
    if (a->next) {
        a->next->prev = a->prev;
    }
    if (a->prev) {
        a->prev->next = a->next;
    } else {
        arrays = a->next;
    }
    free(a);
}

/* The address of an element. index points at the first of the indices on the stack. */
char *array_place(struct array *a, int dims, union cell *index)
{
    int at = 0;
    if (dims != a->dims) {
        failf("This array needs %d %s", a->dims, a->dims == 1 ? "index" : "indices");
    }
    for (int i = 0; i < dims; i++) {
        int n = index->whole - a->low[i];
        if (n < 0 || n >= a->count[i]) {
            failf("The index %d is outside of the array (%d to %d)", index->whole, a->low[i],
                  a->low[i] + a->count[i] - 1);
        }
        at = at * a->count[i] + n;
        index++;
    }
    return a->data + at * (a->type == REAL ? 4 : 2);
}

void store(char *place, int type, union cell *value)
{
    if (type == REAL) {
        *(struct real *)place = value->real;
    } else {
        if (type == TEXT) {
            text_drop(*(struct text **)place);
        }
        *(int *)place = value->whole;
    }
}

void free_values(void)
{
    while (arrays) {
        array_free(arrays);
    }
    while (texts) {
        texts->uses = 1;
        text_drop(texts);
    }
}
