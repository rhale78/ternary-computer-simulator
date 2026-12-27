/* type.c - types. The simple ones exist once; pointers are made once per type. */
#include "cc.h"

struct type type_void = { Y_VOID };
struct type type_char = { Y_CHAR };
struct type type_trit = { Y_TRIT };
struct type type_int = { Y_INT };
struct type type_float = { Y_FLOAT };

struct type *char_pointer;
struct type *int_pointer;
struct type *void_pointer;

void types_start(void)
{
    type_void.pointer = NULL;
    type_char.pointer = NULL;
    type_trit.pointer = NULL;
    type_int.pointer = NULL;
    type_float.pointer = NULL;
    char_pointer = pointer_to(&type_char);
    int_pointer = pointer_to(&type_int);
    void_pointer = pointer_to(&type_void);
}

struct type *new_type(int kind)
{
    struct type *t = keep(sizeof(struct type));
    memset(t, 0, sizeof(struct type));
    t->kind = kind;
    return t;
}

struct type *pointer_to(struct type *t)
{
    if (t->pointer == NULL) {
        struct type *p = new_type(Y_POINTER);
        p->to = t;
        t->pointer = p;
    }
    return t->pointer;
}

struct type *array_of(struct type *element, int length)
{
    struct type *t = new_type(Y_ARRAY);
    t->to = element;
    t->length = length;
    t->is_volatile = element->is_volatile;
    return t;
}

struct type *as_volatile(struct type *t)
{
    struct type *copy;
    if (t->is_volatile || t->kind == Y_FUNCTION || t->kind == Y_VOID) {
        return t;
    }
    copy = keep(sizeof(struct type));
    *copy = *t;
    copy->pointer = NULL;
    copy->is_volatile = 1;
    if (t->kind == Y_ARRAY) {
        copy->to = as_volatile(t->to);
    }
    return copy;
}

int size_of(struct type *t)
{
    switch (t->kind) {
    case Y_CHAR:
    case Y_TRIT:
        return 1;
    case Y_INT:
    case Y_FLOAT:
    case Y_POINTER:
        return 2;
    case Y_ARRAY:
        return t->length < 0 ? 0 : t->length * size_of(t->to);
    case Y_STRUCT:
        return t->size;
    }
    return 0;
}

int is_complete(struct type *t)
{
    switch (t->kind) {
    case Y_VOID:
    case Y_FUNCTION:
        return 0;
    case Y_ARRAY:
        return t->length >= 0 && is_complete(t->to);
    case Y_STRUCT:
        return t->complete;
    }
    return 1;
}

int same_type(struct type *a, struct type *b)
{
    struct member *p;
    struct member *q;
    while (a != b) {
        if (a->kind != b->kind) {
            return 0;
        }
        switch (a->kind) {
        case Y_POINTER:
            break;
        case Y_ARRAY:
            if (a->length != b->length && a->length >= 0 && b->length >= 0) {
                return 0;
            }
            break;
        case Y_STRUCT:
            return a->members == b->members && a->name == b->name && a->complete == b->complete && a->size == b->size;
        case Y_FUNCTION:
            if (!a->open && !b->open) {
                if (a->length != b->length || a->variadic != b->variadic) {
                    return 0;
                }
                for (p = a->members, q = b->members; p; p = p->next, q = q->next) {
                    if (!same_type(p->type, q->type)) {
                        return 0;
                    }
                }
            }
            break;
        default:
            return 1;
        }
        a = a->to;
        b = b->to;
    }
    return 1;
}

/* --- for messages --- */

static char *joined(const char *a, const char *b, const char *c)
{
    char *text = take(strlen(a) + strlen(b) + strlen(c) + 1);
    strcpy(text, a);
    strcat(text, b);
    return strcat(text, c);
}

/* The C declaration of a name with this type. */
char *show_declaration(struct type *t, const char *name)
{
    char number[20];
    char *text;
    struct member *p;
    switch (t->kind) {
    case Y_POINTER:
        if (t->to->kind == Y_ARRAY || t->to->kind == Y_FUNCTION) {
            return show_declaration(t->to, joined("(*", name, ")"));
        }
        return show_declaration(t->to, joined("*", name, ""));
    case Y_ARRAY:
        number[0] = 0;
        if (t->length >= 0) {
            sprintf(number, "%d", t->length);
        }
        return show_declaration(t->to, joined(name, joined("[", number, "]"), ""));
    case Y_FUNCTION:
        text = joined(name, "(", "");
        for (p = t->members; p; p = p->next) {
            text = joined(text, show_declaration(p->type, ""), p->next ? ", " : "");
        }
        return show_declaration(t->to, joined(text, t->variadic ? ", ..." : "", ")"));
    case Y_VOID:
        text = "void";
        break;
    case Y_CHAR:
        text = "char";
        break;
    case Y_TRIT:
        text = "trit";
        break;
    case Y_FLOAT:
        text = "float";
        break;
    case Y_STRUCT:
        text = joined(t->is_union ? "union " : "struct ", t->name ? t->name->text : "(unnamed)", "");
        break;
    default:
        text = "int";
    }
    return *name ? joined(text, " ", name) : text;
}

char *show(struct type *t)
{
    return show_declaration(t, "");
}
