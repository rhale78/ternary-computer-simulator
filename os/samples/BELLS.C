/* BELLS.C - three bells in a tower: one on the left, one in the middle, one
   on the right.

   Each bell is a voice of the sound chip, with a side and an envelope. The
   side is one trit: left, both, right. The envelope says what the volume does
   by itself after the bell was struck: 16 trits, + louder, 0 stay, - softer.
   So this program strikes a bell and goes on; the sound dies away alone.

   They ring the changes, as in an old church: in every round two neighbours
   change places, until all orders have been heard. Esc ends. */

#include <conio.h>
#include <dos.h>
#include <stdio.h>

/* The step that comes first stands on the right. */
#define DIES 0tT0T0T0TT0T0TTTTT

const int pitch[3] = { 784, 659, 523 };     /* the smallest bell is the highest */
const char *name[3] = { "ding", "dang", "dong" };

void strike(int bell)
{
    dos_voice(bell - 1, pitch[bell], 0, 13);
    dos_envelope(bell - 1, DIES, 0);
}

int main(void)
{
    int order[3] = { 0, 1, 2 };

    for (int i = 0; i < 3; i++) {
        dos_side(i - 1, i - 1);
    }
    puts("Three bells, and all their orders. Listen where they hang.\n");
    for (int round = 0; round < 7; round++) {
        for (int i = 0; i < 3; i++) {
            printf("%*s%s\n", 12 * order[i] + 4, "", name[order[i]]);
            strike(order[i]);
            for (int wait = 0; wait < 35; wait++) {
                if (con_keyready() && con_getch() == 27) {
                    return 0;
                }
                dos_sleep(10);
            }
        }
        printf("\n");
        int first = round % 2;              /* the front pair, then the back one */
        int keep = order[first];
        order[first] = order[first + 1];
        order[first + 1] = keep;
        dos_sleep(200);
    }
    dos_sleep(600);
    return 0;
}
