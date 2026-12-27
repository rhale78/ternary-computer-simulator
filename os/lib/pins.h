/* pins.h - the 18 pins of the header J10, and the three counters beside them.

   A pin carries one trit, +, 0 or -. It is an input, whose level comes from
   outside, or an output, whose level comes from your program.

   A counter counts down from its period and begins again. It can do that by
   itself, without the processor, and give pulses on a pin of its own.

   A pin or a counter belongs to the first program that uses it, until that
   program ends. Another one gets E_DENIED. Everybody may read. */
#ifndef PINS_H
#define PINS_H

#include <sys.h>

/* One pin: a number from 0 to 17. */
#define PIN_A(n) (n)                /* A0 to A8 */
#define PIN_B(n) (9 + (n))          /* B0 to B8 */

int pin_output(int pin);            /* 0, or a negative error like all the others */
int pin_input(int pin);
int pin_write(int pin, int level);  /* -1, 0 or 1 */
int pin_read(int pin);              /* -1, 0 or 1. An input that is not connected is 0 */
int pin_wait(int pin, int milliseconds);    /* 1 when it has changed, 0 when the time is over; -1: no limit */

/* Many pins at once: a word with one trit for each. PIN_TRIT(PIN_B(3)) is the one of B3. */
#define PIN_TRIT(pin) (1 << (pin) / 2 << ((pin) + 1) / 2)

int pins_mode(int which);               /* trit +: output, -: input, 0: leave the pin alone */
int pins_write(int which, int levels);  /* pins whose trit is 0 in which stay as they are */
int pins_read(void);                    /* what is on all the pins now */
int pins_wait(int which, int milliseconds);     /* + for each pin that has changed since the last time, or 0 */

/* The counters are number -1, 0 and 1. The pin of a counter is + while more than compare is left, and then -. So with
   period 100 and compare 70 it is + for 30 steps and - for 70. */
#define COUNT_CYCLES 0              /* how: a step for every cycle of the processor */
#define COUNT_ONCE   3              /* stop at the end; may be added to the others */
#define COUNT_EDGES  9              /* a step when the pin IN goes up to + */
#define COUNT_ENDS   (-9)           /* a step when the counter before it ends: 0 follows -1, 1 follows 0, -1 follows 1 */

int counter_start(int counter, int period, int compare, int how);   /* again while it runs: a smooth change */
int counter_stop(int counter);      /* what was left */
int counter_read(int counter);      /* what is left */
int counter_wait(int counter, int milliseconds);    /* 1 at the end of the period, 0 when the time is over */
int cycles_in(int microseconds);    /* at the present speed of the processor */

#endif
