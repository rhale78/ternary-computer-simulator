/* ticks.c - asks the kernel for the ticks since power-on, with the system call that the course adds (number 109) */
#include <stdio.h>
#include <dos.h>

int main(void)
{
    int before = __syscall(109, 0, 0, 0, 0);
    int after;

    dos_sleep(500);
    after = __syscall(109, 0, 0, 0, 0);
    printf("ticks: %d, then %d\n", before, after);
    return 0;
}
