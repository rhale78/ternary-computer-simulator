/* SORTS.C - four ways to put things in order, to look at.

   The last one uses what ternary is good at. A comparison gives three answers at once: less, equal, greater.
   So quicksort can deal its numbers into three heaps with a single `branch`, and the heap in the middle is
   already where it belongs. */

#include <conio.h>
#include <dos.h>
#include <graph.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define COUNT 81
#define WIDE  3                         /* pixels per bar */
#define TOP   12
#define FLOOR (GR_HEIGHT - 1)

int value[COUNT];
int compares;
int swaps;
int stop;

void show(int i)
{
    int height = value[i];

    gr_fill(i * WIDE, TOP, WIDE - 1, FLOOR - TOP - height, GR_RGB(-13, -13, -9));
    gr_fill(i * WIDE, FLOOR - height, WIDE - 1, height, gr_hue(height));
}

void swap(int i, int j)
{
    int t = value[i];

    value[i] = value[j];
    value[j] = t;
    swaps++;
    show(i);
    show(j);
    if (con_keyready()) {
        stop = 1;
    }
}

trit compare(int a, int b)
{
    compares++;
    return a <=> b;
}

/* Neighbours change places until nobody wants to any more. */
void bubble(void)
{
    int end;
    int i;

    for (end = COUNT - 1; end > 0 && !stop; end--) {
        for (i = 0; i < end; i++) {
            if (compare(value[i], value[i + 1]) > 0) {
                swap(i, i + 1);
            }
        }
    }
}

/* Each number walks to the left until it meets a smaller one. */
void insertion(void)
{
    int i;
    int j;

    for (i = 1; i < COUNT && !stop; i++) {
        for (j = i; j > 0 && compare(value[j - 1], value[j]) > 0; j--) {
            swap(j - 1, j);
        }
    }
}

/* The same with big steps first: 40, 13, 4, 1. In ternary these numbers are 1111, 111, 11 and 1. */
void shell(void)
{
    int gap;
    int i;
    int j;

    for (gap = 40; gap > 0 && !stop; gap /= 3) {
        for (i = gap; i < COUNT && !stop; i++) {
            for (j = i; j >= gap && compare(value[j - gap], value[j]) > 0; j -= gap) {
                swap(j - gap, j);
            }
        }
    }
}

/* less ... | equal ... | not looked at yet ... | greater ... */
void quick(int from, int to)
{
    int less = from;
    int at = from;
    int greater = to;
    int middle;

    if (from >= to || stop) {
        return;
    }
    middle = value[(from + to) / 2];
    while (at <= greater && !stop) {
        branch (compare(value[at], middle)) {
            neg:  { if (at != less) { swap(at, less); } less++; at++; }
            zero: at++;
            pos:  { swap(at, greater); greater--; }
        }
    }
    quick(from, less - 1);
    quick(greater + 1, to);
}

void quicksort(void)
{
    quick(0, COUNT - 1);
}

void run(const char *name, void (*sort)(void), int seed)
{
    char text[41];
    int i;

    srand(seed);                        /* everybody gets the same numbers */
    gr_clear(GR_RGB(-13, -13, -9));
    gr_text(2, 2, name, GR_WHITE);
    for (i = 0; i < COUNT; i++) {
        value[i] = 5 + 5 * (rand() % 28);
        show(i);
    }
    dos_sleep(400);
    compares = 0;
    swaps = 0;
    stop = 0;
    sort();
    snprintf(text, sizeof text, "%d compared, %d swapped", compares, swaps);
    gr_text(GR_WIDTH - 2 - GR_CELLW * strlen(text), 2, text, GR_YELLOW);
    if (stop) {
        con_getch();                    /* the key that stopped it */
    }
}

int main(void)
{
    static char *names[4] = { "BUBBLE", "INSERTION", "SHELL", "QUICK, 3 HEAPS" };
    static void (*sorts[4])(void) = { bubble, insertion, shell, quicksort };
    int seed = dos_random();
    int i;

    if (gr_open() < 0) {
        puts("Another program has the graphics. End it first.");
        return 1;
    }
    for (i = 0; ; i = (i + 1) % 4) {
        run(names[i], sorts[i], seed);
        if (con_getch() == 27) {
            break;
        }
    }
    gr_close();
    return 0;
}
