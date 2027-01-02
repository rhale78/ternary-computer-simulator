/* operand.c - instructions. The operands are read into a few variables and written out at once. */
#include "asm.h"
#include "shapes.h"

static struct instruction *now;        /* being read, for messages */
static int op;
static int form;
static int rd;
static int rs;
static struct value constant;          /* when form is not R */

enum { M_REGISTER, M_OFFSET, M_FIXED, M_UP, M_DOWN };

static const char *usage(void)
{
    static char text[90];
    const char *format;
    switch (now->shape) {
    case I_ALU:
        format = now->forms == 3 ? "%s A, B or %s A, 5 or %s A, B, 5" : "%s A, B or %s A, 2 or %s A, B, 2";
        break;
    case I_PAIR:
        format = "%s A, B";
        break;
    case I_MOVE:
    case I_COMPARE:
        format = "%s A, B or %s A, 5";
        break;
    case I_UNARY:
        format = "%s A or %s A, B";
        break;
    case I_SET:
    case I_STACK:
    case I_TEST:
        format = "%s A";
        break;
    case I_JUMP:
        format = "%s label or %s [B]";
        break;
    case I_THREE_WAY:
        format = "%s less, greater";
        break;
    case I_LOOP:
        format = "%s B, label";
        break;
    case I_LOAD:
        format = "%s A, [X] or [X+4] or [label] or [X]+ or -[X]";
        break;
    case I_STORE:
        format = "%s [X], A, also with [X+4], [label], [X]+ or -[X]";
        break;
    case I_SWAP:
        format = "%s A, [X] or [X+4]";
        break;
    case I_LOAD_FIXED:
        format = "%s A, [label]";
        break;
    case I_STORE_FIXED:
        format = "%s [label], A";
        break;
    case I_LOAD_UP:
    case I_LOAD_DOWN:
        format = "%s A, [X]";
        break;
    case I_STORE_UP:
    case I_STORE_DOWN:
        format = "%s [X], A";
        break;
    case I_IN:
        format = "%s A, 27 or %s A, [B]";
        break;
    case I_OUT:
        format = "%s 99, A or %s [B], A";
        break;
    case I_TRAP:
        format = "%s 33";
        break;
    case I_READ_SPECIAL:
        format = "%s A, EPC";
        break;
    case I_WRITE_SPECIAL:
        format = "%s IVEC, A";
        break;
    default:
        format = "%s";
    }
    snprintf(text, sizeof(text), format, now->text, now->text, now->text);
    return text;
}

/* "MOV: a comma was expected, but found 'X'. Write MOV A, B or MOV A, 5." */
static void expected(const char *what)
{
    fail("%s: %s was expected, but found %s. Write %s.", now->text, what, token_text(), usage());
}

static void wrong(const char *problem)
{
    fail("%s: %s. Write %s.", now->text, problem, usage());
}

static void comma(void)
{
    if (token != ',') {
        expected("a comma");
    }
    advance();
}

static void close_bracket(void)
{
    if (token != ']') {
        expected("a closing ]");
    }
    advance();
}

#define AT_REGISTER (token == T_NAME && token_name->kind == W_REGISTER)

static int parse_register(void)
{
    int field;
    if (!AT_REGISTER) {
        expected("a register (A B C D E X Y FP SP)");
    }
    field = token_name->meaning;
    advance();
    return field;
}

static void parse_constant(void)
{
    if (token == T_END) {
        wrong("an operand is missing");
    }
    parse_expression(&constant);
    form = FORM_I;
}

static int parse_register_or_constant(void)
{
    struct name *name = token_name;
    int field;
    if (!AT_REGISTER) {
        if (token == '[') {
            wrong("memory is only reached with LD, LDT, ST and STT");
        }
        parse_constant();
        return 0;
    }
    field = name->meaning;
    advance();
    if (token == '+' || token == '-' || token == '*' || token == '/' || token == '%') {
        char upper[4];
        strupr(strcpy(upper, name->text));
        fail("%s is a register and cannot be part of a constant. For a symbol with this name write @%s.", upper, name->text);
    }
    return field;
}

static int parse_special(void)
{
    static const char *specials[9] = { "SCR1", "SCR0", "CAUSE", "CYC", "FLAGS", "EPC", "EFL", "IVEC", "CFG" };
    if (token == T_NAME) {
        for (int i = 0; i < 9; i++) {
            if (stricmp(token_name->text, specials[i]) == 0) {
                advance();
                return i - 4;
            }
        }
    }
    expected("a special register (FLAGS EPC EFL IVEC CFG CYC CAUSE SCR0 SCR1)");
    return 0;
}

static void parse_port(void)
{
    if (accept('[')) {
        rs = parse_register();
        close_bracket();
        return;
    }
    if (AT_REGISTER) {
        wrong("a register that holds the port number goes in brackets");
    }
    parse_constant();
}

/* [X] [X+4] [label] [X]+ -[X]. Returns how the address is given. */
static int parse_memory(void)
{
    int down = 0;
    int mode;
    if (token == '-') {
        down = 1;
        advance();
    }
    if (token != '[') {
        expected("an address in [ ]");
    }
    advance();
    if (!AT_REGISTER) {
        parse_constant();
        if (AT_REGISTER) {
            wrong("inside [ ] the register comes first");
        }
        close_bracket();
        if (down || token == '+') {
            wrong("only a register can step up or down");
        }
        return M_FIXED;
    }
    rs = token_name->meaning;
    advance();
    mode = M_REGISTER;
    if (token == '+' || token == '-') {
        parse_offset(&constant);
        form = FORM_I;
        mode = M_OFFSET;
    }
    close_bracket();
    if (mode == M_OFFSET) {
        if (down || token == '+') {
            wrong("stepping works with a plain register, without an offset");
        }
        return M_OFFSET;
    }
    if (down) {
        return M_DOWN;
    }
    if (token == '+') {
        advance();
        return M_UP;
    }
    return M_REGISTER;
}

/* Operations in the order plain, fixed address, step up, step down. */
static const char word_loads[4] = { -14, -18, -23, -25 };
static const char word_stores[4] = { -15, -19, -24, -26 };
static const char tryte_loads[4] = { -16, -20, -27, -29 };
static const char tryte_stores[4] = { -17, -21, -28, -30 };

/* The names that say it all, such as LDP and STA, allow only their own way to give the address. */
static void choose_access(int mode)
{
    const char *list = word_loads;
    int wanted = -1;
    switch (now->shape) {
    case I_LOAD_FIXED:
    case I_STORE_FIXED:
        wanted = M_FIXED;
        break;
    case I_LOAD_UP:
    case I_STORE_UP:
        wanted = M_UP;
        break;
    case I_LOAD_DOWN:
    case I_STORE_DOWN:
        wanted = M_DOWN;
        break;
    }
    if (wanted >= 0) {
        if (mode != wanted && !(mode == M_REGISTER && wanted != M_FIXED)) {
            wrong("this instruction has one fixed way to give the address");
        }
        if (wanted == M_FIXED) {
            form = FORM_L;
        }
        return;                        /* op is right already */
    }
    if (mode <= M_OFFSET) {
        return;
    }
    if (now->shape == I_SWAP) {
        wrong("SWP needs a register in the brackets");
    }
    if (mode == M_FIXED) {
        form = FORM_L;
    }
    if (op == -15) {
        list = word_stores;
    } else if (op == -16) {
        list = tryte_loads;
    } else if (op == -17) {
        list = tryte_stores;
    }
    op = list[mode - 1];
}

/* --- writing --- */

static void write_jump(int forced)
{
    int at = here();
    if (forced == FORM_L) {
        add_fix(K_LONG, at, &constant);
        *out = 6561 + op * 81 + rd * 9 + rs;
        out += 3;
    } else {
        add_fix(forced == FORM_I ? K_SHORT : K_JUMP, at, &constant);
        *out = op * 81 + rd * 9 + rs;
        out += 2;
    }
}

void parse_instruction(struct name *name)
{
    int forced = name->form;
    int first;
    if (section == BSS) {
        fail("Instructions cannot stand in .bss. Write .text before them.");
    }
    now = &instructions[name->meaning];
    op = now->op;
    rs = now->rs;
    rd = 0;
    form = FORM_R;
    advance();
    switch (now->shape) {
    case I_NONE:
        break;
    case I_ALU:
        rd = parse_register();
        comma();
        rs = parse_register_or_constant();
        if (form != FORM_R) {
            rs = rd;
        } else if (token == ',') {
            advance();
            if (AT_REGISTER) {
                fail("%s with three operands needs a constant as the last one. For three registers write MOV first: MOV A, B then %s A, C.",
                     now->text, now->text);
            }
            parse_constant();
        }
        break;
    case I_PAIR:
        rd = parse_register();
        comma();
        rs = parse_register();
        break;
    case I_MOVE:
        rd = parse_register();
        comma();
        rs = parse_register_or_constant();
        break;
    case I_COMPARE:
        rd = parse_register();
        comma();
        rs = parse_register_or_constant();
        if (form != FORM_R) {          /* the left side is rd in form R and rs in the forms with a constant */
            rs = rd;
            rd = 0;
        }
        break;
    case I_UNARY:
        rd = parse_register();
        rs = rd;
        if (accept(',')) {
            rs = parse_register();
        }
        break;
    case I_SET:
    case I_STACK:
        rd = parse_register();
        break;
    case I_TEST:
        rd = parse_register();
        rs = rd;
        break;
    case I_JUMP:
        if (accept('[')) {
            rd = parse_register();
            close_bracket();
        } else if (AT_REGISTER) {
            fail("To jump to the address in a register write %s [%s]; for a symbol with this name write %s @%s.",
                 now->text, token_name->text, now->text, token_name->text);
        } else {
            parse_constant();
        }
        break;
    case I_THREE_WAY: {
        struct value less;
        parse_constant();
        less = constant;
        comma();
        parse_expression(&constant);
        if (token != T_END) {
            break;
        }
        need_block();
        note_spot();
        make_room(3);
        first = here();
        add_fix(K_BRANCH, first, &less);
        add_fix(K_BRANCH2, first, &constant);
        *out = 6561 - 8 * 81;
        out += 3;
        if (forced == FORM_I) {
            fail("%s has no form I here.", now->text);
        }
        return;
    }
    case I_LOOP:
        rd = parse_register();
        comma();
        parse_constant();
        break;
    case I_LOAD:
    case I_SWAP:
    case I_LOAD_FIXED:
    case I_LOAD_UP:
    case I_LOAD_DOWN:
        rd = parse_register();
        comma();
        choose_access(parse_memory());
        break;
    case I_STORE:
    case I_STORE_FIXED:
    case I_STORE_UP:
    case I_STORE_DOWN:
        choose_access(parse_memory());
        comma();
        rd = parse_register();
        break;
    case I_IN:
        rd = parse_register();
        comma();
        parse_port();
        break;
    case I_OUT:
        parse_port();
        comma();
        rd = parse_register();
        break;
    case I_TRAP:
        parse_constant();
        break;
    case I_READ_SPECIAL:
        rd = parse_register();
        comma();
        rs = parse_special();
        break;
    case I_WRITE_SPECIAL:
        rs = parse_special();
        comma();
        rd = parse_register();
        break;
    }
    if (token != T_END) {
        fail("%s: found %s after the last operand. Write %s.", now->text, token_text(), usage());
    }
    need_block();
    note_spot();
    if (out + 3 > out_end) {
        make_room(3);
    }
    if (form == FORM_R) {
        if (forced != FORM_R) {
            fail("The suffix .%c is for instructions with a constant.", forced == FORM_L ? 'L' : 'I');
        }
        *out++ = -6561 + op * 81 + rd * 9 + rs;
        return;
    }
    if (forced == FORM_I && (form == FORM_L || now->forms == 2) || forced == FORM_L && now->forms == 1) {
        fail("%s has no form %c here.", now->text, forced == FORM_L ? 'L' : 'I');
    }
    if (now->shape == I_JUMP || now->shape == I_LOOP) {
        write_jump(forced);
        return;
    }
    if (constant.kind == V_NUMBER) {
        if (forced != FORM_R) {
            form = forced;
        } else if (now->forms == 3 && form == FORM_I && (constant.number > TRYTE_MAX || constant.number < -TRYTE_MAX)) {
            form = FORM_L;
        }
        if (form == FORM_L) {
            *out = 6561 + op * 81 + rd * 9 + rs;
            *(int *)(out + 1) = constant.number;
            out += 3;
            return;
        }
        if (constant.number > TRYTE_MAX || constant.number < -TRYTE_MAX) {
            fail("%d does not fit: %s takes 9 trits here, -%d to %d.", constant.number, now->text, TRYTE_MAX, TRYTE_MAX);
        }
        check_short(op, constant.number);
        *out = op * 81 + rd * 9 + rs;
        out[1] = constant.number;
        out += 2;
        return;
    }
    /* A symbol or a longer expression. An address needs a word, so form L is right unless only I exists. */
    if (forced == FORM_I || forced == FORM_R && form == FORM_I && now->forms == 1) {
        add_fix(K_IMMEDIATE, here(), &constant);
        *out = op * 81 + rd * 9 + rs;
        out += 2;
        return;
    }
    add_fix(K_WORD, here() + 1, &constant);
    *out = 6561 + op * 81 + rd * 9 + rs;
    out += 3;
}

/* What the small constant of a form I instruction has to respect. Also used when it is known only after the layout. */
void check_short(int number, int value)
{
    if (number == 3 && (value < 1 || value > 40)) {
        fail("INT takes a vector from 1 to 40, not %d.", value);
    }
    if (number >= 18 && number <= 20 && (value < -13 || value > 13)) {
        warn_at(at_file, at_line, "%s only looks at the low three trits of the count, so %d means %d.",
                number == 18 ? "SHL" : number == 19 ? "SHR" : "ROL", value, value @ 0t111);
    }
}
