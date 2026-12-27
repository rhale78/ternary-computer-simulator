/* tercet_num.c - whole numbers, truths and trits of Tercet, and the types with one word. */
#include <tercet.h>
#include <stdlib.h>
#include <sys.h>

int t_put_truth(int value)
{
    return value == 0 ? t_puts("maybe", 5) : value > 0 ? t_puts("yes", 3) : t_puts("no", 2);
}

int t_compare_word(int a, int b, struct t_type *unused)
{
    return a <=> b;
}

/* In a list a text has its quotes. */
int t_put_quoted(int text)
{
    t_putc('"');
    t_put(text);
    return t_putc('"');
}

/* The functions that print do not need the type that they are given. */
typedef int (*show)(int value, struct t_type *type);
struct t_type t_int_type = { (show)t_put_int, t_compare_word };
struct t_type t_truth_type = { (show)t_put_truth, t_compare_word };
struct t_type t_text_type = { (show)t_put_quoted, t_compare_text };

/* 7 // 2 is 3 and 7 % 2 is 1, as DIV and MOD of the processor do it. */
int t_div(int a, int b, int line)
{
    if (b == 0) {
        t_failc("division by zero", line);
    }
    return a / b;
}

int t_mod(int a, int b, int line)
{
    if (b == 0) {
        t_failc("division by zero", line);
    }
    return a % b;
}

int t_power(int base, int exponent, int line)
{
    int result = 1;
    if (exponent < 0) {
        t_failc("a whole number to a negative power is not whole; write real(x) ** n", line);
    }
    while (exponent) {
        if (exponent % 2) {
            result *= base;
        }
        base *= base;
        exponent /= 2;
    }
    return result;
}

/* Does it fit between -most and most? For tryte(x), trit(x), and the fields of packed records. */
int t_fit(int value, int most, int line)
{
    if (value > most || value < -most) {
        t_failn(most == 1 ? "%d does not fit into a trit" : most == 9841 ? "%d does not fit into a tryte" : "%d does not fit into -%d to %d",
                value, most, line);
    }
    return value;
}

/* Reads a whole number. 1 when the text is one. */
static int whole(int text, int *value)
{
    struct t_text *t = (struct t_text *)t_trim(text);
    char *p = t->at;
    int sign = 1;
    int n = 0;
    if (*p == '-' || *p == '+') {
        sign = *p++ == '-' ? -1 : 1;
    }
    if (*p < '0' || *p > '9') {
        return 0;
    }
    if (*p == '0' && p[1] && (p[1] < '0' || p[1] > '9')) {
        char *end;
        n = strtol(t->at, &end, 0);
        *value = n;
        return end == t->at + t->length;
    }
    while (*p >= '0' && *p <= '9') {
        int digit = *p++ - '0';
        if (n > (193710244 - digit) / 10) {
            return 0;
        }
        n = 10 * n + digit;
    }
    *value = sign * n;
    return *p == 0;
}

int t_int_of(int text, int line)
{
    int value;
    if (!whole(text, &value)) {
        int mark = t_open(line);
        t_put_quoted(text);
        t_puts(" is not a whole number", 22);
        t_fail(t_close(mark), line);
    }
    return value;
}

/* The same, with nothing instead of a failure. */
int t_maybe_int(int text)
{
    int value;
    return whole(text, &value) ? t_box(value) : 0;
}

static int state;

int t_random(int from, int to, int line)
{
    if (to < from) {
        t_failn("random(%d, %d) has nothing to choose from", from, to, line);
    }
    if (state == 0) {
        state = 1;
        srand(__syscall(SYS_RANDOM, 0, 0, 0, 0));
    }
    return from + rand() % (to - from + 1);
}

int t_abs(int a)
{
    return a < 0 ? -a : a;
}

int t_min(int a, int b)
{
    return a < b ? a : b;
}

int t_max(int a, int b)
{
    return a > b ? a : b;
}

/* --- trits --- */

/* All 18, the lowest first. */
int t_trits(int value)
{
    int list = t_list_new(18, 0, 0);
    int *at = ((struct t_list *)list)->at;
    for (int i = 0; i < 18; i++) {
        at[i] = __trit(value, i);
    }
    return list;
}

int t_trit(int value, int place, int line)
{
    if (place < 0 || place > 17) {
        t_failn("a number has the trits 0 to 17, and not %d", place, 0, line);
    }
    return __trit(value, place);
}

/* value with another trit in this place. */
int t_put_trit(int value, int place, int one, int line)
{
    return value + ((one - t_trit(value, place, line)) << place);
}

/* The step of a loop. */
int t_step(int by, int line)
{
    if (by == 0) {
        t_failc("'by 0' never comes to an end", line);
    }
    return by;
}

/* A loop up to end goes on from x as long as x < this (x > this when by is negative). x + by <= end would be wrong near
   the largest int, where x + by starts again at the other end. */
int t_last(int end, int by)
{
    if (by > 0) {
        return end < -193710244 + by ? -193710244 : end - by + 1;
    }
    return end > 193710244 + by ? 193710244 : end - by - 1;
}

int t_within(int value, int from, int to)
{
    return value >= from && value <= to;
}
