/* powercut.c - stops the machine after some milliseconds, as a power cut would.
   Usage: powercut [ms]   It stops the processor (DI, HLT), so nothing that is still in memory reaches the disk. */
#include <stdlib.h>
#include <dos.h>

asm(".equ __trusted, 1");

int main(int argc, char **argv)
{
    if (argc > 1) {
        dos_sleep(atoi(argv[1]));
    }
    asm("DI\n HLT");
    return 0;
}
