/* pins.c - pins and counters. The kernel has calls for whole words; here they get a form for one pin. */
#include <pins.h>

int pins_mode(int which) { return __syscall(SYS_PINMODE, which, 0, 0, 0); }

int pins_write(int which, int levels) { return __syscall(SYS_PINWRITE, which, levels, 0, 0); }

int pins_read(void) { return __syscall(SYS_PINREAD, 0, 0, 0, 0); }

int pins_wait(int which, int milliseconds) { return __syscall(SYS_PINWAIT, which, milliseconds, 0, 0); }

static int is_pin(int pin) { return pin >= 0 && pin < 18; }

int pin_output(int pin) { return is_pin(pin) ? pins_mode(PIN_TRIT(pin)) : E_INVALID; }

int pin_input(int pin) { return is_pin(pin) ? pins_mode(-PIN_TRIT(pin)) : E_INVALID; }

int pin_write(int pin, int level)
{
    if (!is_pin(pin) || level < -1 || level > 1) return E_INVALID;
    return pins_write(PIN_TRIT(pin), level * PIN_TRIT(pin));
}

int pin_read(int pin) { return is_pin(pin) ? __trit(pins_read(), pin) : E_INVALID; }

int pin_wait(int pin, int milliseconds)
{
    int changed = is_pin(pin) ? pins_wait(PIN_TRIT(pin), milliseconds) : E_INVALID;
    return changed > 0 ? 1 : changed;
}

int counter_start(int counter, int period, int compare, int how)
{
    return __syscall(SYS_COUNTSTART, counter, period, compare, how);
}

int counter_stop(int counter) { return __syscall(SYS_COUNTSTOP, counter, 0, 0, 0); }

int counter_read(int counter) { return __syscall(SYS_COUNTREAD, counter, 0, 0, 0); }

int counter_wait(int counter, int milliseconds) { return __syscall(SYS_COUNTWAIT, counter, milliseconds, 0, 0); }

/* In two parts, because a word ends at 193 million. */
int cycles_in(int microseconds)
{
    int khz = __in(103);
    return microseconds / 1000 * khz + microseconds % 1000 * khz / 1000;
}
