/* wide.h - whole numbers of two, three or more words.

   A word reaches to 193,710,244. A number here is an array of words, the lowest first, and every function is told how
   many: with 2 it reaches to 75,047,317,648,499,560 (17 digits), with 3 to about 2.9 * 10^25.

   Balanced ternary has no sign bit. So a small number becomes a wide one by adding words of 0, also a negative one, and
   the lowest word of a wide number is the nearest a word can come to its lower part. r may be the same array as a or b. */
#ifndef WIDE_H
#define WIDE_H

#define WIDE_MOST 8                    /* words */

void  wide_set(int *r, int value, int words);
void  wide_neg(int *r, const int *a, int words);
int   wide_add(int *r, const int *a, const int *b, int words);  /* returns what is carried out: -1, 0 or 1. 0 is fine */
int   wide_sub(int *r, const int *a, const int *b, int words);
int   wide_mul(int *r, const int *a, const int *b, int words);  /* returns 1 when the product does not fit */
int   wide_divide(int *q, int *rest, const int *a, const int *b, int words);  /* like / and %; 0 when b is 0 */
int   wide_compare(const int *a, const int *b, int words);      /* -1, 0 or 1 */
char *wide_text(char *to, const int *a, int words);             /* decimal; 9 characters per word are enough, and 2 */
int   wide_read(int *r, const char *s, int words);              /* returns the characters it took; 0: no number, or too large */

#endif
