/* PULSE.C - pulses of any width, made by a counter and not by the program.

   A lamp that is on for a third of the time looks a third as bright, if it
   blinks fast enough. Motors and heaters are controlled in the same way.

   PULSE        two pulses in a second, to watch in the view "Pins"
   PULSE 100    a hundred in a second: now the lamp only seems to get
                brighter and darker

   Counter 0 counts the cycles of the processor. Its pin is + while more than
   compare is left, and - for the rest of the period. Counter 1 counts the
   ends of counter 0. So the program sleeps until enough pulses have gone by,
   and only then it is needed: to choose the next width. */

#include <stdio.h>
#include <stdlib.h>
#include <conio.h>
#include <pins.h>

#define PARTS 9                         /* widths from 1/9 to 8/9 */

int main(int argc, char **argv)
{
    int pulses = argc > 1 ? atoi(argv[1]) : 2;
    int period;
    int on = 1;                         /* ninths of the period */
    int step = 1;
    int half = 1 + pulses / 4;
    int i;

    if (pulses < 1 || pulses > 5000) {
        printf("PULSE [pulses in a second, 1 to 5000]\n");
        return 1;
    }
    period = cycles_in(1000000 / pulses);
    if (counter_start(0, period, period - period / PARTS, COUNT_CYCLES) < 0
        || counter_start(1, 2 * half, half, COUNT_ENDS) < 0) {
        printf("Another program uses these counters.\n");
        return 1;
    }
    printf("%d pulses in a second, %d cycles each. ", pulses, period);
    printf("Any key ends it.\n");

    while (!kbhit()) {
        /* The counter runs on: only the place where + turns into - moves. */
        counter_start(0, period, period - period / PARTS * on, COUNT_CYCLES);
        for (i = 0; i < PARTS; i++) {
            putchar(i < on ? '+' : '-');
        }
        printf("  %3d %%\n", 100 * on / PARTS);

        counter_wait(1, 1000);
        on += step;
        if (on == 1 || on == PARTS - 1) {
            step = -step;
        }
    }
    getch();
    return 0;
}
