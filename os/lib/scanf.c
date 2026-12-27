/* scanf.c - sscanf: takes values out of a string. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include "internal.h"

/* Reads a number of at most width characters. Returns how many were used, 0 when there is no number. */
static int scan_number(const char *s, int width, int base, int *value)
{
    char copy[36];
    char *end;
    if (width <= 0 || width > 35) {
        width = 35;
    }
    strlcpy(copy, s, width + 1);
    *value = strtol(copy, &end, base);
    return end - copy;
}

static int scan_float(const char *s, int width, int *value)
{
    char copy[60];
    char *end;
    if (width <= 0 || width > 59) {
        width = 59;
    }
    strlcpy(copy, s, width + 1);
    *value = __fread(copy, &end);
    return end - copy;
}

int sscanf(const char *s, const char *format, ...)
{
    const char *start = s;
    int found = 0;
    va_list args;
    va_start(args, format);
    while (*format) {
        int width = 0;
        int skip = 0;
        int c = *format++;
        if (isspace(c)) {
            while (isspace(*s)) {
                s++;
            }
            continue;
        }
        if (c != '%') {
            if (*s != c) {
                break;
            }
            s++;
            continue;
        }
        if (*format == '*') {
            skip = 1;
            format++;
        }
        while (isdigit(*format)) {
            width = width * 10 + *format++ - '0';
        }
        while (*format == 'l' || *format == 'h') {
            format++;                  /* there is one size of int and one of float */
        }
        c = *format++;
        if (c == 0) {
            break;
        }
        if (c == 'n') {
            *va_arg(args, int *) = s - start;
            continue;
        }
        if (c == 'c') {
            char *to = skip ? NULL : va_arg(args, char *);
            if (width == 0) {
                width = 1;
            }
            while (width > 0 && *s) {
                if (to) {
                    *to++ = *s;
                }
                s++;
                width--;
            }
            if (width > 0) {
                break;
            }
            found += !skip;
            continue;
        }
        while (isspace(*s)) {
            s++;
        }
        if (c == '%') {
            if (*s != '%') {
                break;
            }
            s++;
        } else if (c == 's') {
            char *to = skip ? NULL : va_arg(args, char *);
            if (*s == 0) {
                break;
            }
            while (*s && !isspace(*s)) {
                if (to) {
                    *to++ = *s;
                }
                s++;
                if (--width == 0) {
                    break;
                }
            }
            if (to) {
                *to = 0;
            }
            found += !skip;
        } else {
            int base = c == 'x' ? 16 : c == 't' ? 3 : c == 'z' ? 27 : c == 'o' ? 8 : 0;
            int value;
            int used = strchr("feg", c) ? scan_float(s, width, &value) : scan_number(s, width, base, &value);
            if (used == 0) {
                break;
            }
            s += used;
            if (!skip) {
                *va_arg(args, int *) = value;
                found++;
            }
        }
    }
    va_end(args);
    return found || *s ? found : EOF;
}
