/* OVERRUN.C - one mistake, seen in four ways: something is written behind the end of its memory.

       CC /B OVERRUN.C        builds it with index checks
       OVERRUN 1              nobody notices, and another variable is wrong
       OVERRUN 2              an index check stops the program before it writes
       OVERRUN 3              the marks around a block of malloc show it afterwards
       OVERRUN 4              a strict block ends at forbidden memory: the program stops at that instruction

   Built without /B, OVERRUN 2 does not notice either. 3 and 4 work all the same, because heap.h is included. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <heap.h>

struct person {
    char name[8];
    int age;
};

/* As strcpy does it: a pointer does not know how much room there is, so there is nothing that could be checked. */
static void copy(char *to, const char *from)
{
    while ((*to++ = *from++)) {
    }
}

static void not_noticed(const char *name)
{
    struct person ann;
    ann.age = 42;
    copy(ann.name, name);
    printf("%s is %d years old. She was 42.\n", ann.name, ann.age);
}

static void index_check(const char *name)
{
    struct person ann;
    ann.age = 42;
    for (int i = 0; i <= strlen(name); i++) {
        ann.name[i] = name[i];         /* the compiler knows that name has 8 elements */
    }
    printf("%s is %d years old.\n", ann.name, ann.age);
}

static void block(int mode, const char *name)
{
    char *copied;
    heap_mode(mode);
    copied = malloc(strlen(name));     /* the 0 at the end is forgotten */
    copy(copied, name);
    printf("Copied: %s\n", copied);
    free(copied);
}

int main(int argc, char **argv)
{
    const char *name = "Annabelle";
    switch (argc > 1 ? atoi(argv[1]) : 0) {
    case 1:
        not_noticed(name);
        return 0;
    case 2:
        index_check(name);
        return 0;
    case 3:
        block(HEAP_MARKED, name);
        return 0;
    case 4:
        block(HEAP_STRICT, name);
        return 0;
    }
    puts("OVERRUN 1, 2, 3 or 4: the same mistake, seen in four ways.");
    return 1;
}
