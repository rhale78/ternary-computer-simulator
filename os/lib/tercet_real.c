/* tercet_real.c - real numbers of Tercet. A value is the word of a float, so the functions behind the operators of Tern C
   take it as it is. */
#include <tercet.h>
#include <string.h>
#include <math.h>
#include "internal.h"

int __fpass(int value);                    /* fltshow.c: brings __show_float into the program */

static float real_of(int word)
{
    return *(float *)&word;
}

int t_real_sign(int a)
{
    return __fcmp(a, 0);
}

int t_real_abs(int a)
{
    return __fcmp(a, 0) < 0 ? __fneg(a) : a;
}

int t_real_div(int a, int b, int line)
{
    if (b == 0) {
        t_failc("division by zero", line);
    }
    return __fdiv(a, b);
}

int t_real_power(int base, int exponent, int line)
{
    int result = __ffrom(1);
    int n = exponent < 0 ? -exponent : exponent;
    while (n) {
        if (n % 2) {
            result = __fmul(result, base);
        }
        base = __fmul(base, base);
        n /= 2;
    }
    return exponent < 0 ? t_real_div(__ffrom(1), result, line) : result;
}

int t_real_pow(int base, int exponent, int line)
{
    float result = pow(real_of(base), real_of(exponent));
    return *(int *)&result;
}

/* The part in front of the point. */
int t_int_of_real(int a, int line)
{
    if (__fcmp(t_real_abs(a), __ffrom(193710244)) > 0) {
        t_failc("this number is too large for an int", line);
    }
    return __fint(a);
}

/* --- to text and back --- */

static int put(int value, int kind, int places)
{
    char digits[60];
    __fpass(0);
    if (value << 4 < 0) {
        t_putc('-');
    }
    return t_puts(digits, (*__show_float)(value, digits, kind, places));
}

int t_put_real(int value)
{
    return put(value, 'g', 6);
}

int t_put_places(int value, int places)
{
    return put(value, 'f', places);
}

static int show(int value, struct t_type *unused)
{
    return t_put_real(value);
}

int t_compare_real(int a, int b, struct t_type *unused)
{
    return __fcmp(a, b);
}

struct t_type t_real_type = { show, t_compare_real };

static int read(int text, int *value)
{
    struct t_text *t = (struct t_text *)t_trim(text);
    char *end;
    *value = __fread(t->at, &end);
    return t->length > 0 && end == t->at + t->length;
}

int t_real_of(int text, int line)
{
    int value;
    if (!read(text, &value)) {
        int mark = t_open(line);
        t_put_quoted(text);
        t_puts(" is not a number", 16);
        t_fail(t_close(mark), line);
    }
    return value;
}

int t_maybe_real(int text)
{
    int value;
    return read(text, &value) ? value : T_NOTHING_WORD;
}

int t_real_sum(int list, int line)
{
    struct t_list *l = (struct t_list *)list;
    int sum = 0;
    for (int i = 0; i < l->count; i++) {
        sum = __fadd(sum, l->at[i]);
    }
    return sum;
}
