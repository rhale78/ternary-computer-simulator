/* TUNE.C - plays the Ode to Joy, by Ludwig van Beethoven, 1824. */

#include <stdio.h>
#include <dos.h>
#include <conio.h>

/* Hertz for C D E F G A H, from middle C. */
int pitch[7] = { 262, 294, 330, 349, 392, 440, 494 };
char notes[] = "EEFGGFEDCCDEE.DDEEFGGFEDCCDED.CC";

int main(void)
{
    char *note;
    char *names = "CDEFGAH";
    int length = 260;
    int i;

    for (note = notes; *note; note++) {
        if (*note == '.') {
            continue;                   /* a dot after a note makes it longer, see below */
        }
        length = note[1] == '.' ? 390 : 260;
        for (i = 0; names[i] != *note; i++) {
        }
        printf("%*s\n", 3 * i + 1, "o");
        dos_beep(pitch[i], length - 30);
        dos_sleep(30);
        if (kbhit()) {
            break;
        }
    }
    return 0;
}
