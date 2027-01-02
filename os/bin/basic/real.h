/* real.h - real numbers in balanced ternary, made with whole-number instructions only.

   THE FORMAT. A real takes two words, that is 36 trits:

       +--------------------+-----------+-----------+
       | high: 18 trits     | low: 9    | exp: 9    |
       +--------------------+-----------+-----------+
       |      mantissa, 27 trits        | exponent  |

       value = mantissa / 3^26 * 3^exp        = d.dddddddddddddddddddddddddd * 3^exp   (each d is -, 0 or +)

   A real that is not zero is kept "normal": its first trit is never 0. So the mantissa lies between 0.5 and 1.5,
   up to 12 decimal digits are right, and the largest number has more than 4,600 digits. Zero is all trits 0.

   WHAT BALANCED TERNARY MAKES SIMPLER, compared with the binary format IEEE 754:

   - There is no sign bit, neither for the mantissa nor for the exponent, and no "bias". Turning the sign around
     is inverting trits. There is one zero, not +0 and -0.
   - Cutting off trits IS rounding to nearest. The trits behind any place add up to less than half a unit of
     that place. There is no guard, round and sticky bit, no rounding mode, and cutting twice is as good as
     cutting once. Rounding never carries to the left either, so it never makes a number "normal" again.
   - Every normal number has only one form, and numbers sort like their trits: compare exponents, then mantissas.

   WHAT IT MAKES HARDER: a half is 0.1111... for ever, as a third is in binary. A tenth has no end in either. */
#ifndef REAL_H
#define REAL_H

struct real {
    int  high;
    char low;
    char exp;
};

/* real.c - arithmetic. "to" is changed: to = to + b, and so on. */
void real_pack(struct real *to, int high, int low, int exp);
void real_add(struct real *to, const struct real *b);
void real_sub(struct real *to, const struct real *b);
void real_mul(struct real *to, const struct real *b);
void real_div(struct real *to, const struct real *b);
void real_neg(struct real *r);
void real_abs(struct real *r);
int  real_compare(const struct real *a, const struct real *b);   /* -1, 0, 1 */
void real_from(struct real *to, int whole);
int  real_whole(const struct real *r);                           /* to a word, rounded to nearest */
void real_round(struct real *r);                                 /* whole numbers, but still a real */
void real_floor(struct real *r);                                 /* INT */
void real_fix(struct real *r);                                   /* FIX: towards zero */
int  real_is_whole(const struct real *r);

/* series.c - functions */
void real_sqrt(struct real *r);
void real_exp(struct real *r);
void real_log(struct real *r);
void real_log2(struct real *r);                                  /* exact for powers of 2 */
void real_log3(struct real *r);                                  /* exact for powers of 3 */
void real_cbrt(struct real *r);                                  /* the cube root, exact for cubes of whole numbers */
void real_sin(struct real *r);
void real_cos(struct real *r);
void real_tan(struct real *r);
void real_atan(struct real *r);
void real_power(struct real *r, const struct real *to);

/* decimal.c - text */
int  real_parse(struct real *r, const char *text);               /* characters used, 0 when it is no number */
int  real_digits(const struct real *r, char *digits);            /* 12 digits; returns the place of the point */
int  round_digits(char *digits, int keep, int point);            /* returns the new place of the point */
void real_format(const struct real *r, char *text);              /* as PRINT shows it; at most 24 characters */

/* Called when a result is impossible. The program that uses this module has to define it; it must not return. */
void fail(const char *message);

#endif
