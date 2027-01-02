/* math.c - the functions of BASIC that work with numbers. */
#include "basic.h"

static int seed = 1;

/* --- chance ---
   seed = seed * a + c in one word, where everything beyond 18 trits is lost, runs through all 387,420,489 words before
   it repeats. (That needs a remainder of 1 for a / 3, and a c that 3 does not divide.) */
void random_seed(int from)
{
    seed = from;
}

/* A word stands for a number between -0.5 and 0.5: that is the word as a mantissa, with the exponent -1. */
static union cell *f_rnd(union cell *sp)
{
    static const struct real half = { 193710244, 9841, -1 };
    if (sp->whole < 0) {               /* RND(-5) begins a row of its own, always the same one for -5 */
        seed = sp->whole * 7 + sp->real.low + 3 * sp->real.exp + 1;
    }
    if (sp->whole) {                   /* RND(0) is the last number once more, RND(6) is the same as RND */
        seed = seed * 48271564 + 11;
    }
    real_pack(&sp->real, seed, 0, -1);
    real_add(&sp->real, &half);
    return sp;
}

union cell *do_randomize(union cell *sp)
{
    seed = sp->whole * 7 + sp->real.low + 1;
    return sp - 1;
}

union cell *do_randomize_any(union cell *sp)
{
    seed = dos_random();
    return sp;
}

/* Seconds since the computer was switched on. */
static union cell *f_timer(union cell *sp)
{
    union cell thousand;
    real_from(&thousand.real, 1000);
    real_from(&(++sp)->real, dos_millis());
    real_div(&sp->real, &thousand.real);
    return sp;
}

static union cell *f_pi(union cell *sp)
{
    static const struct real pi = { 135235262, 8950, 1 };
    (++sp)->real = pi;
    return sp;
}

/* --- the sign and the whole part --- */

static union cell *f_abs(union cell *sp)
{
    real_abs(&sp->real);
    return sp;
}

static union cell *f_abs_whole(union cell *sp)
{
    sp->whole = abs(sp->whole);
    return sp;
}

static union cell *f_sgn(union cell *sp)
{
    sp->whole = sp->real.high <=> 0;
    return sp;
}

static union cell *f_sgn_whole(union cell *sp)
{
    sp->whole = sp->whole <=> 0;
    return sp;
}

static union cell *f_int(union cell *sp)
{
    real_floor(&sp->real);
    return sp;
}

static union cell *f_fix(union cell *sp)
{
    real_fix(&sp->real);
    return sp;
}

static union cell *f_cint(union cell *sp)
{
    sp->whole = real_whole(&sp->real);
    return sp;
}

/* --- series --- */

static union cell *f_sqr(union cell *sp)
{
    real_sqrt(&sp->real);
    return sp;
}

static union cell *f_sin(union cell *sp)
{
    real_sin(&sp->real);
    return sp;
}

static union cell *f_cos(union cell *sp)
{
    real_cos(&sp->real);
    return sp;
}

static union cell *f_tan(union cell *sp)
{
    real_tan(&sp->real);
    return sp;
}

static union cell *f_atn(union cell *sp)
{
    real_atan(&sp->real);
    return sp;
}

static union cell *f_exp(union cell *sp)
{
    real_exp(&sp->real);
    return sp;
}

static union cell *f_log(union cell *sp)
{
    real_log(&sp->real);
    return sp;
}

static union cell *f_cbrt(union cell *sp)
{
    real_cbrt(&sp->real);
    return sp;
}

static union cell *f_log2(union cell *sp)
{
    real_log2(&sp->real);
    return sp;
}

static union cell *f_log3(union cell *sp)
{
    real_log3(&sp->real);
    return sp;
}

/* --- colours for graphics mode --- */

static union cell *f_rgb(union cell *sp)
{
    int sum = 0;
    sp -= 2;
    for (int i = 0; i < 3; i++) {
        if (sp[i].whole > 13 || sp[i].whole < -13) {
            fail("Red, green and blue go from -13 (dark) to 13 (bright)");
        }
        sum = 27 * sum + sp[i].whole;
    }
    sp->whole = sum;
    return sp;
}

const struct function math_functions[] = {
    { "ABS", "n", REAL, f_abs, f_abs_whole },
    { "ATN", "r", REAL, f_atn, NULL },
    { "CBRT", "r", REAL, f_cbrt, NULL },
    { "CDBL", "r", REAL, NULL, NULL },
    { "CINT", "n", WHOLE, f_cint, NULL },
    { "CLNG", "n", WHOLE, f_cint, NULL },
    { "COS", "r", REAL, f_cos, NULL },
    { "CSNG", "r", REAL, NULL, NULL },
    { "EXP", "r", REAL, f_exp, NULL },
    { "FIX", "n", REAL, f_fix, NULL },
    { "INT", "n", REAL, f_int, NULL },
    { "LOG", "r", REAL, f_log, NULL },
    { "LOG2", "r", REAL, f_log2, NULL },
    { "LOG3", "r", REAL, f_log3, NULL },
    { "PI", "", REAL, f_pi, NULL },
    { "RGB", "www", WHOLE, f_rgb, NULL },
    { "RND", "?p", REAL, f_rnd, NULL },
    { "SGN", "n", WHOLE, f_sgn, f_sgn_whole },
    { "SIN", "r", REAL, f_sin, NULL },
    { "SQR", "r", REAL, f_sqr, NULL },
    { "TAN", "r", REAL, f_tan, NULL },
    { "TIMER", "", REAL, f_timer, NULL },
    { NULL, NULL, 0, NULL, NULL }
};
