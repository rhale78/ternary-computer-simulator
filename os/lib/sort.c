/* sort.c - qsort and bsearch. */
#include <stdlib.h>
#include <string.h>

static void swap(char *a, char *b, int size)
{
    /* Words first: most arrays that are sorted hold numbers or pointers. */
    while (size >= 2) {
        int word = *(int *)a;
        *(int *)a = *(int *)b;
        *(int *)b = word;
        a += 2;
        b += 2;
        size -= 2;
    }
    if (size) {
        char one = *a;
        *a = *b;
        *b = one;
    }
}

/* Quicksort. The middle element is the pivot, so sorted input is a good case and not the worst one.
   Only the smaller part is sorted by a call; that keeps the stack shallow however unlucky the pivots are. */
void qsort(void *base, int count, int size, int (*compare)(const void *, const void *))
{
    char *a = base;
    while (count > 1) {
        char *low = a;
        char *high = a + (count - 1) * size;
        char *last = high;
        char *pivot = a + count / 2 * size;
        int left;
        int right;
        while (low <= high) {
            while (low != pivot && (*compare)(low, pivot) < 0) {
                low += size;
            }
            while (high != pivot && (*compare)(high, pivot) > 0) {
                high -= size;
            }
            if (low <= high) {
                if (low != high) {
                    swap(low, high, size);
                    /* The pivot itself may have moved. */
                    if (pivot == low) {
                        pivot = high;
                    } else if (pivot == high) {
                        pivot = low;
                    }
                }
                low += size;
                high -= size;
            }
        }
        left = (high - a) / size + 1;
        right = (last - low) / size + 1;
        if (left < right) {
            qsort(a, left, size, compare);
            a = low;
            count = right;
        } else {
            qsort(low, right, size, compare);
            count = left;
        }
    }
}

void *bsearch(const void *key, const void *base, int count, int size, int (*compare)(const void *, const void *))
{
    const char *a = base;
    while (count > 0) {
        const char *middle = a + count / 2 * size;
        int order = (*compare)(key, middle);
        if (order == 0) {
            return (void *)middle;
        }
        if (order > 0) {
            a = middle + size;
            count -= count / 2 + 1;
        } else {
            count /= 2;
        }
    }
    return NULL;
}
