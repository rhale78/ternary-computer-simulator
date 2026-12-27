/* callcost.c - what does a system call cost, compared with an ordinary function call?
   The cycle counter of the processor is read before and after 100 calls of each. */
#include <stdio.h>
#include <dos.h>

int cycles;                             /* the last value of the cycle counter */
volatile int sink;

void read_cycles(void) { asm("MFS A, CYC\n ST [cycles], A"); }

int plain(void) { return 4; }

int main(void)
{
    int start;
    int i;
    int plain_cost;
    int system_cost;

    read_cycles();
    start = cycles;
    for (i = 0; i < 100; i++) {
        sink = plain();
    }
    read_cycles();
    plain_cost = cycles - start;

    read_cycles();
    start = cycles;
    for (i = 0; i < 100; i++) {
        sink = dos_getpid();
    }
    read_cycles();
    system_cost = cycles - start;

    printf("100 ordinary calls: %d cycles\n", plain_cost);
    printf("100 system calls:   %d cycles\n", system_cost);
    return 0;
}
