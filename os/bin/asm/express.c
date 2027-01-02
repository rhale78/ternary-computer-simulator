/* express.c - constant expressions. Almost all are one number, or a symbol plus a number; only the others become a
   tree that waits for the layout. */
#include "asm.h"
#include <bits.h>

int is_real;
int space;

static int depth;

static void parse_sum(struct value *v);

/* --- working out --- */

static int too_big(void)
{
    fail("The expression gives more than fits in a word (up to %d).", WORD_MAX);
    return 0;
}

/* One operation on plain numbers. Unary ones use only the right side. */
int compute(int op, int left, int right)
{
    int result = 0;
    switch (op) {
    case N_ADD:
    case N_SUBTRACT:
        if (op == N_SUBTRACT) {
            right = -right;
        }
        result = left + right;
        if (left > 0 && right > 0 && result < 0 || left < 0 && right < 0 && result > 0) {
            return too_big();
        }
        return result;
    case N_MULTIPLY:
        if (__mulh(left, right) != 0) {
            return too_big();
        }
        return left * right;
    case N_DIVIDE:
    case N_REMAINDER:
        if (right == 0) {
            fail("The expression divides by zero.");
        }
        return op == N_DIVIDE ? left / right : left % right;
    case N_NEGATE:
        return -right;
    case N_LOW:
        return (char)right;
    }
    return right >> 9;                 /* rounding to nearest is exactly what taking the high tryte means */
}

/* The symbol's value, and how often the load address is contained in it. */
int symbol_value(struct sym *s, int *bases)
{
    int value;
    *bases = 0;
    space = 0;
    if (s->kind == S_IMPORT) {
        *bases = 1;
        space = 1 + s->section;
        return s->value;
    }
    if (s->kind == S_LABEL) {
        *bases = 1;
        return final_address(s->section, s->value);
    }
    if (s->kind == S_CONSTANT) {
        return s->value;
    }
    if (s->kind == S_UNDEFINED) {
        fail("'%s' is not defined.", s->name->text);
    }
    if (s->busy) {
        fail("The constant '%s' is defined by itself.", s->name->text);
    }
    s->busy = 1;
    value = evaluate(s->expression, bases);
    s->busy = 0;
    return value;
}

int evaluate(struct node *node, int *bases)
{
    int left = 0;
    int right;
    int left_bases = 0;
    int right_bases;
    int left_space;
    if (node->op == N_NUMBER) {
        *bases = 0;
        space = 0;
        return node->number;
    }
    if (node->op == N_SYMBOL) {
        return symbol_value((struct sym *)node->number, bases);
    }
    if (node->left) {
        left = evaluate(node->left, &left_bases);
    }
    left_space = space;
    right = evaluate(node->right, &right_bases);
    if (left_bases && right_bases && left_space != space) {
        fail("The two addresses are in different parts: only the loader knows how far a library is from the program, and its variables from its code.");
    }
    if (left_bases) {
        space = left_space;
    }
    if (node->op == N_ADD) {
        *bases = left_bases + right_bases;
    } else if (node->op == N_SUBTRACT || node->op == N_NEGATE) {
        *bases = left_bases - right_bases;
    } else {
        *bases = 0;
        if (left_bases || right_bases) {
            fail("Only a constant can be added to or subtracted from an address, because the loader decides where the program goes.");
        }
    }
    return compute(node->op, left, right);
}

/* --- reading --- */

static struct node *new_node(int op, int number, struct node *left, struct node *right)
{
    struct node *node = keep(sizeof(struct node));
    node->op = op;
    node->number = number;
    node->left = left;
    node->right = right;
    return node;
}

/* A tree for a value that was still in its simple form. */
struct node *make_node(struct value *v)
{
    struct node *node;
    if (v->kind == V_NODE) {
        return (struct node *)v->ref;
    }
    if (v->kind == V_NUMBER) {
        return new_node(N_NUMBER, v->number, NULL, NULL);
    }
    if (((struct sym *)v->ref)->local) {
        scope_pinned = 1;
    }
    node = new_node(N_SYMBOL, v->ref, NULL, NULL);
    return v->number ? new_node(N_ADD, 0, node, new_node(N_NUMBER, v->number, NULL, NULL)) : node;
}

static void combine(int op, struct value *left, struct value *right)
{
    if (is_real) {
        fail("The assembler calculates with whole numbers only. Write the result, such as 2.5.");
    }
    if (right->kind == V_NUMBER) {
        if (left->kind == V_NUMBER) {
            left->number = compute(op, left->number, right->number);
            return;
        }
        if (left->kind == V_SYMBOL && (op == N_ADD || op == N_SUBTRACT)) {
            left->number = compute(op, left->number, right->number);
            return;
        }
    } else if (right->kind == V_SYMBOL && left->kind == V_NUMBER && op == N_ADD) {
        right->number = compute(N_ADD, left->number, right->number);
        *left = *right;
        return;
    }
    left->ref = (int)new_node(op, 0, make_node(left), make_node(right));
    left->number = 0;
    left->kind = V_NODE;
}

static void apply(int op, struct value *v)
{
    if (v->kind == V_NUMBER) {
        if (is_real && op == N_NEGATE) {
            float turned = -*(float *)&v->number;   /* only the mantissa changes */
            v->number = *(int *)&turned;
            return;
        }
        v->number = compute(op, 0, v->number);
        return;
    }
    v->ref = (int)new_node(op, 0, NULL, make_node(v));
    v->number = 0;
    v->kind = V_NODE;
}

static void take_symbol(struct value *v)
{
    struct sym *s = symbol_of(token_name);
    v->number = 0;
    if (s->kind == S_CONSTANT) {
        if (s == being_defined) {
            fail("The constant '%s' is defined by itself.", s->name->text);
        }
        v->number = s->value;
        v->kind = V_NUMBER;
        is_real |= s->real;
    } else {
        v->ref = (int)s;
        v->kind = V_SYMBOL;
    }
    advance();
}

static void parse_parentheses(struct value *v)
{
    parse_sum(v);
    if (!accept(')')) {
        fail("A closing ) was expected, but found %s.", token_text());
    }
}

static void parse_unary(struct value *v)
{
    if (++depth > NESTING) {
        fail("The expression is nested more than %d deep.", NESTING);
    }
    switch (token) {
    case T_NUMBER:
        v->number = token_number;
        v->kind = V_NUMBER;
        is_real |= token_real;
        advance();
        break;
    case T_NAME: {
        struct name *name = token_name;
        if (name->length == 2 && *cursor <= '(' && followed_by('(')) {
            int op = stricmp(name->text, "lo") == 0 ? N_LOW : stricmp(name->text, "hi") == 0 ? N_HIGH : 0;
            if (op) {
                advance();
                advance();
                parse_parentheses(v);
                apply(op, v);
                is_real = 0;           /* half of a float is a tryte like any other */
                break;
            }
        }
        if (name->length == 4 && *cursor <= '(' && followed_by('(') && stricmp(name->text, "bits") == 0) {
            advance();
            advance();
            parse_parentheses(v);
            if (is_real) {
                fail("bits() takes a whole number.");
            }
            if (v->kind != V_NUMBER) {
                fail("The value must be known here: write a number in bits(), not a name.");
            }
            if (v->number < -131072 || v->number > 262143) {
                fail("A word holds 18 bits, -131072 to 262143, not %d.", v->number);
            }
            v->number = bits(v->number);
            break;
        }
        if (name->kind == W_REGISTER) {
            char upper[4];
            strupr(strcpy(upper, name->text));
            fail("%s is a register and cannot be part of a constant. For a symbol with this name write @%s.", upper, name->text);
        }
        take_symbol(v);
        break;
    }
    case '-':
        advance();
        parse_unary(v);
        apply(N_NEGATE, v);
        break;
    case '(':
        advance();
        parse_parentheses(v);
        break;
    case '$': {
        struct sym *mark = new_symbol(1);
        advance();
        need_block();
        mark->local = 1;
        mark->kind = S_LABEL;
        mark->section = section;
        mark->value = statement;
        mark->block = block;
        v->number = 0;
        v->ref = (int)mark;
        v->kind = V_SYMBOL;
        break;
    }
    case '@':
        advance();
        if (token != T_NAME) {
            fail("@ stands before the name of a symbol, but found %s.", token_text());
        }
        take_symbol(v);
        break;
    case T_STRING:
        fail("Text cannot be used here. Put it in .data with .asciz and use its label, or write one character as 'A'.");
    default:
        fail("A number, a name or an expression was expected, but found %s.", token_text());
    }
    depth--;
}

static void parse_product(struct value *v)
{
    parse_unary(v);
    while (token == '*' || token == '/' || token == '%') {
        struct value right;
        int op = token == '*' ? N_MULTIPLY : token == '/' ? N_DIVIDE : N_REMAINDER;
        advance();
        parse_unary(&right);
        combine(op, v, &right);
    }
}

static void parse_rest(struct value *v)
{
    while (token == '+' || token == '-') {
        struct value right;
        int op = token == '+' ? N_ADD : N_SUBTRACT;
        advance();
        parse_product(&right);
        combine(op, v, &right);
    }
}

static void parse_sum(struct value *v)
{
    parse_product(v);
    parse_rest(v);
}

void parse_expression(struct value *v)
{
    depth = 0;
    is_real = 0;
    parse_sum(v);
}

/* The part of an address after the register, from its sign on: [FP-6+2]. */
void parse_offset(struct value *v)
{
    depth = 0;
    is_real = 0;
    v->number = 0;
    v->kind = V_NUMBER;
    parse_rest(v);
}
