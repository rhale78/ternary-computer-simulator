#include <stdio.h>
#define NAME(a, b) a##b
#define TEXT(x) #x
#define SHOW(...) printf(__VA_ARGS__)
#define MAX(a, b) ((a) > (b) ? (a) : (b))
#define TWICE(x) MAX(x, x) + \
    MAX(x, x)
#define EMPTY
#define three three + 1
#define WRAP(f) f
#if defined(EMPTY) && !defined NOTHING && (2 + 3 * 4 == 14)
#define GOOD 1
#elif 1
#error wrong part
#else
#error wrong part too
#endif
#if 0
#if 1
this is not C "at all
#endif
#else
#define LATE 5
#endif
#ifndef LATE
#define LATE 6
#endif
#undef EMPTY
#ifdef EMPTY
int bad;
#endif


int main(void)
{
    int NAME(var, 1) = 10;
#undef three
    int three = 3;
#define three three + 1
    var1 += TWICE(4);
    SHOW("%s %d %d\n", TEXT(a + "b\n"), var1, GOOD + LATE);
    SHOW("%d %d\n", MAX(MAX(1, 2), MAX(3, 0)), WRAP(MAX)(8, 9));
    SHOW("%d %d %s\n", __LINE__, __TERNDOS__, "joined " "text");
    return three;
}
