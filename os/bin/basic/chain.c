/* chain.c - CHAIN goes on with another program, and COMMON hands variables to it: the first one of this program is the first
   one of the other, whatever their names are. */
#include "basic.h"

#define MOST_COMMON 100

struct kept {
    char type;
    char kind;
    union cell value;                  /* a text: a copy of our own */
    struct array shape;                /* arrays: with the elements */
};

char chain_name[PATH_MAX];
int chain_line;
static struct name *commons[MOST_COMMON];
static int common_count;
static struct kept kept[MOST_COMMON];
static int kept_count;

void commons_clear(void)
{
    common_count = 0;
}

void common_add(struct name *n)
{
    if (common_count == MOST_COMMON) {
        fail("There are too many variables in COMMON");
    }
    commons[common_count++] = n;
}

union cell *do_chain(union cell *sp)
{
    if (text_length(sp[-1].text) >= PATH_MAX - 5) {
        fail("This name is too long");
    }
    strcpy(chain_name, text_at(sp[-1].text));
    chain_line = sp->whole;
    leave(CHAINING);
    return sp;
}

/* Where the other program begins */
int chain_start(void)
{
    int line = 0;
    if (chain_line) {
        line = program_find(chain_line);
        if (line < 0) {
            failf("CHAIN: there is no line %d in this program", chain_line);
        }
    }
    return line_count ? line : -1;
}

/* Texts are about to be given back, all of them. So we take a copy that is not in their list. */
static struct text *copy_text(struct text *t)
{
    int size = sizeof(struct text) + text_length(t);
    struct text *copy;
    if (t == NULL) {
        return NULL;
    }
    copy = malloc(size);
    if (copy == NULL) {
        fail("There is not enough memory for the variables in COMMON");
    }
    memcpy(copy, t, size);
    return copy;
}

static struct text *real_text(struct text *copy)
{
    struct text *t = NULL;
    if (copy) {
        t = text_from(copy->at, copy->length);
        free(copy);
    }
    return t;
}

void commons_keep(void)
{
    kept_count = 0;
    for (int i = 0; i < common_count; i++) {
        struct kept *k = &kept[i];
        union cell *cell = (union cell *)commons[i]->ref;
        k->type = commons[i]->type;
        k->kind = commons[i]->kind;
        k->value = *cell;
        if (k->kind == N_ARRAY) {
            if (cell->array) {
                struct array *a = cell->array;
                k->shape = *a;
                a->data = NULL;        /* the elements change hands */
                a->total = 0;
                if (k->type == TEXT) {
                    struct text **p = (struct text **)k->shape.data;
                    for (int j = 0; j < k->shape.total; j++) {
                        p[j] = copy_text(p[j]);
                    }
                }
            }
        } else if (k->type == TEXT) {
            k->value.text = copy_text(cell->text);
        }
        kept_count = i + 1;
    }
}

void commons_give(void)
{
    for (int i = 0; i < kept_count && i < common_count; i++) {
        struct kept *k = &kept[i];
        struct name *n = commons[i];
        union cell *cell = (union cell *)n->ref;
        if (k->type != n->type || k->kind != n->kind) {
            failf("COMMON has %s in the place of a variable of another type", n->text);
        }
        if (k->kind == N_ARRAY) {
            if (k->value.array) {
                static const int smallest[2 * MOST_DIMS];
                struct array *a = array_new(k->type, k->shape.dims, smallest);
                free(a->data);
                a->data = k->shape.data;
                a->total = k->shape.total;
                memcpy(a->low, k->shape.low, sizeof(a->low));
                memcpy(a->count, k->shape.count, sizeof(a->count));
                if (k->type == TEXT) {
                    struct text **p = (struct text **)a->data;
                    for (int j = 0; j < a->total; j++) {
                        p[j] = real_text(p[j]);
                    }
                }
                cell->array = a;
            }
        } else if (k->type == TEXT) {
            cell->text = real_text(k->value.text);
        } else {
            *cell = k->value;
        }
    }
    kept_count = 0;
}
