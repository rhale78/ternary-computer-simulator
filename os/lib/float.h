/* float.h - what a float can hold: 14 trits of mantissa and 4 trits of exponent in one word. double is the same. */
#ifndef FLOAT_H
#define FLOAT_H

#define FLT_RADIX    3
#define FLT_MANT_DIG 14                /* trits */
#define FLT_DIG      6                 /* decimal digits that always survive */
#define FLT_MAX      1.8236494e19
#define FLT_MIN      4.1126342e-20     /* the smallest one above 0 */
#define FLT_EPSILON  6.2722547e-7      /* from 1 to the next float: 1 / 3^13 */
#define FLT_MAX_EXP  40
#define FLT_MIN_EXP  -40

#define DBL_MANT_DIG FLT_MANT_DIG
#define DBL_DIG      FLT_DIG
#define DBL_MAX      FLT_MAX
#define DBL_MIN      FLT_MIN
#define DBL_EPSILON  FLT_EPSILON

#endif
