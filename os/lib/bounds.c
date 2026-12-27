/* bounds.c - the end of a program that CC /B has caught, see tern-c.md. */
#include <stdlib.h>
#include <string.h>
#include <sys.h>
#include "internal.h"

/* No printf: these also run when the memory of the program is damaged. */
void __tell(const char *text)
{
    __syscall(SYS_WRITE, 2, (int)text, strlen(text), 0);
}

void __tell_number(int n)
{
    char digits[13];
    char *start;
    digits[12] = 0;
    start = __digits(digits + 12, n < 0 ? -n : n, 10, 0);
    if (n < 0) {
        *--start = '-';
    }
    __tell(start);
}

static int bad_index;
static int bad_size;
static int bad_line;
static char *bad_file;

static void tell_index(void)
{
    __tell(bad_file);
    __tell("(");
    __tell_number(bad_line);
    __tell("): index ");
    __tell_number(bad_index);
    __tell(" is outside of the array: it has ");
    __tell_number(bad_size);
    __tell(bad_size == 1 ? " element, 0" : " elements, 0 to ");
    if (bad_size > 1) {
        __tell_number(bad_size - 1);
    }
    __tell("\n");
}

/* The code of an index check calls it. */
void __bad_index(int index, int size, int line, char *file)
{
    if (bad_file == NULL) {            /* the first one is told, also when an exit function fails or another thread */
        bad_index = index;
        bad_size = size;
        bad_line = line;
        bad_file = file;
    }
    __stop_with(tell_index);
}
