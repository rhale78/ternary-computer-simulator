/* burn.c - a program that only computes, and says how long it took by the clock of the machine.
   Usage: burn [rounds]   (default 30000 rounds of 100 additions) */
#include <stdio.h>
#include <stdlib.h>
#include <time.h>
#include <dos.h>

volatile int sink;

int main(int argc, char **argv)
{
    int rounds = 30000;
    int began;
    int i;
    int j;

    if (argc > 1) {
        rounds = atoi(argv[1]);
    }
    began = clock();
    for (i = 0; i < rounds; i++) {
        for (j = 0; j < 100; j++) {
            sink = sink + j;
        }
    }
    printf("process %d: %d rounds took %d ms\n", dos_getpid(), rounds, clock() - began);
    return 0;
}
