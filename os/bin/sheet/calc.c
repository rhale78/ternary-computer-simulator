/* calc.c - the value of every formula, each one after those that it needs. */
#include "sheet.h"
#include <wide.h>

#define DEEPEST 18                         /* parentheses in parentheses */

int circles;
int circle_row;
int circle_col;

const char *error_name(int error)
{
    static char *names[] = { "", "#CIRC", "#DIV", "#TEXT", "#REF", "#BIG", "#WRONG" };
    return names[error];
}

/* --- reading a formula --- */

static const char *p;
static int depth;
static int wrong;                          /* the formula makes no sense; the rest of it is not read */

static void compare(struct value *v);

static void blanks(void)
{
    while (*p == ' ') {
        p++;
    }
}

static int take(int c)
{
    blanks();
    if (*p != c) {
        return 0;
    }
    p++;
    return 1;
}

static void fail(struct value *v, int error)
{
    v->type = ERROR;
    v->error = error;
}

static void mistake(struct value *v)
{
    wrong = 1;
    fail(v, IS_WRONG);
}

/* Makes a number of a value that has to be one. An empty cell is 0. */
static int is_number(struct value *v)
{
    if (v->type == EMPTY) {
        number_set(v->n, 0);
        v->type = NUMBER;
    } else if (v->type == TEXT) {
        fail(v, IS_TEXT);
    }
    return v->type == NUMBER;
}

/* Both become numbers, or the first one gets the error. */
static int are_numbers(struct value *a, struct value *b)
{
    if (!is_number(a)) {
        return 0;
    }
    if (!is_number(b)) {
        *a = *b;
        return 0;
    }
    return 1;
}

static void cell_value(int row, int col, struct value *v)
{
    struct cell *c = cell_at(row, col);
    if (c) {
        *v = c->value;
    } else {
        v->type = EMPTY;
    }
}

/* SUM, AVG, MIN, MAX and COUNT go through their arguments with this. */
struct total { int what; int count; struct value value; };

static void count_in(struct total *t, struct value *v)
{
    if (t->value.type == ERROR || v->type == EMPTY || v->type == TEXT) {
        return;
    }
    if (v->type == ERROR) {
        t->value = *v;
        return;
    }
    if (t->count++ == 0) {
        t->value.n[0] = v->n[0];
        t->value.n[1] = v->n[1];
    } else if (t->what == 'I' || t->what == 'X') {
        int order = wide_compare(v->n, t->value.n, 2);
        if (order == (t->what == 'I' ? -1 : 1)) {
            t->value.n[0] = v->n[0];
            t->value.n[1] = v->n[1];
        }
    } else if (t->what != 'C' && wide_add(t->value.n, t->value.n, v->n, 2)) {
        fail(&t->value, IS_LARGE);
    }
}

static void range_in(struct total *t, struct ref *a, struct ref *b)
{
    int top = a->row < b->row ? a->row : b->row;
    int bottom = a->row + b->row - top;
    int left = a->col < b->col ? a->col : b->col;
    int right = a->col + b->col - left;
    bottom = bottom < last_row ? bottom : last_row;
    right = right < last_col ? right : last_col;
    for (int r = top; r <= bottom; r++) {
        for (int c = left; c <= right; c++) {
            struct cell *x = cell_at(r, c);
            if (x) {
                count_in(t, &x->value);
            }
        }
    }
}

static void collect(int what, struct value *v)
{
    struct total t;
    memset(&t, 0, sizeof(t));
    t.what = what;
    t.value.type = NUMBER;
    do {
        const char *behind;
        struct ref a;
        struct ref b;
        blanks();
        behind = p;
        if (ref_read(&behind, &a) && *behind == ':') {
            behind++;
            if (!ref_read(&behind, &b)) {
                mistake(v);
                return;
            }
            p = behind;
            range_in(&t, &a, &b);
        } else {
            struct value one;
            compare(&one);
            if (wrong) {
                *v = one;
                return;
            }
            count_in(&t, &one);
        }
    } while (take(','));
    *v = t.value;
    if (v->type == ERROR) {
        return;
    }
    if (what == 'C') {
        number_set(v->n, t.count);
    } else if (what == 'A') {
        int count[2];
        number_set(count, t.count);
        if (t.count == 0) {
            fail(v, IS_DIVISION);
        } else {
            number_div(v->n, v->n, count);
        }
    }
}

/* Both ways are read, one is taken. An error in the other one does not matter: IF(B1=0,0,A1/B1) */
static void choose(struct value *v)
{
    struct value yes;
    struct value no;
    int one[2];
    compare(v);
    if (wrong || !take(',')) {
        mistake(v);
        return;
    }
    compare(&yes);
    no.type = TEXT;
    no.text = "";
    no.length = 0;
    if (!wrong && take(',')) {
        compare(&no);
    }
    if (wrong) {
        fail(v, IS_WRONG);
        return;
    }
    if (!is_number(v)) {
        return;
    }
    wide_set(one, 0, 2);
    *v = wide_compare(v->n, one, 2) ? yes : no;
}

static void function(struct value *v)
{
    static char *names[] = { "SUM", "AVG", "MIN", "MAX", "COUNT", "IF" };
    static char kinds[] = "SAIXC?";
    int length = 0;
    int i = 0;
    while (isalpha(p[length])) {
        length++;
    }
    while (i < 6 && (strlen(names[i]) != length || strnicmp(p, names[i], length) != 0)) {
        i++;
    }
    if (i == 6 || length == 0) {
        mistake(v);
        return;
    }
    p += length;
    if (!take('(')) {
        mistake(v);
        return;
    }
    if (i == 5) {
        choose(v);
    } else {
        collect(kinds[i], v);
    }
    if (!wrong && !take(')')) {
        mistake(v);
    }
}

static void simple(struct value *v)
{
    struct ref r;
    int taken;
    memset(v, 0, sizeof(struct value));
    blanks();
    if (*p == '"') {
        v->type = TEXT;
        v->text = ++p;
        v->length = strcspn(p, "\"");
        p += v->length;
        if (*p++ != '"') {
            p--;
            mistake(v);
        }
        return;
    }
    if (isdigit(*p) || *p == '.') {
        v->type = NUMBER;
        taken = number_read(p, v->n);
        if (taken == 0) {
            mistake(v);
        } else if (taken < 0) {
            fail(v, IS_LARGE);
            taken = strspn(p, "0123456789.");
        }
        p += taken;
        return;
    }
    if (strnicmp(p, "#REF", 4) == 0) {
        p += 4;
        fail(v, IS_REFERENCE);
        return;
    }
    if (ref_read(&p, &r)) {
        if (*p == ':') {                   /* a range stands for many values, and here is place for one */
            mistake(v);
            return;
        }
        cell_value(r.row, r.col, v);
        return;
    }
    if (++depth > DEEPEST) {
        mistake(v);
        return;
    }
    if (*p == '(') {
        p++;
        compare(v);
        if (!wrong && !take(')')) {
            mistake(v);
        }
    } else {
        function(v);
    }
    depth--;
}

static void sign(struct value *v)
{
    int minus = 0;
    blanks();
    while (*p == '-' || *p == '+' || *p == ' ') {
        minus = *p++ == '-' ? !minus : minus;
    }
    simple(v);
    if (minus && is_number(v)) {
        wide_neg(v->n, v->n, 2);
    }
}

static void product(struct value *v)
{
    sign(v);
    while (!wrong) {
        struct value b;
        int divide;
        blanks();
        if (*p != '*' && *p != '/') {
            return;
        }
        divide = *p++ == '/';
        sign(&b);
        if (wrong) {
            fail(v, IS_WRONG);
            return;
        }
        if (!are_numbers(v, &b)) {
            continue;
        }
        if (divide && b.n[0] == 0 && b.n[1] == 0) {
            fail(v, IS_DIVISION);
        } else if (divide ? number_div(v->n, v->n, b.n) : number_mul(v->n, v->n, b.n)) {
            fail(v, IS_LARGE);
        }
    }
}

static void sum(struct value *v)
{
    product(v);
    while (!wrong) {
        struct value b;
        int minus;
        blanks();
        if (*p != '+' && *p != '-') {
            return;
        }
        minus = *p++ == '-';
        product(&b);
        if (wrong) {
            fail(v, IS_WRONG);
            return;
        }
        if (are_numbers(v, &b) && (minus ? wide_sub(v->n, v->n, b.n, 2) : wide_add(v->n, v->n, b.n, 2))) {
            fail(v, IS_LARGE);
        }
    }
}

static int order_of_texts(struct value *a, struct value *b)
{
    int shorter;
    int order;
    if (a->type == EMPTY) {
        a->length = 0;
    }
    if (b->type == EMPTY) {
        b->length = 0;
    }
    shorter = a->length < b->length ? a->length : b->length;
    order = strnicmp(a->text, b->text, shorter);
    return order ? order <=> 0 : a->length <=> b->length;
}

/* = <> < > <= >= give 1 or 0. One comparison of the processor says all of them at once: -1, 0 or 1. */
static void compare(struct value *v)
{
    sum(v);
    while (!wrong) {
        struct value b;
        int less = 0;
        int equal = 0;
        int more = 0;
        int order;
        blanks();
        if (*p != '<' && *p != '>' && *p != '=') {
            return;
        }
        less = *p == '<';
        more = *p == '>';
        equal = *p++ == '=';
        if (less && *p == '>') {
            more = 1;
            p++;
        } else if (!equal && *p == '=') {
            equal = 1;
            p++;
        }
        sum(&b);
        if (wrong) {
            fail(v, IS_WRONG);
            return;
        }
        if (v->type == ERROR) {
            continue;
        }
        if (b.type == ERROR) {
            *v = b;
            continue;
        }
        if ((v->type == TEXT || v->type == EMPTY) && (b.type == TEXT || b.type == EMPTY)) {
            order = order_of_texts(v, &b);
        } else if (v->type == TEXT || b.type == TEXT) {
            order = v->type == TEXT ? 1 : -1;               /* texts come behind all numbers */
        } else {
            are_numbers(v, &b);
            order = wide_compare(v->n, b.n, 2);
        }
        v->type = NUMBER;
        number_set(v->n, order ?? less : equal : more);
    }
}

void formula_value(const char *text, struct value *v)
{
    p = text + 1;                          /* behind the = */
    depth = 0;
    wrong = 0;
    compare(v);
    blanks();
    if (*p && !wrong) {
        mistake(v);
    }
}

int formula_check(const char *text)
{
    struct value v;
    if (*text != '=') {
        return -1;
    }
    formula_value(text, &v);
    return wrong ? p - text : -1;
}

/* --- the order --- */

enum { NEW, OPEN, DONE };                  /* OPEN: it waits for others, and they are being calculated */

struct place { int row; int col; };
static struct place *waiting;              /* the way to the cell that is looked at, with all that is still to do */
static int waiting_count;
static int waiting_room;

static int push(int row, int col)
{
    if (waiting_count == waiting_room) {
        struct place *more = realloc(waiting, (waiting_room * 3 + 243) * sizeof(struct place));
        if (more == NULL) {
            return 0;
        }
        waiting = more;
        waiting_room = waiting_room * 3 + 243;
    }
    waiting[waiting_count].row = row;
    waiting[waiting_count++].col = col;
    return 1;
}

/* Puts everything this formula needs and that has no value yet on the stack. Returns 0 when one of them waits for this
   formula: that is a circle. */
static int push_needed(const char *text)
{
    while (*text) {
        struct ref a;
        struct ref b;
        if (*text == '"') {
            text += strcspn(text + 1, "\"") + 1;
            text += *text == '"';
            continue;
        }
        if (!ref_read(&text, &a)) {
            do {
                text++;
            } while (isalnum(*text) && isalnum(text[-1]));  /* the rest of a word is no reference */
            continue;
        }
        b = a;
        if (*text == ':') {
            const char *behind = text + 1;
            if (ref_read(&behind, &b)) {
                text = behind;
            }
        }
        if (a.row > b.row) {
            int swap = a.row;
            a.row = b.row;
            b.row = swap;
        }
        if (a.col > b.col) {
            int swap = a.col;
            a.col = b.col;
            b.col = swap;
        }
        for (int r = a.row; r <= b.row && r <= last_row; r++) {
            for (int c = a.col; c <= b.col && c <= last_col; c++) {
                struct cell *x = cell_at(r, c);
                if (x == NULL || !x->formula || x->state == DONE) {
                    continue;
                }
                if (x->state == OPEN || !push(r, c)) {
                    return 0;
                }
            }
        }
    }
    return 1;
}

/* A search in depth with a stack of its own. The one of the processor would be too small: A1 = A2 + 1, A2 = A3 + 1 ...
   can go on for thousands of cells. */
static void settle(int row, int col)
{
    waiting_count = 0;
    push(row, col);
    while (waiting_count > 0) {
        struct place at = waiting[waiting_count - 1];
        struct cell *c = cell_at(at.row, at.col);
        int before = waiting_count;
        if (c->state == DONE) {
            waiting_count--;
        } else if (c->state == OPEN) {
            formula_value(c->text, &c->value);
            c->state = DONE;
            waiting_count--;
        } else {
            c->state = OPEN;
            if (!push_needed(c->text)) {
                waiting_count = before - 1;
                fail(&c->value, IS_CIRCLE);
                c->state = DONE;
                if (circles++ == 0) {
                    circle_row = at.row;
                    circle_col = at.col;
                }
            }
        }
    }
}

void calculate(void)
{
    circles = 0;
    for (int r = 0; r <= last_row; r++) {
        for (int c = 0; c <= last_col; c++) {
            struct cell *x = cell_at(r, c);
            if (x && x->formula) {
                x->state = NEW;
            }
        }
    }
    for (int r = 0; r <= last_row; r++) {
        for (int c = 0; c <= last_col; c++) {
            struct cell *x = cell_at(r, c);
            if (x && x->formula && x->state == NEW) {
                settle(r, c);
            }
        }
    }
}
