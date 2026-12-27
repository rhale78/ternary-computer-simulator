/* LIGHTS.C - a running light on the pins A0 to A8, steered by two buttons.

   Open the view "Pins" to see the lamps and to press the buttons:

       B0   + the light runs up, - it runs down
       B1   + faster, - slower

   The program does not look at the buttons over and over again. It sleeps in
   pins_wait, which ends when a button moves or when it is time for the next
   step. So a button works at once, and the processor is free meanwhile. */

#include <stdio.h>
#include <conio.h>
#include <pins.h>

#define LAMPS   9
#define UP_DOWN PIN_B(0)
#define SPEED   PIN_B(1)

/* The lamp at the front shows +, the one behind it -, the others 0. */
void show(int front, int behind)
{
    int all = (1 << LAMPS) / 2;         /* + in the nine trits of bank A */

    pins_write(all, (1 << front) - (1 << behind));
}

int main(void)
{
    int lamps = (1 << LAMPS) / 2;
    int buttons = PIN_TRIT(UP_DOWN) + PIN_TRIT(SPEED);
    int place = 0;
    int step = 1;
    int pause = 200;
    int before;

    if (pins_mode(lamps - buttons) < 0) {
        printf("Another program uses these pins.\n");
        return 1;
    }
    printf("The light runs on the pins A0 to A8.\n");
    printf("B0: + up, - down.  B1: + faster, - slower.  Any key ends it.\n");

    while (!kbhit()) {
        before = place;
        place = (place + step + LAMPS) % LAMPS;
        show(place, before);

        if (pins_wait(buttons, pause) > 0) {
            if (pin_read(UP_DOWN)) {
                step = pin_read(UP_DOWN);
            }
            if (pin_read(SPEED) > 0 && pause > 50) {
                pause = pause * 2 / 3;
            }
            if (pin_read(SPEED) < 0 && pause < 1000) {
                pause = pause * 3 / 2;
            }
        }
    }
    getch();
    return 0;                           /* the pins are free again now */
}
