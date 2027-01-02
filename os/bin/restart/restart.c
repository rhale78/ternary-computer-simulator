/* restart.c - RESTART: starts the machine again, or switches it off.
 *
 * With /M and /S the ROM does not start TernDOS at once, but shows its start menu or its page of settings. It is asked by a note
 * in the memory, at a place that belongs to the ROM and that a restart does not clear: ASKED in os/bios/rom.h. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>

#define ASKED ((int *)-797100)
#define ASKS  118098711

int main(int argc, char **argv)
{
    int key = 0;
    int kind = 2;
    asm(".equ __trusted, 1");
    if (help_wanted(argc, argv, "RESTART")) {
        return 0;
    }
    if (argc > 2 || argc == 2 && (argv[1][0] != '/' || argv[1][1] == 0 || argv[1][2])) {
        puts("RESTART [/M] [/S] [/O]. RESTART /? explains it.");
        return 1;
    }
    switch (argc == 2 ? toupper(argv[1][1]) : 0) {
    case 0:   break;
    case 'M': key = KEY_ESC; break;
    case 'S': key = KEY_F1 + 1; break;
    case 'O': kind = 1; break;
    default:
        printf("RESTART: there is no switch %s. RESTART /? shows them all.\n", argv[1]);
        return 1;
    }
    ASKED[1] = key;
    ASKED[0] = key ? ASKS : 0;
    dos_reboot(kind);
    puts("RESTART: the machine cannot be started again now.");
    return 1;
}
