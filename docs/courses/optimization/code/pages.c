/* pages.c - the same additions in another order: 27 numbers in each of many pages of 729 trytes.   tern cc pages.c */
#include "measure.h"

#define MOST 160                       /* pages */
#define EACH 27                        /* numbers in a page, 27 trytes apart */

static char room[MOST][729];
static int pages;
static int result;

/* All numbers of a page, then the next page. */
static void page_by_page(void)
{
    int sum = 0;
    for (int page = 0; page < pages; page++) {
        for (int i = 0; i < EACH; i++) {
            sum += room[page][i * 27];
        }
    }
    result = sum;
}

/* One number of each page, then the next number of each. */
static void across(void)
{
    int sum = 0;
    for (int i = 0; i < EACH; i++) {
        for (int page = 0; page < pages; page++) {
            sum += room[page][i * 27];
        }
    }
    result = sum;
}

int main(void)
{
    static const int sizes[] = { 10, 20, 40, 60, 80, 120, 160 };
    char name[40];
    printf("                                                cycles   each number\n");
    for (int i = 0; i < 7; i++) {
        pages = sizes[i];
        MEASURE(page_by_page());
        sprintf(name, "%3d pages, page by page", pages);
        report(name, pages * EACH);
        MEASURE(across());
        sprintf(name, "%3d pages, across", pages);
        report(name, pages * EACH);
    }
    return 0;
}
