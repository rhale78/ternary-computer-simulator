/* heap.h - malloc with checks. A program built with CC /B has them anyway; for any other one it is enough that one of its
   files includes this header. */
#ifndef HEAP_H
#define HEAP_H

#include <stdlib.h>

enum {
    HEAP_PLAIN,                        /* as without checks: fast and small */
    HEAP_MARKED,                       /* marks before and behind each block; this is how a program starts */
    HEAP_STRICT                        /* each block ends where forbidden memory begins. For tests: at least 1458 trytes a block */
};

/* How malloc makes blocks from now on. Returns how it did until now. Older blocks stay as they are, and free() knows them. */
int heap_mode(int mode);

/* Looks at every block. Each one that something was written before or behind is reported; returns how many. */
int heap_check(void);

/* The whole program uses the functions of heap.c from here on, the library too. */
#ifndef __HEAP_ITSELF
asm(".equ malloc, __heap_malloc");
asm(".equ calloc, __heap_calloc");
asm(".equ realloc, __heap_realloc");
asm(".equ free, __heap_free");
asm(".equ _exit, __heap_exit");
#endif

#endif
