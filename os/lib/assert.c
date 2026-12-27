/* assert.c - reports a broken assumption and ends the program. */
#include <stdio.h>
#include <stdlib.h>

void __assert_failed(const char *what, const char *file, int line)
{
    fflush(stdout);
    fprintf(stderr, "%s(%d): assertion failed: %s\n", file, line, what);
    exit(3);
}

void abort(void)
{
    _exit(3);
}
