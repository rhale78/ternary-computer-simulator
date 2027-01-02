/* CLOCK.C - a clock in large digits, without TernDOS: only this program, the ROM and the machine.
 *
 *   CC CLOCK.C -o C:\BOOT\CLOCK.EXE      then start the machine again, and press Esc while it counts its memory
 *
 * All that it needs are the services of the ROM, see C:\LIB\BIOS.H. */
#include <bios.h>

#define GOLD   BIOS_COLOR(8, -13)
#define SHADE  BIOS_COLOR(0, -13)

/* Five rows of five for each digit: a trit for each place, + bright, - dark */
static char *digits[] = {
    "#### #  # #  # #  # ####", "  #    #    #    #    # ", "####    # #### #    ####", "####    # ####    # ####",
    "#  # #  # ####    #    #", "#### #    ####    # ####", "#### #    #### #  # ####", "####    #   #   #    #  ",
    "#### #  # #### #  # ####", "#### #  # ####    # ####"
};

static void draw(int col, char *picture)
{
    for (int row = 0; row < 5; row++) {
        bios_cursor(col, 9 + row);
        for (int i = 0; i < 4; i++) {
            int on = picture[5 * row + i] == '#';
            bios_char(on ? 0x2588 : ' ', GOLD);
            bios_char(on ? 0x2588 : ' ', GOLD);
        }
    }
}

int main(void)
{
    struct datetime t;
    int shown = -1;
    bios_clear(BIOS_COLOR(0, -13));
    bios_shape(-1);
    bios_cursor(27, 20);
    bios_text("A key goes back to the menu", SHADE);
    while (bios_key(0) == 0) {
        bios_time(&t);
        if (t.second == shown) {
            continue;                       /* there is nothing else to do: this program is alone */
        }
        shown = t.second;
        draw(8, digits[t.hour / 10]);
        draw(18, digits[t.hour % 10]);
        draw(31, digits[t.minute / 10]);
        draw(41, digits[t.minute % 10]);
        draw(54, digits[t.second / 10]);
        draw(64, digits[t.second % 10]);
        for (int dots = 28; dots < 60; dots += 23) {
            bios_cursor(dots, 10);
            bios_char(shown % 2 ? ' ' : 0x2588, GOLD);
            bios_cursor(dots, 12);
            bios_char(shown % 2 ? ' ' : 0x2588, GOLD);
        }
    }
    return 0;
}
