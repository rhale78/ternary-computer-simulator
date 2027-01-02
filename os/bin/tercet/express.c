/* express.c - expressions become a tree. */
#include "tct.h"

struct node *node(int kind)
{
    struct node *n = get(sizeof(struct node));
    n->kind = kind;
    n->at = tk.at;
    return n;
}

/* How tightly an operator holds, 0 for what is none. */
static int strength(int kind)
{
    switch (kind) {
    case K_OR: return 1;
    case K_AND: return 2;
    case K_ELSEWISE: return 4;
    case K_SET: case K_NE: case K_LT: case K_LE: case K_GT: case K_GE: case K_IN: case K_IS: case K_NOT: return 5;
    case K_COMPARE: case K_PIPE: return 6;
    case K_RANGE: return 7;
    case K_MIN: case K_MAX: case K_SUM: case K_MASK: return 8;
    case K_SHL: case K_SHR: case K_ROL: return 9;
    case K_PLUS: case K_MINUS: return 10;
    case K_STAR: case K_SLASH: case K_IDIV: case K_MOD: return 11;
    case K_POWER: return 13;
    }
    return 0;
}

static struct node *climb(struct node *left, int least);

/* x |> f(a) is f(x, a), and x |> f is f(x). Behind the call may be more: x |> f(a).length. */
static struct node *pipe(struct node *left, int at)
{
    struct node *right = operand();
    struct node *call = NULL;
    for (struct node *n = right; n && (n->kind == N_CALL || n->kind == N_MEMBER || n->kind == N_INDEX); n = n->a) {
        if (n->kind == N_CALL) {
            call = n;
        }
    }
    if (call == NULL) {
        call = node(N_CALL);
        call->a = right;
        call->at = at;
        right = call;
    }
    left->next = call->b;
    call->b = left;
    return right;
}

static struct node *binary(int least)
{
    struct node *n;
    look_at_stack();
    if (tk.kind == K_NOT) {
        n = node(N_NOT);
        next();
        n->a = binary(4);
        return climb(n, least < 3 ? least : 14);
    }
    if (tk.kind == K_MINUS || tk.kind == K_INVERT || tk.kind == K_PLUS) {
        if (tk.kind == K_PLUS) {
            fail("a + in front of a number is not needed");
        }
        n = node(N_UNARY);
        n->op = tk.kind;
        next();
        n->a = binary(12);
        if (n->op == K_MINUS && (n->a->kind == N_INT || n->a->kind == N_REAL || n->a->kind == N_DECIMAL)) {
            n = n->a;
            negate(n);
        }
        return climb(n, least);
    }
    if (tk.kind == K_MASK) {
        n = node(N_ADDRESS);
        next();
        n->a = operand();
        {
            struct node *inner_one = n->a;
            while (inner_one->kind == N_MEMBER) {
                inner_one = inner_one->a;
            }
            if (inner_one->kind == N_NAME) {
                inner_one->name->pointed = n->at;
            }
        }
        return climb(n, least);
    }
    return climb(operand(), least);
}

/* A number that stands there gets a minus. */
void negate(struct node *n)
{
    if (n->kind == N_REAL) {
        *(float *)&n->value = -*(float *)&n->value;            /* the exponent stays as it is */
    } else {
        n->value = -n->value;
        n->high = -n->high;
    }
}

static struct node *climb(struct node *left, int least)
{
    for (;;) {
        int op = tk.kind;
        int level = strength(op);
        struct node *n;
        if (level == 0 || level < least) {
            return left;
        }
        if (level == 5 && (left->kind == N_BINARY && left->op >= K_EQ && left->op <= K_GE) && left->value == 0) {
            fail("compare two values at a time: a < b and b < c");
        }
        if (op == K_IS) {
            int turned = 0;
            n = node(N_IS);
            next();
            turned = took(K_NOT);
            n->a = left;
            if (!took(K_NOTHING)) {
                if (tk.kind != K_NAME) {
                    fail("a class or nothing is needed behind 'is', found %s", found());
                }
                n->name = tk.name;
                next();
            }
            if (turned) {
                struct node *not = node(N_NOT);
                not->at = n->at;
                not->a = n;
                n = not;
            }
            left = n;
            continue;
        }
        if (op == K_PIPE) {
            int at = tk.at;
            next();
            left = pipe(left, at);
            continue;
        }
        n = node(N_BINARY);
        if (op == K_NOT) {
            struct node *not = node(N_NOT);
            next();
            if (tk.kind != K_IN) {
                fail("'in' is needed behind 'not', found %s", found());
            }
            n->op = K_IN;
            next();
            n->a = left;
            n->b = binary(6);
            not->a = n;
            left = not;
            continue;
        }
        n->op = op == K_SET ? K_EQ : op;
        next();
        n->a = left;
        n->b = binary(op == K_POWER ? 12 : level + 1);     /* 2 ** 3 ** 2 is 2 ** 9, and 2 ** -1 is possible */
        if (op == K_AND || op == K_OR) {
            n->kind = op == K_AND ? N_AND : N_OR;
        } else if (op == K_RANGE) {
            n->kind = N_RANGE;
        }
        left = n;
    }
}

struct node *expression(void)
{
    return binary(1);
}

struct node *expression_from(struct node *left)
{
    return climb(left, 1);
}

/* --- texts --- */

static int escape(char **from)
{
    char *p = *from;
    int c = *p++;
    switch (c) {
    case 'n': c = '\n'; break;
    case 't': c = '\t'; break;
    case 'r': c = '\r'; break;
    case 'a': c = '\a'; break;
    case 'b': c = '\b'; break;
    case 'e': c = '\e'; break;
    case '\\': case '"': case '{': case '}': break;
    case 'u':
        if (*p == '{') {
            char *end;
            c = strtol(p + 1, &end, 16);
            if (*end == '}' && c > 0 && c <= 9841) {
                p = end + 1;
                break;
            }
        }
        fail("\\u needs the number of a character, as in \\u{2550}, at most \\u{2671}");
    default:
        if (c < ' ') {
            fail("this text has no \" at its end");
        }
        fail("\\ and this character mean nothing; there are \\n \\t \\\" \\\\ \\e \\a and \\u{2550}");
    }
    *from = p;
    return c;
}

static struct node *piece(const char *text, int length)
{
    struct node *n = node(N_STRING);
    n->text = copy_text(text, length);
    n->value = length;
    return n;
}

/* The present token is the quote. "a {x:8.2} b" becomes N_TEXT with the parts; without values it is a N_STRING. */
static struct node *text(void)
{
    char *p = text_place();
    char letters[243];
    int count = 0;
    struct node *whole = node(N_TEXT);
    struct node **last = &whole->a;
    for (;;) {
        int c = *p++;
        if (count == sizeof(letters)) {
            *last = piece(letters, count);
            last = &(*last)->next;
            count = 0;
        }
        if (c == '"') {
            break;
        }
        if (c == '\n' || c == 0) {
            fail("this text has no \" at its end");
        }
        if (c == '\\') {
            c = escape(&p);
        } else if (c == '}' && *p == '}') {
            p++;
        } else if (c == '{') {
            struct node *n;
            if (*p == '{') {
                p++;
            } else {
                if (count) {
                    *last = piece(letters, count);
                    last = &(*last)->next;
                    count = 0;
                }
                continue_at(p);
                deeper(1);
                next();
                if (tk.kind == K_UNBRACE) {
                    fail("there is nothing between { and }; for a brace write {{");
                }
                n = node(N_FORMAT);
                n->a = expression();
                n->high = -1;
                if (tk.kind == K_COLON) {
                    p = text_place();
                    n->op = *p == '0' ? 2 : 1;             /* 2: zeros in front */
                    while (*p >= '0' && *p <= '9') {
                        n->value = n->value > 243 ? n->value : 10 * n->value + *p - '0';     /* never beyond a word */
                        p++;
                    }
                    if (*p == '.') {
                        p++;
                        n->high = 0;
                        while (*p >= '0' && *p <= '9') {
                            n->high = n->high > 12 ? n->high : 10 * n->high + *p - '0';
                            p++;
                        }
                    }
                    if (n->value > 243 || n->high > 12) {
                        fail("a width goes up to 243, and up to 12 places can stand behind the point");
                    }
                    if (*p != '}') {
                        fail("behind : a width is needed, or a width and places: {x:8} or {x:8.2}");
                    }
                    p++;
                } else {
                    if (tk.kind != K_UNBRACE) {
                        fail("'}' is needed behind the value in this text, found %s", found());
                    }
                    p = text_place();
                }
                deeper(-1);
                *last = n;
                last = &n->next;
                continue;
            }
        }
        letters[count++] = c;
    }
    if (count || whole->a == NULL) {
        *last = piece(letters, count);
    }
    continue_at(p);
    tk.tight = *p != ' ' && *p != '\n' && *p != '\t';
    next();
    if (whole->a->kind == N_STRING && whole->a->next == NULL) {
        return whole->a;
    }
    return whole;
}

/* --- operands --- */

/* x or (key, value) behind for. */
static struct node *loop_names(void)
{
    struct node *names = NULL;
    struct node **last = &names;
    int several = took(K_LEFT);
    do {
        if (tk.kind != K_NAME) {
            fail("a name is needed behind 'for', found %s", found());
        }
        *last = node(N_NAME);
        (*last)->name = tk.name;
        last = &(*last)->next;
        next();
    } while (several && took(K_COMMA));
    if (several) {
        need(K_RIGHT, "behind the names");
    }
    return names;
}

/* Everything from `for` on, for the statement and for [value for x in list ...]: b source, c where, d sort by, e names. */
void each(struct node *n)
{
    next();
    n->e = loop_names();
    need(K_IN, "behind the name");
    n->b = expression();
    if (tk.kind == K_NAME && strcmp(tk.name->text, "by") == 0) {
        if (n->b->kind != N_RANGE) {
            fail("'by' belongs to numbers: for x in 10..1 by -1");
        }
        next();
        n->b->c = expression();
    }
    if (took(K_WHERE)) {
        n->c = expression();
    }
    if (tk.kind == K_NAME && strcmp(tk.name->text, "sort") == 0) {
        next();
        if (tk.kind != K_NAME || strcmp(tk.name->text, "by") != 0) {
            fail("'by' is needed behind 'sort', found %s", found());
        }
        next();
        n->op = 1;
        if (took(K_MINUS)) {
            n->op = -1;                /* turned round: works for texts too */
        }
        n->d = expression();
    }
}

static struct node *comprehension(struct node *value)
{
    struct node *n = node(N_EACH);
    n->a = value;
    n->at = value->at;
    each(n);
    return n;
}

/* Values with commas between them, up to the closing bracket, which stays. */
static struct node *values(int closing, const char *behind)
{
    struct node *list = NULL;
    struct node **last = &list;
    while (tk.kind != closing) {
        *last = expression();
        last = &(*last)->next;
        if (tk.kind != closing && !took(K_COMMA)) {
            fail("',' or '%s' is needed behind %s, found %s", token_name(closing), behind, found());
        }
    }
    return list;
}

static struct node *arguments(void)
{
    struct node *list = NULL;
    struct node **last = &list;
    while (tk.kind != K_RIGHT) {
        struct node *n;
        if (tk.kind == K_NAME && following() == ':') {
            n = node(N_NAMED);
            n->name = tk.name;
            next();
            next();
            n->a = expression();
        } else {
            n = expression();
            if (tk.kind == K_FOR) {
                n = comprehension(n);
            }
        }
        *last = n;
        last = &n->next;
        if (tk.kind != K_RIGHT && !took(K_COMMA)) {
            fail("',' or ')' is needed behind the argument, found %s", found());
        }
    }
    return list;
}

struct node *parameters(int closing)
{
    struct node *list = NULL;
    struct node **last = &list;
    while (tk.kind != closing) {
        struct node *n = node(N_PARAM);
        if (tk.kind != K_NAME) {
            fail("a name is needed for the argument, found %s", found());
        }
        n->name = tk.name;
        next();
        if (took(K_COLON)) {
            n->a = type_expression();
        }
        if (took(K_SET)) {
            n->b = expression();
        }
        *last = n;
        last = &n->next;
        if (tk.kind != closing && !took(K_COMMA)) {
            fail("',' or ')' is needed behind the argument, found %s", found());
        }
    }
    return list;
}

/* fn(x) -> x * x, or fn(x) -> int do and a block up to end. */
static struct node *function_value(void)
{
    struct node *n = node(N_FN);
    next();
    need(K_LEFT, "behind 'fn'");
    deeper(1);
    n->a = parameters(K_RIGHT);
    deeper(-1);
    next();
    if (tk.kind == K_DO || line_has(K_DO, 0)) {
        int kept;
        if (took(K_ARROW)) {
            n->c = type_expression();
        }
        kept = no_brackets();
        need(K_DO, "in front of the block of fn");
        inner++;
        n->b = block("fn", n->at);
        inner--;
        n->op = 1;
        brackets(kept);
        close_block();
        return n;
    }
    need(K_ARROW, "behind the arguments of fn; a block begins with 'do'");
    n->b = node(N_RETURN);
    n->b->op = 1;                      /* a value, or only a call without one */
    n->b->a = expression();
    return n;
}

/* 500 ms, 2 s, 5 min, 1 h: the unit stands behind what was read already. In ms. */
struct node *with_unit(struct node *value)
{
    static const struct { const char *name; int ms; } units[] = { { "ms", 1 }, { "s", 1000 }, { "min", 60000 }, { "h", 3600000 } };
    struct node *n;
    for (int i = 0; i < 4; i++) {
        if (tk.kind == K_NAME && strcmp(tk.name->text, units[i].name) == 0) {
            next();
            if (value->kind == N_REAL || value->kind == N_DECIMAL) {
                fail("a time is a whole number: 500 ms, 2 s, 5 min, 1 h");
            }
            if (value->kind == N_INT) {
                if (value->value > 172800000 / units[i].ms) {
                    fail("a time has at most 48 hours");
                }
                value->value *= units[i].ms;
                return value;
            }
            n = node(N_BINARY);
            n->at = value->at;
            n->op = K_STAR;
            n->a = value;
            n->b = node(N_INT);
            n->b->value = units[i].ms;
            return n;
        }
    }
    fail("a time needs a unit: ms, s, min or h; found %s", found());
    return NULL;
}

static int at_unit(void)
{
    return tk.kind == K_NAME && (strcmp(tk.name->text, "ms") == 0 || strcmp(tk.name->text, "s") == 0
                                 || strcmp(tk.name->text, "min") == 0 || strcmp(tk.name->text, "h") == 0);
}

/* wait 2 s, wait until condition, wait until condition or 5 s */
static struct node *wait_for(void)
{
    struct node *n = node(N_WAIT);
    struct node *value;
    if (word("until")) {
        fail("'until' stands behind 'wait'");
    }
    next();
    if (tk.kind == K_NAME && strcmp(tk.name->text, "until") == 0) {
        next();
        value = expression();
        if (at_unit()) {
            if (value->kind != N_OR) {
                fail("a time stands behind 'or' here: wait until x > 5 or 2 s");
            }
            n->b = with_unit(value->b);
            value = value->a;
        }
        n->a = later(value, NULL, FN_TEST);
        n->a->b->text = "'wait until'";
        return n;
    }
    n->op = 1;
    n->b = with_unit(expression());
    return n;
}

static struct node *primary(void)
{
    struct node *n;
    switch (tk.kind) {
    case K_INT:
        n = node(N_INT);
        n->value = tk.value;
        next();
        return n;
    case K_REAL:
        n = node(N_REAL);
        n->value = tk.value;
        next();
        return n;
    case K_DECIMAL:
        n = node(N_DECIMAL);
        n->value = tk.value;
        n->high = tk.high;
        next();
        return n;
    case K_TEXT:
        return text();
    case K_YES:
    case K_NO:
    case K_MAYBE:
        n = node(N_TRUTH);
        n->value = tk.kind == K_YES ? 1 : tk.kind == K_NO ? -1 : 0;
        next();
        return n;
    case K_NOTHING:
        n = node(N_NOTHING);
        next();
        return n;
    case K_NAME:
        if (word("wait") || word("until")) {
            return wait_for();
        }
        n = node(N_NAME);
        n->name = tk.name;
        next();
        if (tk.kind == K_NAME && strcmp(tk.name->text, "of") == 0) {
            next();                        /* Stack of int() */
            n->b = type_expression();
            if (tk.kind != K_LEFT) {
                fail("this is a type; an object of it is made with ( ) behind it, found %s", found());
            }
        }
        return n;
    case K_SELF:
        n = node(N_SELF);
        next();
        return n;
    case K_SUPER:
        n = node(N_SUPER);
        next();
        if (tk.kind != K_DOT) {
            fail("'super' stands in front of a method: super.area()");
        }
        return n;
    case K_FN:
        return function_value();
    case K_MATCH:
        return match_arms(1);
    case K_IF:
        n = node(N_CHOOSE);
        next();
        n->a = expression();
        need(K_THEN, "behind the condition");
        n->b = expression();
        need(K_ELSE, "behind the value");
        n->c = expression();
        return n;
    case K_ASK:
        n = node(N_ASK);
        next();
        if (tk.kind == K_NEWLINE || tk.kind == K_RIGHT) {
            n->a = piece("", 0);
        } else {
            n->a = binary(10);
        }
        return n;
    case K_LEFT:
        n = node(N_TUPLE);
        deeper(1);
        next();
        n->a = values(K_RIGHT, "the value");
        deeper(-1);
        next();
        if (n->a == NULL) {
            fail("there is nothing between ( and )");
        }
        if (n->a->next == NULL) {
            n = n->a;
            if (n->kind == N_BINARY) {
                n->value = 1;              /* in brackets: may be compared again */
            }
        }
        return n;
    case K_OPEN:
        n = node(N_LIST);
        deeper(1);
        next();
        if (tk.kind != K_CLOSE) {
            n->a = expression();
            if (n->a->kind == N_RANGE && tk.kind == K_NAME && strcmp(tk.name->text, "by") == 0) {
                next();
                n->a->c = expression();
            }
            if (tk.kind == K_FOR) {
                n = comprehension(n->a);
            } else if (tk.kind != K_CLOSE) {
                need(K_COMMA, "between the items of a list");
                n->a->next = values(K_CLOSE, "the item");
            }
        }
        if (tk.kind != K_CLOSE) {
            fail("']' is needed behind the list, found %s", found());
        }
        deeper(-1);
        next();
        return n;
    case K_BRACE: {
        struct node **last;
        n = node(N_MAP);
        last = &n->a;
        deeper(1);
        next();
        while (tk.kind != K_UNBRACE) {
            *last = expression();
            if (n->a->next == NULL && tk.kind != K_COLON) {
                n->op = 1;                 /* {1, 2} is a set */
            }
            if (n->op == 0) {
                need(K_COLON, "between key and value");
                (*last)->next = expression();
                last = &(*last)->next;
            }
            last = &(*last)->next;
            if (tk.kind != K_UNBRACE && !took(K_COMMA)) {
                fail("',' or '}' is needed behind the value, found %s", found());
            }
        }
        deeper(-1);
        next();
        return n;
    }
    case K_PATTERN:
        fail("a pattern of trits stands in an arm of match");
    case K_NEWLINE:
        fail("a value is needed here, but the line ends");
    }
    fail("a value is needed here, found %s", found());
    return NULL;
}

struct node *operand(void)
{
    struct node *n = primary();
    struct node *safe = NULL;              /* the last ?. - everything behind it belongs to it */
    for (;;) {
        struct node *outer;
        if (n->kind == N_MATCH || n->kind == N_FN && n->op) {
            return n;
        }
        if (tk.kind == K_WITH && following() == '(') {
            outer = node(N_WITH);
            outer->a = n;
            next();
            deeper(1);
            next();
            outer->b = arguments();
            deeper(-1);
            next();
        } else if (tk.kind == K_LEFT && tk.glued) {
            outer = node(N_CALL);
            outer->a = n;
            outer->at = n->at;
            deeper(1);
            next();
            outer->b = arguments();
            deeper(-1);
            next();
        } else if (tk.kind == K_OPEN && tk.glued) {
            outer = node(N_INDEX);
            outer->a = n;
            deeper(1);
            next();
            outer->b = expression();
            deeper(-1);
            need(K_CLOSE, "behind the place");
        } else if (tk.kind == K_DOT) {
            next();
            outer = node(N_MEMBER);
            outer->a = n;
            if (tk.name == NULL) {
                fail("a name is needed behind '.', found %s", found());
            }
            outer->name = tk.name;
            next();
        } else if (tk.kind == K_SAFE) {
            if (safe) {
                safe->b = n;
                n = safe;
            }
            safe = node(N_SAFE);
            safe->a = n;
            next();
            if (tk.name == NULL) {
                fail("a name is needed behind '?.', found %s", found());
            }
            outer = node(N_MEMBER);
            outer->name = tk.name;
            outer->a = node(N_TEMP);
            safe->d = outer->a;
            next();
        } else {
            if (safe) {
                safe->b = n;
                n = safe;
            }
            return n;
        }
        n = outer;
        look_at_stack();
    }
}

/* --- types --- */

struct node *type_expression(void)
{
    struct node *n;
    if (tk.kind == K_LEFT) {
        struct node **last;
        n = node(N_T_TUPLE);
        last = &n->a;
        next();
        do {
            *last = type_expression();
            last = &(*last)->next;
        } while (took(K_COMMA));
        need(K_RIGHT, "behind the types");
        if (n->a->next == NULL) {
            n = n->a;
        }
    } else if (took(K_FN)) {
        struct node **last;
        n = node(N_T_FN);
        last = &n->a;
        need(K_LEFT, "behind 'fn'");
        while (tk.kind != K_RIGHT) {
            *last = type_expression();
            last = &(*last)->next;
            if (tk.kind != K_RIGHT) {
                need(K_COMMA, "between the types");
            }
        }
        next();
        if (took(K_ARROW)) {
            n->b = type_expression();
        }
        return n;
    } else if (tk.kind == K_NAME) {
        n = node(N_T_NAME);
        n->name = tk.name;
        next();
        if (strcmp(n->name->text, "series") == 0 && tk.kind == K_NAME && strcmp(tk.name->text, "of") == 0) {
            next();
            n->kind = N_T_SERIES;
            n->a = type_expression();
            return n;
        }
        if (strcmp(n->name->text, "pointer") == 0) {
            if (tk.kind != K_NAME || strcmp(tk.name->text, "to") != 0) {
                fail("a pointer needs the type of what it shows to: pointer to int");
            }
            next();
            n->kind = N_T_POINTER;
            n->a = type_expression();
            return n;
        }
        if (tk.kind == K_NAME && strcmp(tk.name->text, "of") == 0 && strcmp(n->name->text, "list") != 0 && strcmp(n->name->text, "map") != 0
            && strcmp(n->name->text, "set") != 0) {
            next();
            n->kind = N_T_OF;
            n->a = type_expression();
            return n;
        }
        if (strcmp(n->name->text, "set") == 0) {
            if (tk.kind != K_NAME || strcmp(tk.name->text, "of") != 0) {
                fail("a set needs the type of its items: set of int");
            }
            next();
            n->kind = N_T_SET;
            n->a = type_expression();
            return n;
        }
        if ((strcmp(n->name->text, "list") == 0 || strcmp(n->name->text, "map") == 0)) {
            int map = n->name->text[0] == 'm';
            if (tk.kind != K_NAME || strcmp(tk.name->text, "of") != 0) {
                fail(map ? "a map needs its types: map of text to int" : "a list needs the type of its items: list of int");
            }
            next();
            n->kind = map ? N_T_MAP : N_T_LIST;
            n->a = type_expression();
            if (map) {
                if (tk.kind != K_NAME || strcmp(tk.name->text, "to") != 0) {
                    fail("a map needs its types: map of text to int");
                }
                next();
                n->b = type_expression();
            }
            return n;
        }
    } else {
        fail("a type is needed here, found %s", found());
    }
    if (tk.kind == K_QUESTION) {
        struct node *maybe = node(N_T_MAYBE);
        next();
        maybe->a = n;
        n = maybe;
    }
    return n;
}
