/* DMA2.C - copy 20000 trytes: a C loop against the block mover */
#include <stdio.h>
#include <string.h>
#include <time.h>
#include <dos.h>

#define SIZE 20000

static char from[SIZE];
static char to[SIZE];

int main(void)
{
    struct blockmove job;
    int began;
    int i;
    int loop_ms;
    int mover_ms;

    began = clock();
    for (i = 0; i < SIZE; i++) {
        to[i] = from[i];
    }
    loop_ms = clock() - began;

    memset(&job, 0, sizeof(job));
    job.from = (int)from;
    job.to = (int)to;
    job.count = SIZE;
    job.rows = 1;
    began = clock();
    dos_blockmove(&job);
    mover_ms = clock() - began;

    printf("C loop:      %d ms\n", loop_ms);
    printf("block mover: %d ms\n", mover_ms);
    return 0;
}
