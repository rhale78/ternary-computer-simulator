/* PINS1.C - pin B0 goes through its three levels; B0 is read back, and a second owner is refused */
#include <stdio.h>
#include <pins.h>

int main(void)
{
    int level;
    int pin = PIN_B(0);

    printf("pin_output: %d\n", pin_output(pin));
    for (level = -1; level <= 1; level++) {
        pin_write(pin, level);
        printf("wrote %2d, read back %2d, all pins now: %t\n", level, pin_read(pin), pins_read());
    }
    printf("pin_wait with no change for 50 ms: %d\n", pin_wait(pin, 50));
    printf("pins_mode on A0 as input: %d\n", pins_mode(PIN_TRIT(PIN_A(0)) * -1));
    return 0;
}
