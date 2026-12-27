/* tcd.h - ternary-coded decimal: numbers whose decimal digits can be read off in base 27.

   Each digit has three trits, so a word holds six: tcd(123456) is 0z123456. In a negative number all digits are
   negative, so -x turns a number round as usual, and < and > compare as usual. Only sums need tcd_add. */
#ifndef TCD_H
#define TCD_H

#define TCD_MAX 999999

int tcd(int number);                   /* -999999 to 999999 */
int tcd_int(int coded);
int tcd_add(int a, int b);             /* a + b; a seventh digit is lost. For a - b write tcd_add(a, -b) */

#endif
