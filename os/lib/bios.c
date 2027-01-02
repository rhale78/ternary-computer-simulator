/* bios.c - see bios.h. INT 16 wants the number of the service in A and its arguments in B, C and D. */
#include <bios.h>

int __bios(int a, int b, int c, int d);     /* biosint.asm */

int bios_info(int what)                                  { return __bios(0, what, 0, 0); }
int bios_char(int c, int color)                          { return __bios(1, c, color, 0); }
int bios_text(const char *text, int color)               { return __bios(2, (int)text, color, 0); }
int bios_cursor(int col, int row)                        { return __bios(3, col, row, 0); }
int bios_clear(int color)                                { return __bios(4, color, 0, 0); }
int bios_key(int wait)                                   { return __bios(5, wait, 0, 0); }
int bios_held(int code)                                  { return __bios(6, code, 0, 0); }
int bios_read(int sector, void *to, int count)           { return __bios(7, sector, (int)to, count); }
int bios_write(int sector, const void *from, int count)  { return __bios(8, sector, (int)from, count); }
int bios_time(struct datetime *t)                        { return __bios(9, (int)t, 0, 0); }
int bios_settime(const struct datetime *t)               { return __bios(10, (int)t, 0, 0); }
int bios_wait(int milliseconds)                          { return __bios(11, milliseconds, 0, 0); }
int bios_millis(void)                                    { return __bios(12, 0, 0, 0); }
int bios_sound(int voice, int hertz, int volume)         { return __bios(13, voice, hertz, volume); }
int bios_random(void)                                    { return __bios(14, 0, 0, 0); }
int bios_shape(int shape)                                { return __bios(15, shape, 0, 0); }
int bios_exit(int code)                                  { return __bios(16, code, 0, 0); }
int bios_power(int what)                                 { return __bios(17, what, 0, 0); }

int bios_number(int n)
{
    char digits[12];
    int i = 11;
    int negative = n < 0;
    digits[11] = 0;
    n = negative ? -n : n;
    do {
        digits[--i] = '0' + n % 10;
        n /= 10;
    } while (n);
    if (negative) {
        digits[--i] = '-';
    }
    return bios_text(&digits[i], 0);
}
