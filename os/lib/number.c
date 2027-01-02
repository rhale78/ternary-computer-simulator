/* number.c - numbers to text and back, in any base including the balanced ones. */
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <limits.h>
#include <sys.h>
#include "internal.h"

/* Base-27 digits from -13 to 13. O is left out because it looks like 0. */
const char __digits27[] = "MNPQRSTUVWXYZ0123456789ABCD";     /* not static: plain.asm uses it */
static const char binary_digits[] = "0123456789abcdefghijklmnopqrstuvwxyz";

char *__digits(char *end, int value, int base, int capitals)
{
    if (base == 27 || base == 3) {
        int trits = base == 27 ? 3 : 1;
        do {
            /* >> rounds to nearest, so what is left over is exactly the balanced lowest digit. */
            int rest = value >> trits;
            int digit = value - rest * base;
            *--end = base == 27 ? __digits27[digit + 13] : digit < 0 ? 'T' : '0' + digit;
            value = rest;
        } while (value);
        return end;
    }
    value = abs(value);
    if (base == 10) {
        /* By itself, because the compiler knows a constant: one division for both, and ten times the quotient is a shift and an addition. */
        do {
            *--end = '0' + value % 10;
            value /= 10;
        } while (value);
        return end;
    }
    do {
        char c = binary_digits[value % base];
        *--end = capitals ? toupper(c) : c;
        value /= base;
    } while (value);
    return end;
}

char *itoa(int value, char *text, int base)
{
    char digits[36];
    char *p = __digits(digits + 35, value, base, 0);
    digits[35] = 0;
    if (value < 0 && base != 3 && base != 27) {
        *--p = '-';
    }
    return strcpy(text, p);
}

/* The value of a digit, or 99 when c is not a digit of this base. */
int __digit_value(int c, int base)
{
    int value = 99;
    if (c == 0) {
        return 99;
    }
    if (base == 3) {
        return c == '1' || c == '+' ? 1 : c == '0' ? 0 : c == 'T' || c == 't' || c == '-' ? -1 : 99;
    }
    c = toupper(c);
    if (base == 27) {
        char *found = strchr(__digits27, c);
        return found ? found - __digits27 - 13 : 99;
    }
    if (isdigit(c)) {
        value = c - '0';
    } else if (c >= 'A' && c <= 'Z') {
        value = c - 'A' + 10;
    }
    return value < base ? value : 99;
}

/* 2027-01-01: strtol is in numbers.asm and reads ordinary decimal numbers. This is for all others.
   A number that is too large becomes the largest one, and errno says E_INVALID.
   In ternary + and - are digits only when the first digit is one of them: "0t+-0" is 6, but "0t1-1" ends after 0t1. */
int __strtol_rest(const char *s, char **end, int base)
{
    const char *start = s;
    int negative = 0;
    int value = 0;
    int any = 0;
    int signs;
    int limit;
    while (isspace(*s)) {
        s++;
    }
    if (base != 3 && (*s == '-' || *s == '+')) {
        negative = *s == '-';
        s++;
    }
    if (*s == '0' && s[1]) {
        int prefix = tolower(s[1]);
        int found = prefix == 't' ? 3 : prefix == 'z' ? 27 : prefix == 'x' ? 16 : 0;
        /* In base 3, "0T1" is a number and not a prefix; only base 0 and a matching base look for one. */
        if (found && (base == 0 || base == found && base != 3) && __digit_value(s[2], found) != 99) {
            base = found;
            s += 2;
        }
    }
    if (base == 0) {
        base = 10;
    }
    limit = INT_MAX / base;
    signs = *s == '+' || *s == '-';
    for (int digit; (digit = __digit_value(*s, base)) != 99 && (signs || *s != '+' && *s != '-'); s++) {
        any = 1;
        if (value > limit || value == limit && digit > INT_MAX - limit * base) {
            value = INT_MAX;
            errno = E_INVALID;
        } else if (value < -limit) {       /* only balanced digits lead here */
            value = -INT_MAX;
            errno = E_INVALID;
        } else {
            value = value * base + digit;
        }
    }
    if (end) {
        *end = (char *)(any ? s : start);
    }
    return negative ? -value : value;
}

int atoi(const char *s)
{
    return strtol(s, NULL, 0);
}

int abs(int value)
{
    return value < 0 ? -value : value;
}

/* A linear congruential generator. Overflow wraps modulo 3^18, and with a multiplier of the form 3k + 1 and a
   step that is no multiple of 3 it visits every word before it repeats (Hull and Dobell, 1962). */
static int random_state = 1;

void srand(int seed)
{
    random_state = seed;
}

int rand(void)
{
    random_state = random_state * 18117361 + 7654321;
    /* The low trits of such a generator repeat quickly, so the high half is mixed into them. */
    return abs(random_state ^ (random_state >> 9));
}
