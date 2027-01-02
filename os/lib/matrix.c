/* matrix.c - tables of real numbers: product, determinant, equations. */
#include <matrix.h>
#include <math.h>
#include <stdlib.h>
#include <string.h>

void mat_unit(float *to, int size)
{
    for (int r = 0; r < size; r++) {
        for (int c = 0; c < size; c++) {
            *to++ = r == c;
        }
    }
}

void mat_turn(float *to, const float *a, int rows, int cols)
{
    for (int c = 0; c < cols; c++) {
        for (int r = 0; r < rows; r++) {
            *to++ = a[r * cols + c];
        }
    }
}

float mat_dot(const float *a, const float *b, int step, int count)
{
    float sum = 0;
    for (; count > 0; count--) {
        sum += *a++ * *b;
        b += step;
    }
    return sum;
}

void mat_mul(float *to, const float *a, const float *b, int rows, int inner, int cols)
{
    for (int r = 0; r < rows; r++) {
        for (int c = 0; c < cols; c++) {
            *to++ = mat_dot(a, b + c, cols, inner);
        }
        a += inner;
    }
}

static void swap_rows(float *a, int one, int other, int cols)
{
    a += one * cols;
    other = (other - one) * cols;
    for (; cols > 0; cols--, a++) {
        float kept = a[0];
        a[0] = a[other];
        a[other] = kept;
    }
}

/* row[to] -= factor * row[from] */
static void take_away(float *a, int to, int from, float factor, int cols)
{
    float *source = a + from * cols;
    a += to * cols;
    for (; cols > 0; cols--) {
        *a++ -= factor * *source++;
    }
}

/* Makes a triangle of a, with ones from corner to corner, does the same with `right`, and returns the determinant that a had. The largest
   number of a column goes to the top each time, because dividing by a small one makes the errors large. */
static float eliminate(float *a, float *right, int size, int cols)
{
    float det = 1;
    for (int step = 0; step < size; step++) {
        int top = step;
        float pivot;
        for (int r = step + 1; r < size; r++) {
            if (fabs(a[r * size + step]) > fabs(a[top * size + step])) {
                top = r;
            }
        }
        pivot = a[top * size + step];
        if (pivot == 0) {
            return 0;
        }
        if (top != step) {
            swap_rows(a, step, top, size);
            swap_rows(right, step, top, cols);
            det = -det;
        }
        det *= pivot;
        for (int c = step; c < size; c++) {
            a[step * size + c] /= pivot;
        }
        for (int c = 0; c < cols; c++) {
            right[step * cols + c] /= pivot;
        }
        for (int r = step + 1; r < size; r++) {
            float factor = a[r * size + step];
            if (factor != 0) {
                take_away(a, r, step, factor, size);
                take_away(right, r, step, factor, cols);
            }
        }
    }
    return det;
}

int mat_solve(float *a, float *right, int size, int cols)
{
    if (eliminate(a, right, size, cols) == 0) {
        return 0;
    }
    for (int step = size - 1; step > 0; step--) {       /* from the bottom up, each answer goes into the rows above */
        for (int r = 0; r < step; r++) {
            take_away(right, r, step, a[r * size + step], cols);
        }
    }
    return 1;
}

static float *copy_of(const float *a, int size)
{
    float *copy = malloc(size * size * sizeof(float));
    if (copy) {
        memcpy(copy, a, size * size * sizeof(float));
    }
    return copy;
}

float mat_det(const float *a, int size)
{
    float *copy = copy_of(a, size);
    float det = copy ? eliminate(copy, copy, size, 0) : 0;
    free(copy);
    return det;
}

int mat_invert(float *to, const float *a, int size)
{
    float *copy = copy_of(a, size);
    int done;
    if (copy == NULL) {
        return 0;
    }
    mat_unit(to, size);
    done = mat_solve(copy, to, size, size);
    free(copy);
    return done;
}
