/* TERNARY - numbers in balanced ternary, to look at and to work with.   TERNARY [number [number]] */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <conio.h>
#include <expr.h>
#include <tools.h>

#define BACK   ATTR(GREY, BLACK)
#define TITLE  ATTR(BLACK, CYAN)
#define BRIGHT ATTR(WHITE, BLACK)
#define ALARM  ATTR(WHITE, RED)
#define CARRY  ATTR(YELLOW, BLACK)

enum { NUMBER, ADDING, MULTIPLYING, LOGIC };

static int page;
static int a, b;
static int chosen;                         /* the trit that the keys change */
static int step;                           /* how many trits are done */
static char note[81];

static int power(int n)
{
    int p = 1;
    while (n--) {
        p *= 3;
    }
    return p;
}

/* --- trits on the screen: place i always stands in the same column, on every page --- */

static int column(int i)
{
    return 70 - 3 * i;
}

static int color(int t)
{
    return t ?? ATTR(PINK, BLACK) : ATTR(GREY, BLACK) : ATTR(LIGHTGREEN, BLACK);
}

static int letter(int t)
{
    return t ?? 'T' : '0' : '1';
}

/* The trits from place `from` up to, but not including, `to`. */
static void trits(int row, const char *name, int value, int from, int to)
{
    con_text(2, row, name, BACK);
    for (int i = from; i < to; i++) {
        int t = __trit(value, i);
        con_put(column(i), row, letter(t), color(t));
    }
}

static void line(int row, int from, int to)
{
    for (int x = column(to - 1) - 1; x <= column(from) + 1; x++) {
        con_put(x, row, '─', BACK);
    }
}

/* --- one number --- */

/* "81 - 27 - 9 - 3" */
static void as_sum(int value, char *to)
{
    char *p = to;
    for (int i = 17; i >= 0; i--) {
        int t = __trit(value, i);
        if (t) {
            p += sprintf(p, p == to ? t < 0 ? "-%d" : "%d" : t < 0 ? " - %d" : " + %d", power(i));
        }
    }
    if (p == to) {
        strcpy(to, "0");
    }
}

/* All weights whose trit is t, the heaviest first. Returns their sum. */
static int weights(int value, int t, char *to)
{
    char *p = to;
    int sum = 0;
    *p = 0;
    for (int i = 17; i >= 0; i--) {
        if (__trit(value, i) == t) {
            p += sprintf(p, " %d", power(i));
            sum += power(i);
        }
    }
    return sum;
}

/* The stone lies left, with the weights that are taken away. On the right are those that count. A negative number is a stone
   that lies on the right. */
static void scale(int row)
{
    char left[243];
    char right[243];
    char text[486];
    int heavy = a < 0 ? -a : a;
    weights(a, -1, left);
    weights(a, 1, right);
    con_text(12, row, "┌───────────────────────┬───────────────────────┐", BACK);
    con_text(12, row + 1, "│                       │                       │", BACK);
    con_text(36, row + 2, "│", BACK);
    con_text(2, row + 3, "└──────────────────┘              │              └──────────────────┘", BACK);
    con_text(27, row + 4, "═════════╧═════════", BACK);
    snprintf(text, sizeof(text), "[%d]%s", heavy, left);
    con_field(3, row + 2, 32, a > 0 ? text : left, BRIGHT);              /* very many stick out to the right */
    snprintf(text, sizeof(text), "[%d]%s", heavy, right);
    con_field(52, row + 2, con.cols - 52, a < 0 ? text : right, BRIGHT);
}

/* "81 = 42 + 27 + 9 + 3": what lies on both sides */
static void balance(int row)
{
    char text[486];
    char some[243];
    char *p = text;
    int heavy = a < 0 ? -a : a;
    int with = a < 0 ? 1 : -1;             /* the weights that lie beside the stone */
    p += sprintf(p, "%d = %d", weights(a, -with, some), heavy);
    weights(a, with, some);
    for (char *s = some; *s; s++) {
        if (*s == ' ') {
            p += sprintf(p, " + ");
        } else {
            *p++ = *s;
        }
    }
    *p = 0;
    con_field(2, row, con.cols - 2, text, BRIGHT);
}

static void draw_number(void)
{
    char text[243];
    int high = a >> 9;
    int low = a - high * 19683;
    con_printf(2, 2, BRIGHT, "%d", a);
    con_text(16, 2, "= another one   arrows choose a trit   T 0 1 set it   - turns", BACK);
    con_text(2, 4, "place", BACK);
    con_text(2, 5, "worth", BACK);
    for (int i = 0; i < 18; i++) {
        con_printf(column(i) - (i > 9), 4, BACK, "%d", i);
        if (i < 4) {
            con_printf(column(i) - (i > 2), 5, BACK, "%d", power(i));
        }
    }
    con_text(column(4) - 4, 5, "  ...", BACK);
    trits(6, "trits", a, 0, 18);
    con_put(column(chosen), 7, '▲', CARRY);
    con_printf(column(chosen) > 50 ? 20 : 2, 7, CARRY, "3^%d = %d", chosen, power(chosen));
    con_text(2, 8, "base 27", BACK);
    for (int i = 0; i < 6; i++) {
        int digit = __trit(a, 3 * i) + 3 * __trit(a, 3 * i + 1) + 9 * __trit(a, 3 * i + 2);
        con_printf(column(3 * i + 1), 8, BRIGHT, "%01z", digit);
    }
    con_printf(2, 10, BACK, "trytes   high %d, low %d        %d * 19683 + %d", high, low, high, low);
    con_printf(2, 11, BACK, "written  0t%t   0z%z", a, a);
    if (a > 32 && a < 9841 && isprint(a)) {
        con_printf(2, 12, BACK, "letter   %c", a);
    }
    as_sum(a, text);
    con_text(2, 13, "sum      ", BACK);
    con_field(11, 13, con.cols - 11, text, BRIGHT);
    if (strlen(text) > con.cols - 11) {
        con_text(11, 14, text + con.cols - 11, BRIGHT);
    }
    scale(15);
    con_text(2, 20, "On scales, T is a weight beside the stone, and 1 a weight on the other side:", BACK);
    balance(21);
}

/* --- adding --- */

static int carry_into(int place)
{
    int carry = 0;
    for (int i = 0; i < place; i++) {
        int all = __trit(a, i) + __trit(b, i) + carry;
        carry = all > 1 ? 1 : all < -1 ? -1 : 0;
    }
    return carry;
}

/* "1 - 1 + 0 = 0" */
static char *three(char *p, int x, int y, int z)
{
    p += sprintf(p, "%d %c %d ", x, y < 0 ? '-' : '+', abs(y));
    p += sprintf(p, "%c %d = %d", z < 0 ? '-' : '+', abs(z), x + y + z);
    return p;
}

static void draw_adding(void)
{
    char text[162];
    int sum = a + b;
    con_printf(2, 2, BRIGHT, "a = %d     b = %d", a, b);
    con_text(2, 5, "carry", BACK);
    trits(7, "a", a, 0, 18);
    trits(8, "b", b, 0, 18);
    line(9, 0, 18);
    trits(10, "sum", sum, 0, step);
    for (int i = 1; i <= step; i++) {      /* the carry stands above the place that it goes to */
        int t = carry_into(i);
        con_put(i < 18 ? column(i) : column(17) - 3, 5, letter(t), t ? CARRY : BACK);
    }
    if (step == 0) {
        con_text(2, 13, "Arrow right adds the trits of the lowest place, and so on to the left.", BACK);
        return;
    }
    con_put(column(step - 1), 11, '▲', CARRY);
    three(text, __trit(a, step - 1), __trit(b, step - 1), carry_into(step - 1));
    con_printf(2, 13, BACK, "Place %d, worth %d:   a + b + carry", step - 1, power(step - 1));
    con_text(2, 14, text, BRIGHT);
    con_printf(2, 15, BACK, "%d is %d * 3 %c %d: write %c, carry %c", __trit(a, step - 1) + __trit(b, step - 1) + carry_into(step - 1),
               carry_into(step), __trit(sum, step - 1) < 0 ? '-' : '+', abs(__trit(sum, step - 1)),
               letter(__trit(sum, step - 1)), letter(carry_into(step)));
    con_text(2, 17, "Three trits add up to 3 at most, and 3 is 10: one trit holds the carry.", BACK);
    if (step == 18) {
        if (carry_into(18)) {              /* more than a word: two halves of nine digits */
            int high = a / 1000 + b / 1000;
            int low = a % 1000 + b % 1000;
            high += low / 1000;
            low %= 1000;
            con_printf(2, 19, CARRY, "The sum %d%03d needs 19 trits. The processor keeps 18 and the carry: %d", high, abs(low), sum);
        } else {
            con_printf(2, 19, BRIGHT, "The sum is %d", sum);
        }
    }
}

/* --- multiplying --- */

static void draw_multiplying(void)
{
    int sum = 0;
    con_printf(2, 2, BRIGHT, "a = %d     b = %d", a, b);
    if (a / 9842 || b / 9842) {
        con_printf(2, 4, ALARM, " %d needs more than 9 trits. This page takes -9841 to 9841. ", a / 9842 ? a : b);
        return;
    }
    trits(4, "a", a, 0, 9);
    trits(5, "b", b, 0, 9);
    line(6, 0, 18);
    for (int i = 0; i < step && i < 9; i++) {
        int t = __trit(b, i);
        trits(7 + i, "", a * t * power(i), i, i + 9);
        con_put(2, 7 + i, letter(t), color(t));
        con_text(3, 7 + i, t ?? ": a turned" : ": nothing" : ": a itself", BACK);
        sum += a * t * power(i);
    }
    if (step == 0) {
        con_text(2, 18, "Arrow right takes the lowest trit of b, and so on. No table to learn:", BACK);
        con_text(2, 19, "times 1 is a itself, times 0 nothing, times T is a with every trit turned.", BACK);
        return;
    }
    con_put(column(step - 1) + 1, 5, '◄', CARRY);
    line(16, 0, 18);
    trits(17, "sum", sum, 0, 18);
    con_printf(2, 19, BACK, "Place %d of b is %c", step - 1, letter(__trit(b, step - 1)));
    con_text(19, 19, __trit(b, step - 1) ?? ": a turned around, moved to the left by as many places" : ": nothing to add"
                                          : ": a itself, moved to the left by as many places", BACK);
    if (step >= 9) {
        con_printf(2, 21, BRIGHT, "%d * %d = %d", a, b, a * b);
    }
}

/* --- logic. The tables are not written down here: the processor fills them in. --- */

#define OPERATIONS 5
static char *names[OPERATIONS] = { "AND", "OR", "XOR", "MSK", "CNS" };
static char *written[OPERATIONS] = { "a & b", "a | b", "a ^ b", "a @ b", "__cons" };
static char *meaning[OPERATIONS] = { "the smaller", "the larger", "sum, no carry", "product", "both agree" };

static int operate(int what, int x, int y)
{
    switch (what) {
    case 0:  return x & y;
    case 1:  return x | y;
    case 2:  return x ^ y;
    case 3:  return x @ y;
    default: return __cons(x, y);
    }
}

static void draw_logic(void)
{
    for (int i = 0; i < OPERATIONS; i++) {
        int x = 2 + 15 * i;
        con_text(x, 2, names[i], BRIGHT);
        con_text(x + 5, 2, written[i], BACK);
        con_text(x, 3, meaning[i], BACK);
        con_text(x, 4, "  │ T 0 1", BACK);
        for (int p = -1; p <= 1; p++) {
            con_put(x, 6 + p, letter(p), color(p));
            con_put(x + 2, 6 + p, '│', BACK);
            for (int q = -1; q <= 1; q++) {
                int t = operate(i, p, q);
                con_put(x + 6 + 2 * q, 6 + p, letter(t), color(t));
            }
        }
    }
    con_text(2, 8, "a stands on the left, b above. Every trit is worked out by itself:", BACK);
    trits(10, "a", a, 0, 18);
    trits(11, "b", b, 0, 18);
    line(12, 0, 18);
    for (int i = 0; i < OPERATIONS; i++) {
        char text[27];
        sprintf(text, "a %s b", names[i]);
        trits(13 + i, text, operate(i, a, b), 0, 18);
    }
    trits(19, "NEG a", -a, 0, 18);
    trits(20, "NTI a", __nti(a), 0, 18);
    trits(21, "PTI a", __pti(a), 0, 18);
    con_text(2, 22, "NEG turns T and 1 around. NTI: is it T? PTI: is it not 1? 1 yes, T no.", BACK);
}

/* --- keys --- */

static void draw(void)
{
    static char *titles[] = { "a number", "adding", "multiplying", "logic" };
    char text[81];
    con_fill(0, 0, con.cols, con.rows, ' ', BACK);
    sprintf(text, " TERNARY  %s", titles[page]);
    con_field(0, 0, con.cols, text, TITLE);
    switch (page) {
    case NUMBER:      draw_number(); break;
    case ADDING:      draw_adding(); break;
    case MULTIPLYING: draw_multiplying(); break;
    default:          draw_logic();
    }
    if (note[0]) {
        con_field(0, con.rows - 2, con.cols, note, ALARM);
        note[0] = 0;
    }
    con_field(0, con.rows - 1, con.cols, " F1 Help  F2 Number  F3 Add  F4 Multiply  F5 Logic  A B change  Esc Leave", TITLE);
    con_cursor(0, 0, CURSOR_HIDDEN);
}

/* Reads an expression as CALC does. */
static int work_out(const char *text, int *value)
{
    char *error = NULL;
    int result = expression(&text, &error, NULL);
    while (*text == ' ') {
        text++;
    }
    if (error || *text) {
        snprintf(note, sizeof(note), " %s: %.40s", error ? error : "This is no number", text);
        return 0;
    }
    *value = result;
    return 1;
}

static void ask(const char *name, int *value)
{
    char text[81];
    text[0] = 0;
    for (;;) {
        int at;
        con_field(0, 2, con.cols, "", BRIGHT);
        at = con_text(2, 2, name, BRIGHT);
        if (!con_ask(at, 2, con.cols - at - 1, text, sizeof(text), BRIGHT) || text[0] == 0) {
            return;
        }
        if (work_out(text, value)) {
            step = 0;
            return;
        }
        con_field(0, con.rows - 2, con.cols, note, ALARM);
        note[0] = 0;
    }
}

static void set_trit(int t)
{
    a += (t - __trit(a, chosen)) * power(chosen);
}

/* Returns 0 at the end. */
static int act(int key)
{
    int code = KEY_CODE(key);
    int steps = page == MULTIPLYING ? 9 : 18;
    switch (code) {
    case KEY_ESC: return 0;
    case KEY_F1: tool_helpwindow("TERNARY"); return 1;
    case KEY_F1 + 1:
    case KEY_F1 + 2:
    case KEY_F1 + 3:
    case KEY_F1 + 4: page = code - KEY_F1 - 1; step = 0; return 1;
    case KEY_TAB: page = (page + 1) % 4; step = 0; return 1;
    }
    switch (toupper(KEY_CHAR(key))) {
    case 'A':
    case '=': ask("a = ", &a); return 1;
    case 'B': ask("b = ", &b); return 1;
    }
    if (page == NUMBER) {
        switch (code) {
        case KEY_LEFT:  chosen += chosen < 17; return 1;
        case KEY_RIGHT: chosen -= chosen > 0; return 1;
        case KEY_UP:    a++; return 1;
        case KEY_DOWN:  a--; return 1;
        }
        switch (toupper(KEY_CHAR(key))) {
        case 'T': set_trit(-1); break;
        case '0': set_trit(0); break;
        case '1': set_trit(1); break;
        case '-': a = -a; break;
        }
        return 1;
    }
    switch (code) {
    case KEY_SPACE:
    case KEY_RIGHT: step += step < steps; break;
    case KEY_LEFT:  step -= step > 0; break;
    case KEY_HOME:  step = 0; break;
    case KEY_END:   step = steps; break;
    }
    return 1;
}

int main(int argc, char **argv)
{
    if (help_wanted(argc, argv, "TERNARY")) {
        return 0;
    }
    if (argc > 3) {
        fprintf(stderr, "TERNARY takes two numbers at most. Try HELP TERNARY\n");
        return 2;
    }
    a = 42;
    b = -17;
    if (argc > 1 && !work_out(argv[1], &a) || argc > 2 && !work_out(argv[2], &b)) {
        fprintf(stderr, "TERNARY:%s\n", note);
        return 2;
    }
    if (!isatty(0) || !isatty(1)) {
        fprintf(stderr, "TERNARY needs a screen and a keyboard. CALC shows a number as text\n");
        return 2;
    }
    con_open();
    do {
        dos_coninfo(&con);
        draw();
    } while (act(con_key()));
    con_close();
    return 0;
}
