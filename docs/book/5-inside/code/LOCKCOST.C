/* LOCKCOST.C - what one lock+unlock, and one system call, cost in processor cycles. */
#include <stdio.h>
#include <dos.h>
#include <thread.h>

asm(".equ __trusted, 1");

#define ROUNDS 1000

int cycles;
mutex_t m;

void read_cycles(void) { asm("MFS A, CYC\n ST [cycles], A"); }

int main(void)
{
    int start;
    int empty;
    int locked;
    int called;
    int i;
    int dummy = 0;

    read_cycles();
    start = cycles;
    for (i = 0; i < ROUNDS; i++) {
        dummy = dummy + 1;
    }
    read_cycles();
    empty = cycles - start;

    read_cycles();
    start = cycles;
    for (i = 0; i < ROUNDS; i++) {
        mutex_lock(&m);
        mutex_unlock(&m);
    }
    read_cycles();
    locked = cycles - start;

    read_cycles();
    start = cycles;
    for (i = 0; i < ROUNDS; i++) {
        dos_getpid();
    }
    read_cycles();
    called = cycles - start;

    printf("empty loop      %d cycles for %d rounds\n", empty, ROUNDS);
    printf("lock + unlock   %d cycles, %d per round beyond the loop\n", locked, (locked - empty) / ROUNDS);
    printf("dos_getpid()    %d cycles, %d per round beyond the loop\n", called, (called - empty) / ROUNDS);
    return dummy == 0;
}
