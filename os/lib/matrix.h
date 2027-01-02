/* matrix.h - tables of real numbers to calculate with. A matrix is an array of float, one row behind the other: the number in
   row r and column c, both from 0, is a[r * cols + c]. */
#ifndef MATRIX_H
#define MATRIX_H

void  mat_unit(float *to, int size);                                /* 1 from corner to corner, otherwise 0 */
void  mat_turn(float *to, const float *a, int rows, int cols);      /* rows become columns. `to` is another place than a */
void  mat_mul(float *to, const float *a, const float *b, int rows, int inner, int cols);
                                                                    /* a has rows x inner numbers and b inner x cols. `to` is another place */
float mat_dot(const float *a, const float *b, int step, int count); /* the sum of a[i] * b[i * step] */
float mat_det(const float *a, int size);                            /* 0 when there is no memory for a copy, too */
int   mat_solve(float *a, float *right, int size, int cols);        /* finds x with a * x = right and puts it into right, for each of its
                                                                       cols columns. a is used up. -> 1, or 0 when there is no single answer */
int   mat_invert(float *to, const float *a, int size);              /* -> 1, or 0 when it has no inverse or there is no memory */

#endif
