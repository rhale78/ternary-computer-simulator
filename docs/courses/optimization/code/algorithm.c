/* algorithm.c - before anything else: is there a better way? Finding 100 words in a list of 500, in three ways.   tern cc algorithm.c */
#include <stdlib.h>
#include <string.h>
#include "measure.h"

#define WORDS 500
#define ASKED 100
#define PLACES 1459                    /* prime, and nearly three times as many as there are words */

static char text[WORDS][7];
static char *sorted[WORDS];
static char *places[PLACES];
static int found;

static int compare(const void *a, const void *b)
{
    return strcmp(*(char **)a, *(char **)b);
}

static int place_of(const char *word)
{
    int h = 0;
    while (*word) {
        h = h * 31 + *word++;
    }
    return (h < 0 ? -h : h) % PLACES;
}

static void one_after_the_other(void)
{
    found = 0;
    for (int k = 0; k < ASKED; k++) {
        for (int i = 0; i < WORDS; i++) {
            if (strcmp(text[i], text[k * 5]) == 0) {
                found++;
                break;
            }
        }
    }
}

static void in_the_middle(void)
{
    found = 0;
    for (int k = 0; k < ASKED; k++) {
        int low = 0;
        int high = WORDS - 1;
        while (low <= high) {
            int middle = (low + high) / 2;
            int c = strcmp(text[k * 5], sorted[middle]);
            if (c == 0) {
                found++;
                break;
            }
            if (c < 0) {
                high = middle - 1;
            } else {
                low = middle + 1;
            }
        }
    }
}

static void by_its_number(void)
{
    found = 0;
    for (int k = 0; k < ASKED; k++) {
        int at = place_of(text[k * 5]);
        while (places[at]) {
            if (strcmp(places[at], text[k * 5]) == 0) {
                found++;
                break;
            }
            at = (at + 1) % PLACES;
        }
    }
}

int main(void)
{
    for (int i = 0; i < WORDS; i++) {
        int n = (i * 7919 + 13) % 99991;
        int at;
        sprintf(text[i], "w%05d", n);
        sorted[i] = text[i];
        at = place_of(text[i]);
        while (places[at]) {
            at = (at + 1) % PLACES;
        }
        places[at] = text[i];
    }
    qsort(sorted, WORDS, sizeof(char *), compare);
    printf("Finding %d words among %d               cycles   each word\n", ASKED, WORDS);
    MEASURE(one_after_the_other());
    report("one after the other", ASKED);
    MEASURE(in_the_middle());
    report("sorted, always in the middle", ASKED);
    MEASURE(by_its_number());
    report("a table, the place worked out", ASKED);
    printf("found %d\n", found);
    return 0;
}
