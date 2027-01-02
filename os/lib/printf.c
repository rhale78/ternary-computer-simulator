/* printf.c - formatted output. One function does the work; files and strings only differ in where it ends up. */
#include <stdio.h>
#include <string.h>
#include <limits.h>
#include "internal.h"

void __put(FILE *f, const char *from, int count);
void __settle(FILE *f);
int __print_plain(FILE *f, const char **format, va_list *args);          /* plain.asm */

/* One conversion such as %-8.3d, taken apart. */
struct format {
    int left;                              /* '-' : pad on the right */
    int zero;                              /* '0' : pad with zeros */
    int sign;                              /* '+' or ' ' : what to show in front of positive numbers */
    int width;
    int precision;                         /* -1 when absent */
};

/* Room for so many characters in the buffer, all in one piece, or NULL: then they go by __put, one part after the other. */
static char *room(FILE *f, int count)
{
    char *place = f->buffer + f->pos;
    if (f->handle >= 0 && !f->writing || f->size - f->pos <= count) {
        return NULL;
    }
    f->pos += count;
    return place;
}

static void pad(FILE *f, int c, int count)
{
    char block[9];
    if (count <= 0) {
        return;
    }
    memset(block, c, 9);
    while (count > 9) {
        __put(f, block, 9);
        count -= 9;
    }
    __put(f, block, count);
}

/* prefix (a sign), then zeros, then the text, padded to the width. Returns the length. */
static int field(FILE *f, struct format *how, const char *prefix, int zeros, const char *text, int length)
{
    int front = strlen(prefix);
    int total = front + zeros + length;
    int spaces = how->width > total ? how->width - total : 0;
    char *to = room(f, total + spaces);
    if (to) {
        if (!how->left) {
            for (int i = spaces; i > 0; i--) {
                *to++ = ' ';
            }
        }
        if (front) {
            *to++ = *prefix;               /* never more than a sign */
        }
        while (zeros-- > 0) {
            *to++ = '0';
        }
        memcpy(to, text, length);
        if (how->left) {
            to += length;
            for (int i = spaces; i > 0; i--) {
                *to++ = ' ';
            }
        }
        return total + spaces;
    }
    if (!how->left) {
        pad(f, ' ', spaces);
    }
    __put(f, prefix, front);
    pad(f, '0', zeros);
    __put(f, text, length);
    if (how->left) {
        pad(f, ' ', spaces);
    }
    return total + spaces;
}

static int number(FILE *f, struct format *how, int value, int base, int capitals)
{
    char digits[28];                       /* the longest number: 28 digits in base 2 */
    char *end = digits + 28;
    char *start = __digits(end, value, base, capitals);
    char *prefix = "";
    int length = end - start;
    int zeros;
    if (value == 0 && how->precision == 0) {
        length = 0;                        /* standard C: %.0d shows nothing for 0 */
    }
    zeros = how->precision > length ? how->precision - length : 0;
    /* Balanced digits carry their own sign. */
    if (base != 3 && base != 27) {
        prefix = value < 0 ? "-" : how->sign == '+' ? "+" : how->sign == ' ' ? " " : "";
    }
    if (how->zero && !how->left && how->precision < 0) {
        zeros = how->width - length - strlen(prefix);
        if (zeros < 0) {
            zeros = 0;
        }
    }
    return field(f, how, prefix, zeros, start, length);
}

static int text(FILE *f, struct format *how, const char *s)
{
    int length = 0;
    if (s == NULL) {
        s = "(null)";
    }
    if (how->precision < 0) {
        length = strlen(s);
    } else {
        while (length < how->precision && s[length]) {
            length++;
        }
    }
    return field(f, how, "", 0, s, length);
}

/* The base that belongs to a conversion letter, or 0. */
static int base_of(int c)
{
    switch (c) {
    case 'd': case 'i': case 'u': case 'p': return 10;
    case 'x': case 'X': return 16;
    case 't': return 3;
    case 'z': return 27;
    case 'o': return 8;
    case 'b': return 2;
    }
    return 0;
}

int (*__show_float)(int value, char *to, int kind, int precision);

static int real(FILE *f, struct format *how, int value, int kind)
{
    char digits[120];
    int length = __show_float(value, digits, kind, how->precision > 80 ? 80 : how->precision);
    char *prefix = value << 4 < 0 ? "-" : how->sign == '+' ? "+" : how->sign == ' ' ? " " : "";
    int zeros = how->zero && !how->left ? how->width - length - strlen(prefix) : 0;
    return field(f, how, prefix, zeros > 0 ? zeros : 0, digits, length);
}

static int format_all(FILE *f, const char *p, va_list args)
{
    int count = 0;
    for (;;) {
        struct format how;
        const char *start;
        int flag = 1;
        int base;
        /* 2027-01-01: text, %d %x %t %z %s %c with - or 0 and a width go the short way, in assembly. It stops in front of everything else. */
        count += __print_plain(f, &p, &args);
        start = p;
        while (*p && *p != '%') {
            p++;
        }
        if (p > start) {
            __put(f, start, p - start);
            count += p - start;
        }
        if (*p == 0) {
            return count;
        }
        start = p++;
        how.left = 0;
        how.zero = 0;
        how.sign = 0;
        how.width = 0;
        how.precision = -1;
        while (flag) {
            switch (*p) {
            case '-': how.left = 1; p++; break;
            case '0': how.zero = 1; p++; break;
            case '+': how.sign = '+'; p++; break;
            case ' ': if (!how.sign) { how.sign = ' '; } p++; break;
            default:  flag = 0;
            }
        }
        if (*p == '*') {
            how.width = va_arg(args, int);
            if (how.width < 0) {
                how.left = 1;
                how.width = -how.width;
            }
            p++;
        }
        while (*p >= '0' && *p <= '9') {
            how.width = how.width * 10 + *p++ - '0';
        }
        if (*p == '.') {
            p++;
            how.precision = 0;
            if (*p == '*') {
                how.precision = va_arg(args, int);
                p++;
            }
            while (*p >= '0' && *p <= '9') {
                how.precision = how.precision * 10 + *p++ - '0';
            }
        }
        while (*p == 'l' || *p == 'h') {
            p++;                           /* all integers have the same size */
        }
        base = base_of(*p);
        if (base) {
            count += number(f, &how, va_arg(args, int), base, *p == 'X');
        } else if (*p >= 'E' && strchr("fegFEG", *p) && __show_float) {
            count += real(f, &how, va_arg(args, int), *p);
        } else if (*p == 's') {
            count += text(f, &how, va_arg(args, char *));
        } else if (*p == 'c') {
            char one = va_arg(args, int);
            count += field(f, &how, "", 0, &one, 1);
        } else if (*p == '%') {
            __put(f, "%", 1);
            count++;
        } else {                           /* unknown: show it as it stands */
            if (*p == 0) {
                p--;
            }
            __put(f, start, p - start + 1);
            count += p - start + 1;
        }
        p++;
    }
}

int vfprintf(FILE *f, const char *format, va_list args)
{
    int count;
    if (__lock) {
        (*__lock)(&f->lost);
    }
    count = format_all(f, format, args);
    if (f->bylines) {                      /* -1 is not known yet */
        __settle(f);
    }
    if (__unlock) {
        (*__unlock)(&f->lost);
    }
    return f->error ? EOF : count;
}

int vsnprintf(char *to, int size, const char *format, va_list args)
{
    FILE f;
    int count;
    f.handle = -1;                         /* marks a string */
    f.buffer = to;
    f.size = size > 0 ? size - 1 : 0;
    f.pos = 0;
    f.writing = 0;
    f.lost = 0;
    count = format_all(&f, format, args);
    if (size > 0) {
        to[f.pos] = 0;
    }
    return count;
}

int vprintf(const char *format, va_list args)
{
    return vfprintf(stdout, format, args);
}

int vsprintf(char *to, const char *format, va_list args)
{
    return vsnprintf(to, INT_MAX, format, args);
}

int printf(const char *format, ...)
{
    int count;
    va_list args;
    va_start(args, format);
    count = vfprintf(stdout, format, args);
    va_end(args);
    return count;
}

int fprintf(FILE *f, const char *format, ...)
{
    int count;
    va_list args;
    va_start(args, format);
    count = vfprintf(f, format, args);
    va_end(args);
    return count;
}

int sprintf(char *to, const char *format, ...)
{
    int count;
    va_list args;
    va_start(args, format);
    count = vsnprintf(to, INT_MAX, format, args);
    va_end(args);
    return count;
}

int snprintf(char *to, int size, const char *format, ...)
{
    int count;
    va_list args;
    va_start(args, format);
    count = vsnprintf(to, size, format, args);
    va_end(args);
    return count;
}
