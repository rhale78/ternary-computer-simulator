/* expr.c - an expression calculator with the operators of Tern C, by precedence climbing. */
#include <expr.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <errno.h>

#define MAX_LEVELS 32                      /* each ( or sign inside another one takes stack */

struct reader {
    const char *at;
    char *error;
    int  level;
    int (*lookup)(const char *name, int *value);
};

/* Operators, the longest first so that << is not taken for <. A higher level binds tighter. */
static const char *operator_names[] = {
    "<=>", "<<", ">>", "==", "!=", "<=", ">=", "|", "^", "&", "@", "<", ">", "+", "-", "*", "/", "%", NULL
};
static const char operator_levels[] = { 6, 7, 7, 4, 4, 5, 5, 1, 2, 3, 3, 5, 5, 8, 8, 9, 9, 9 };

static int climb(struct reader *r, int lowest);
static int operand(struct reader *r);

static void skip_spaces(struct reader *r)
{
    while (isspace(*r->at)) {
        r->at++;
    }
}

static void fail(struct reader *r, char *why)
{
    if (r->error == NULL) {
        r->error = why;
    }
}

static int name_value(struct reader *r)
{
    char name[33];
    int used = 0;
    int value = 0;
    while (isalnum(*r->at) || *r->at == '_') {
        if (used < 32) {
            name[used++] = *r->at;
        }
        r->at++;
    }
    name[used] = 0;
    if (r->lookup == NULL || !(*r->lookup)(name, &value)) {
        fail(r, "unknown name");
    }
    return value;
}

static int operand_inside(struct reader *r)
{
    char *end;
    int value;
    int c;
    skip_spaces(r);
    c = *r->at;
    if (c == '-' || c == '~' || c == '+') {
        r->at++;
        value = operand(r);
        return c == '+' ? value : -value;  /* inverting every trit is the same as changing the sign */
    }
    if (c == '(') {
        r->at++;
        value = climb(r, 1);
        skip_spaces(r);
        if (*r->at == ')') {
            r->at++;
        } else {
            fail(r, "a ) is missing");
        }
        return value;
    }
    if (c == '\'' && r->at[1] && r->at[2] == '\'') {
        value = r->at[1];
        r->at += 3;
        return value;
    }
    if (isdigit(c)) {
        errno = 0;
        value = strtol(r->at, &end, 0);
        if (errno) {
            fail(r, "this number does not fit into 18 trits");
        }
        r->at = end;
        return value;
    }
    if (isalpha(c) || c == '_') {
        return name_value(r);
    }
    fail(r, c ? "a number was expected here" : "something is missing at the end");
    return 0;
}

static int operand(struct reader *r)
{
    int value = 0;
    if (r->level == MAX_LEVELS) {
        fail(r, "too many levels");
        return 0;
    }
    r->level++;
    value = operand_inside(r);
    r->level--;
    return value;
}

/* One shift instruction moves at most 13 places, so longer ones go in steps. */
static int shift_left(int value, int places)
{
    while (places > 13) {
        value <<= 13;
        places -= 13;
    }
    while (places < -13) {
        value >>= 13;
        places += 13;
    }
    return value << places;
}

static int apply(struct reader *r, int which, int a, int b)
{
    switch (which) {
    case 0:  return a <=> b;
    case 1:  return shift_left(a, abs(b) > 18 ? 18 * (b <=> 0) : b);
    case 2:  return shift_left(a, abs(b) > 18 ? -18 * (b <=> 0) : -b);
    case 3:  return a == b;
    case 4:  return a != b;
    case 5:  return a <= b;
    case 6:  return a >= b;
    case 7:  return a | b;
    case 8:  return a ^ b;
    case 9:  return a & b;
    case 10: return a @ b;
    case 11: return a < b;
    case 12: return a > b;
    case 13: return a + b;
    case 14: return a - b;
    case 15: return a * b;
    }
    if (b == 0) {
        fail(r, "division by zero");
        return 0;
    }
    return which == 16 ? a / b : a % b;
}

static int find_operator(const char *at)
{
    int i;
    for (i = 0; operator_names[i]; i++) {
        if (strncmp(at, operator_names[i], strlen(operator_names[i])) == 0) {
            return i;
        }
    }
    return -1;
}

/* Reads operators as long as they bind at least as tightly as `lowest`. */
static int climb(struct reader *r, int lowest)
{
    int value = operand(r);
    while (r->error == NULL) {
        int which;
        int right;
        skip_spaces(r);
        which = find_operator(r->at);
        if (which < 0 || operator_levels[which] < lowest) {
            break;
        }
        r->at += strlen(operator_names[which]);
        right = climb(r, operator_levels[which] + 1);
        value = apply(r, which, value, right);
    }
    return value;
}

int expression(const char **text, char **error, int (*lookup)(const char *name, int *value))
{
    struct reader r;
    int value;
    r.at = *text;
    r.error = NULL;
    r.level = 0;
    r.lookup = lookup;
    value = climb(&r, 1);
    skip_spaces(&r);
    *text = r.at;
    if (r.error) {
        *error = r.error;
    }
    return value;
}
