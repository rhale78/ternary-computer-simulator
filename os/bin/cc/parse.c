/* parse.c - the grammar of expressions. */
#include "cc.h"

struct node *in_parentheses;

/* How tightly the operators bind, and what they are in the tree; by the kind of their token. */
char precedences[P_LAST];
char operations[P_LAST];

/* --- small steps --- */

int accept(int mark)
{
    if (tk.kind != mark) {
        return 0;
    }
    advance();
    return 1;
}

int accept_word(int keyword)
{
    if (!AT_NAME(keyword)) {
        return 0;
    }
    advance();
    return 1;
}

char *describe(void)
{
    char *text;
    char *quoted;
    if (tk.kind == T_END) {
        return "the end of the file";
    }
    text = spelling(&tk);
    quoted = take(strlen(text) + 3);
    sprintf(quoted, "'%s'", text);
    return quoted;
}

void expect(int mark, const char *where)
{
    int at = tk.at;
    if (tk.kind == mark) {
        advance();
        return;
    }
    /* A missing ; or ) belongs to the line where the token before it ended, not to the next statement. */
    if (mark == ';' || mark == ')') {
        at = previous;
    }
    error(at, "'%s' expected %s, found %s", mark_text(mark), where, describe());
    longjmp(*recover, 1);
}

struct name *expect_name(const char *what)
{
    struct name *name = (struct name *)tk.value;
    if (tk.kind != T_NAME || name->keyword) {
        fail("%s expected, found %s", what, describe());
    }
    advance();
    return name;
}

struct text_list *parse_strings(void)
{
    struct text_list *first = NULL;
    struct text_list **last = &first;
    while (tk.kind == T_STRING) {
        struct text_list *s = take(sizeof(struct text_list));
        s->next = NULL;
        s->text = (struct text *)tk.text;
        *last = s;
        last = &s->next;
        advance();
    }
    return first;
}

/* Strings that stand next to each other join. */
struct text *parse_string(void)
{
    struct text_list *first = parse_strings();
    struct text *text;
    int length = 0;
    if (first->next == NULL) {
        return first->text;
    }
    for (struct text_list *s = first; s; s = s->next) {
        length += s->text->length;
    }
    text = keep(sizeof(struct text) + length);
    text->length = 0;
    for (struct text_list *s = first; s; s = s->next) {
        memcpy(text->s + text->length, s->text->s, s->text->length);
        text->length += s->text->length;
    }
    text->s[length] = 0;
    return text;
}

int parse_constant(const char *what)
{
    int at = tk.at;
    struct node *e = parse_conditional();
    if (e->op == N_NUMBER) {
        if (!IS_FLOAT(e->type)) {
            return e->value;
        }
        error(at, "%s must be a whole number", what);
        return 1;
    }
    error(at, "%s must be a constant", what);
    return 1;
}

/* --- names --- */

/* (a, b, c): the opening parenthesis is already gone. */
static struct node *parse_arguments(int *count)
{
    struct node *first = NULL;
    struct node **last = &first;
    *count = 0;
    if (tk.kind != ')') {
        do {
            struct node *n = new_node(N_ARGUMENT, &type_int, parse_assignment(), NULL);
            *last = n;
            last = &n->b;
            ++*count;
        } while (accept(','));
    }
    expect(')', "after the arguments");
    return first;
}

static struct node *parse_va(int at, struct name *name)
{
    struct node *list;
    struct node *n;
    struct type *type;
    const char *word = name->text + 3;
    if (strcmp(word, "start") == 0) {
        advance();
        expect('(', "after va_start");
        list = parse_assignment();
        if (accept(',')) {
            parse_assignment();
        }
        expect(')', "after va_start(list, last");
        if (function == NULL || !function->type->variadic) {
            error(at, "va_start only works in a function whose parameters end with ...");
        }
        return retype(assign(at, list, new_node(N_VA_START, int_pointer, NULL, NULL)), &type_void);
    }
    if (strcmp(word, "arg") == 0) {
        advance();
        expect('(', "after va_arg");
        list = parse_assignment();
        expect(',', "between the list and the type");
        type = parse_type_name();
        expect(')', "after va_arg(list, type");
        if (!IS_SCALAR(type)) {
            error(at, "va_arg cannot read '%s'", show(type));
            type = &type_int;
        }
        n = update(at, N_ADD, list, number(1, &type_int), 1);
        return dereference(at, cast(at, pointer_to(type), n));
    }
    if (strcmp(word, "end") == 0) {
        advance();
        expect('(', "after va_end");
        parse_assignment();
        expect(')', "after va_end(list");
        n = number(0, &type_void);
        n->effect = 1;
        return n;
    }
    return NULL;
}

static struct node *parse_name(void)
{
    int at = tk.at;
    int count;
    struct name *name = (struct name *)tk.value;
    struct sym *s = name->sym;
    struct node *n;
    if (s) {
        if (s->kind == S_TYPEDEF) {
            fail("'%s' is a type; a value was expected", name->text);
        }
        advance();
        return variable(s);
    }
    if (name->text[0] == '_' && name->text[1] == '_') {
        static const char *builtins[] = {
            "__in", "__out", "__syscall", "__trit", "__nti", "__pti", "__cons", "__dot", "__mulh", "__swap", NULL
        };
        for (int i = 0; builtins[i]; i++) {
            if (strcmp(builtins[i], name->text) == 0) {
                advance();
                if (tk.kind != '(') {
                    fail("'(' expected after %s, found %s", name->text, describe());
                }
                advance();
                n = parse_arguments(&count);
                return builtin(at, name, n, count);
            }
        }
    } else if (name->text[0] == 'v' && name->text[1] == 'a' && name->text[2] == '_') {
        n = parse_va(at, name);
        if (n) {
            return n;
        }
    }
    if (peek()->kind == '(' && strcmp(name->text, "UNCHECKED") == 0) {
        advance();
        advance();
        places_off++;
        unchecked++;
        n = parse_expression();
        unchecked--;
        expect(')', "behind UNCHECKED(");
        return n;
    }
    advance();
    if (tk.kind == '(') {
        error(at, "function '%s' is not declared; add its #include or a prototype such as int %s(int x);", name->text, name->text);
        advance();
        parse_arguments(&count);
        return number(0, &type_int);
    }
    error(at, "'%s' is not declared", name->text);
    /* Declare it silently so that one mistake is reported once. */
    declare(name, S_CONSTANT, &type_int, at);
    return number(0, &type_int);
}

/* --- expressions --- */

static struct node *parse_primary(void)
{
    struct node *n;
    switch (tk.kind) {
    case T_NUMBER:
    case T_REAL:
    case T_CHARACTER:
        n = number(tk.value, tk.kind == T_REAL ? &type_float : &type_int);
        advance();
        return n;
    case T_STRING:
        return string_node(parse_string());
    case '(':
        advance();
        n = parse_expression();
        expect(')', "to close the parenthesis");
        in_parentheses = n;
        return n;
    case T_NAME:
        if (((struct name *)tk.value)->keyword == 0) {
            return parse_name();
        }
        break;
    case T_BAD:
        if (tk.value == '"' || tk.value == '\'') {
            fail("this %c is not closed on the same line", tk.value);
        }
        fail("the character %c has no meaning here", tk.value);
    }
    fail("an expression was expected, found %s", describe());
    return NULL;
}

static struct node *parse_postfix(void)
{
    struct node *e = parse_primary();
    while (1) {
        int at = tk.at;
        int mark = tk.kind;
        struct node *n;
        int count;
        switch (mark) {
        case '[':
            advance();
            n = parse_expression();
            expect(']', "after the index");
            e = element(at, e, n);
            break;
        case '(':
            advance();
            n = parse_arguments(&count);
            e = call(at, e, n, count);
            break;
        case '.':
        case P_ARROW:
            advance();
            e = member(at, e, expect_name("a member name"), mark == P_ARROW);
            break;
        case P_MORE:
        case P_LESS:
            advance();
            e = update(at, mark == P_MORE ? N_ADD : N_SUB, e, number(1, &type_int), 1);
            break;
        default:
            return e;
        }
    }
}

static struct node *parse_unary(void)
{
    CHECK_STACK();
    int at = tk.at;
    int mark = tk.kind;
    struct type *type;
    switch (mark) {
    case P_MORE:
    case P_LESS:
        advance();
        return update(at, mark == P_MORE ? N_ADD : N_SUB, parse_unary(), number(1, &type_int), 0);
    case '&':
    case '*':
    case '+':
    case '-':
    case '~':
    case '!':
        advance();
        return unary(at, mark, parse_unary());
    case '(':
        if (!at_type(peek())) {
            break;
        }
        advance();
        type = parse_type_name();
        expect(')', "after the type of a cast");
        if (tk.kind == '{') {
            fail("compound literals are not part of Tern C; declare a variable instead");
        }
        return cast(at, type, parse_unary());
    case T_NAME:
        if (((struct name *)tk.value)->keyword != K_SIZEOF) {
            break;
        }
        advance();
        if (tk.kind == '(' && at_type(peek())) {
            advance();
            type = parse_type_name();
            expect(')', "after sizeof(type");
        } else {
            struct wrong *older = wrong_indexes;
            type = parse_unary()->type;
            wrong_indexes = older;     /* sizeof works nothing out */
        }
        if (!is_complete(type)) {
            error(at, "the size of '%s' is not known", show(type));
        }
        return number(size_of(type), &type_int);
    }
    return parse_postfix();
}

static struct node *parse_binary(int minimum)
{
    struct node *left = parse_unary();
    while (1) {
        int mark = tk.kind;
        int precedence = precedences[mark];
        int at = tk.at;
        struct node *right;
        if (precedence == 0 || precedence < minimum) {
            return left;
        }
        advance();
        right = parse_binary(precedence + 1);
        left = precedence <= 2 ? logical(at, operations[mark], left, right) : binary(at, operations[mark], left, right);
    }
}

struct node *parse_conditional(void)
{
    struct node *c = parse_binary(1);
    struct node *a;
    struct node *b;
    struct node *d;
    int at = tk.at;
    if (tk.kind == '?') {
        advance();
        a = parse_expression();
        expect(':', "between the two choices of ?");
        b = parse_conditional();
        return choose(at, c, a, b);
    }
    if (tk.kind == P_SELECT) {
        advance();
        a = parse_conditional();
        expect(':', "between the three choices of ??");
        b = parse_conditional();
        expect(':', "between the three choices of ??");
        d = parse_conditional();
        return select(at, c, a, b, d);
    }
    return c;
}

struct node *parse_assignment(void)
{
    struct node *left = parse_conditional();
    int mark = tk.kind;
    int at = tk.at;
    if (mark == '=') {
        advance();
        return assign(at, left, parse_assignment());
    }
    if (mark >= P_SHL_SET && mark < P_LAST) {
        static const char sets[] = { N_SHL, N_SHR, N_ADD, N_SUB, N_MUL, N_DIV, N_MOD, N_AND, N_OR, N_XOR, N_MASK };
        advance();
        return update(at, sets[mark - P_SHL_SET], left, parse_assignment(), 0);
    }
    return left;
}

struct node *parse_expression(void)
{
    struct node *e = parse_assignment();
    while (accept(',')) {
        e = comma(e, parse_assignment());
    }
    return e;
}

/* Tern C cannot write tables by index, so these are filled at the start. */
static void operator_is(int mark, int precedence, int op)
{
    precedences[mark] = precedence;
    operations[mark] = op;
}

void operators_start(void)
{
    operator_is(P_OROR, 1, N_OROR);
    operator_is(P_ANDAND, 2, N_ANDAND);
    operator_is('|', 3, N_OR);
    operator_is('^', 4, N_XOR);
    operator_is('&', 5, N_AND);
    operator_is('@', 5, N_MASK);
    operator_is(P_EQ, 6, N_EQ);
    operator_is(P_NE, 6, N_NE);
    operator_is('<', 7, N_LT);
    operator_is('>', 7, N_GT);
    operator_is(P_LE, 7, N_LE);
    operator_is(P_GE, 7, N_GE);
    operator_is(P_COMPARE, 8, N_COMPARE);
    operator_is(P_SHL, 9, N_SHL);
    operator_is(P_SHR, 9, N_SHR);
    operator_is('+', 10, N_ADD);
    operator_is('-', 10, N_SUB);
    operator_is('*', 11, N_MUL);
    operator_is('/', 11, N_DIV);
    operator_is('%', 11, N_MOD);
}
