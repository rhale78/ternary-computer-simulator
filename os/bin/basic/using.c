/* using.c - PRINT USING "###.##": numbers and texts that fill fields of a fixed size.

       #  a digit      .  the point     ,  before the point: commas between thousands
       +  a sign, always                -  behind the field: a minus sign there
       ^^^^  with an exponent, ^^^^^ with one of three digits
       **  a digit, and stars instead of spaces    $$  a digit, and a $ before the number    **$  both
       !  the first character of a text    &  the whole text    \   \  as many characters as from \ to \
       _  the next character as it is                                                                    */
#include "basic.h"

/* The format stays on the stack below the values until the end of the statement. Its cell also holds how far it is used
   up, so that a FUNCTION among the values may have a PRINT USING of its own. */
static struct text *format;
static int at;                         /* place in it */

static void take_up(union cell *cell)
{
    format = cell->format.text;
    at = cell->format.at;
}

union cell *do_using(union cell *sp)
{
    sp->format.at = 0;
    return sp;
}

static int starts_field(const char *p)
{
    if (*p == '+') {
        p++;
    }
    return *p == '#' || (*p == '*' || *p == '$') && p[1] == *p || *p == '.' && p[1] == '#' || *p == '!' || *p == '&' || *p == '\\' && strchr(p + 1, '\\');
}

/* Prints what stands before the next field. Returns 0 at the end of the format. */
static int literal(void)
{
    const char *p = text_at(format);
    while (p[at] && !starts_field(p + at)) {
        if (p[at] == '_' && p[at + 1]) {
            at++;
        }
        out(p + at, 1);
        at++;
    }
    return p[at] != 0;
}

/* Goes to the next field; the format begins again when it is used up. */
static const char *next_field(void)
{
    if (!literal()) {
        at = 0;
        if (!literal()) {
            fail("There is no field such as ### in the text behind USING");
        }
    }
    return text_at(format) + at;
}

/* Writes sign, digits, commas and point right to left into a line and returns its start. */
static char *fixed(const struct real *r, char *end, int decimals, int commas, int *zero)
{
    char digits[13];
    int point = real_digits(r, digits);
    int digit;
    int count = 0;
    *end = 0;
    point = round_digits(digits, point + (decimals > 0 ? decimals : 0), point);
    *zero = strspn(digits, "0") == 12;
    for (digit = point + decimals - 1; digit >= point; digit--) {
        *--end = digit >= 0 && digit < 12 ? digits[digit] : '0';
    }
    if (decimals >= 0) {
        *--end = '.';
    }
    for (digit = point - 1; digit >= 0 || count == 0; digit--) {
        if (commas && count && count % 3 == 0) {
            *--end = ',';
        }
        *--end = digit >= 0 && digit < 12 ? digits[digit] : '0';
        count++;
    }
    return end;
}

union cell *do_using_real(union cell *sp)
{
    const char *start;
    const char *p;
    char line[120];                    /* 29 digits, 9 commas, 39 digits behind the point and signs fit before `end` */
    char *end = line + 100;
    char *text;
    int before = 0;                    /* places for digits before the point */
    int decimals = -1;                 /* and behind it; -1: no point */
    int commas = 0;
    int plus = 0;
    int behind = 0;
    int exponent = 0;                  /* its digits */
    int stars = 0;
    int dollar = 0;
    int width;
    int zero;
    int negative = sp->real.high < 0;
    take_up(&sp[-1]);
    start = next_field();
    p = start;
    if (*p == '!' || *p == '&' || *p == '\\') {
        fail("This field of USING is for a text, not for a number");
    }
    if (*p == '+') {
        plus = 1;
        p++;
    }
    if (*p == '*' && p[1] == '*') {
        stars = 1;
        before = 2;
        p += 2;
        if (*p == '$') {
            dollar = 1;
            p++;
        }
    } else if (*p == '$' && p[1] == '$') {
        dollar = 1;
        before = 1;
        p += 2;
    }
    while (*p == '#' || *p == ',' && before) {
        commas |= *p++ == ',';
        before++;
    }
    if (*p == '.') {
        p++;
        decimals = 0;
        while (*p == '#') {
            p++;
            decimals++;
        }
    }
    if (strncmp(p, "^^^^", 4) == 0) {
        exponent = p[4] == '^' ? 3 : 2;
        p += 2 + exponent;
    }
    if (*p == '-' || *p == '+' && !plus) {
        behind = *p++;
    }
    width = p - start;
    sp[-1].format.at = at + width;
    if (width > 40) {
        fail("A field of USING has at most 40 places");
    }
    if (!exponent && sp->real.exp > 60) {              /* such a number fits into no field */
        line[0] = '%';
        real_format(&sp->real, line + 1);
        outs(line);
        return sp - 1;
    }
    if (exponent) {
        struct real mantissa;
        struct real ten;
        char digits[13];
        int power = 0;
        mantissa = sp->real;
        if (mantissa.high) {
            power = real_digits(&mantissa, digits);
            power = round_digits(digits, 1 + (decimals > 0 ? decimals : 0), power) - 1;
            digits[12] = 0;
            real_parse(&mantissa, digits);
            real_parse(&ten, "1E11");
            real_div(&mantissa, &ten);
        }
        text = fixed(&mantissa, end, decimals, 0, &zero);
        sprintf(end, "E%c%0*d", power < 0 ? '-' : '+', exponent, abs(power));
    } else {
        text = fixed(&sp->real, end, decimals, commas, &zero);
        if (before == 0 && *text == '0') {
            text++;
        }
    }
    if (zero) {
        negative = 0;
    }
    if (dollar) {
        *--text = '$';
    }
    if (behind) {
        strcat(text, negative ? "-" : behind == '+' ? "+" : " ");
    } else if (negative || plus) {
        *--text = negative ? '-' : '+';
    }
    while (strlen(text) < width) {
        *--text = stars ? '*' : ' ';
    }
    if (strlen(text) > width) {        /* the number does not fit: say so instead of cutting it */
        *--text = '%';
    }
    outs(text);
    return sp - 1;
}

union cell *do_using_text(union cell *sp)
{
    const char *p;
    struct text *t = sp->text;
    int width;
    take_up(&sp[-1]);
    p = next_field();
    if (*p == '&') {
        at++;
        out(text_at(t), text_length(t));
    } else if (*p == '!') {
        at++;
        out(t ? t->at : " ", 1);
    } else if (*p == '\\') {
        width = strchr(p + 1, '\\') - p + 1;
        at += width;
        for (int i = 0; i < width; i++) {
            out(i < text_length(t) ? t->at + i : " ", 1);
        }
    } else {
        fail("This field of USING is for a number, not for a text");
    }
    sp[-1].format.at = at;
    text_drop(t);
    return sp - 1;
}

union cell *do_using_end(union cell *sp)
{
    take_up(sp);
    literal();
    text_drop(sp->text);
    return sp - 1;
}
