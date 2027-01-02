/* math.h - functions of real numbers. The results are right to the last trit or two of 14, those of pow to five digits.
   Where there is no answer, such as sqrt(-1), it is 0; what is too large becomes FLT_MAX. */
#ifndef MATH_H
#define MATH_H

#define PI   3.14159265
#define M_PI PI
#define M_E  2.71828183

float fabs(float x);
float floor(float x);
float ceil(float x);
float round(float x);                  /* halves away from zero, as far as a half can be told */
float trunc(float x);
float fmod(float x, float y);          /* exact; the sign is the one of x */
float sqrt(float x);
float cbrt(float x);                   /* the cube root, of negative numbers too */
float exp(float x);
float log(float x);                    /* natural; log(0) is -FLT_MAX */
float log10(float x);
float log2(float x);                   /* exact for powers of 2 */
float log3(float x);                   /* exact for powers of 3: the exponent of a float counts them already */
float pow(float x, float y);
float sin(float x);                    /* angles are in radians */
float cos(float x);
float tan(float x);
float asin(float x);
float acos(float x);
float atan(float x);
float atan2(float y, float x);

int math_chip(int use);                /* 0: + - * / leave the math chip U25 alone, 1: they use it when there is one, as they do from the
                                          start. Returns 1 when they use it now. The results are the same */

#endif
