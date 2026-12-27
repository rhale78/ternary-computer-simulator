/* OUTSIDE.C - a program that reaches for memory that is not its own.

   All programs lie in one memory, and a pointer is only a number, so it can
   point anywhere. Between a program and the memory stands the page guard of
   the processor. It lets an access through only if the kernel has said that
   this page belongs to the program. Otherwise the program is stopped.

   Switch the page guard off (in the panel "Hardware") and run it again. */

#include <stdio.h>

#define FAR_AWAY 400000         /* nothing of ours is there */

int main(void)
{
    int mine = 42;
    int *pointer = &mine;

    printf("My own variable, at %d: %d\n", (int)pointer, *pointer);
    pointer = (int *)FAR_AWAY;
    printf("And now one at %d ...\n", FAR_AWAY);
    fflush(stdout);
    *pointer = 13;              /* here the page guard steps in */
    printf("%d. Nobody has stopped me. Who needed that memory?\n", *pointer);
    return 0;
}
