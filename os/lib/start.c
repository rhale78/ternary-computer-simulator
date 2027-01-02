/* start.c - what happens around main(): the environment is found, main runs, exit() cleans up. */
#include <stdlib.h>
#include <dos.h>
#include "internal.h"

char **__environ;                      /* "NAME=value" pointers, NULL at the end; may be NULL */
void (*__flush_files)(void);           /* set by stdio when it is used, so small programs stay small */

int (*__lock)(int *word);              /* see internal.h */
int (*__unlock)(int *word);

static void (*exit_functions[9])(void);
static int exit_count;

#ifdef __SHARED__                       /* part of a shared library: the program passes the address on, see os/store/start.asm */
#define MAIN_GIVEN , int (*main)()
#else
#define MAIN_GIVEN
int main();
#endif

/* The kernel copies a flat list of strings to the new program and knows nothing about environments.
   The parent puts a marker string after the real arguments and the environment after that (see spawn_with). */
void __libc_start(int argc, char **argv MAIN_GIVEN)
{
    int i;
    for (i = 0; i < argc; i++) {
        if (argv[i][0] == __ENV_MARK && argv[i][1] == 0) {
            __environ = &argv[i + 1];
            argv[i] = NULL;
            argc = i;
        }
    }
    exit(main(argc, argv));
}

void __enter(int *word)
{
    if (__lock) {
        (*__lock)(word);
    }
}

void __leave(int *word)
{
    if (__unlock) {
        (*__unlock)(word);
    }
}

int atexit(void (*function)(void))
{
    if (exit_count == 9) {
        return -1;
    }
    exit_functions[exit_count++] = function;
    return 0;
}

void exit(int code)
{
    __enter(NULL);
    while (exit_count > 0) {
        exit_count--;
        (*exit_functions[exit_count])();
    }
    if (__flush_files) {
        (*__flush_files)();
    }
    _exit(code);
}

void _exit(int code)
{
    __syscall(SYS_EXIT, code, 0, 0, 0);
}
