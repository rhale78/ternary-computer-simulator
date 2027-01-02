/* BALANCE.C - a game without TernDOS. + and - fall from the sky, and the scale in the middle may not tip over.
 *
 *   Arrows move the basket. Each + that you catch makes the scale one heavier, each - one lighter. At +4 or -4 it tips over.
 *   Whenever the scale comes back to 0, you get as many points as you have caught since the last time, times themselves.
 *   What you let fall costs nothing. So: how much do you dare?
 *
 *   CC BALANCE.C -o C:\BOOT\BALANCE.EXE      then start the machine again, and press Esc while it counts its memory */
#include <bios.h>

#define LEFT   20
#define WIDTH  40
#define GROUND 22
#define THINGS 9

#define DARK  BIOS_COLOR(-12, -13)
#define LIGHT BIOS_COLOR(13, -13)
#define PLUS  BIOS_COLOR(8, -13)
#define MINUS BIOS_COLOR(4, -13)

static struct { int col, row, sign; } things[THINGS];
static int basket, scale, caught, points;

static void at(int col, int row, int c, int color)
{
    bios_cursor(col, row);
    bios_char(c, color);
}

static void draw_basket(int c)
{
    for (int i = -2; i <= 2; i++) {
        at(LEFT + basket + i, GROUND, c ? c : ' ', LIGHT);
    }
}

static void draw_scale(void)
{
    bios_cursor(3, 5);
    for (int i = -4; i <= 4; i++) {
        bios_char(i == scale ? 0x2588 : i == 0 ? '0' : 0x00B7, i == scale ? i > 0 ? PLUS : i < 0 ? MINUS : LIGHT : DARK);
    }
    bios_cursor(3, 8);
    bios_text("Caught ", DARK);
    bios_number(caught);
    bios_text("  ", 0);
    bios_cursor(3, 10);
    bios_text("Points ", DARK);
    bios_number(points);
}

static int random_to(int n)
{
    int r = bios_random() % n;
    return r < 0 ? -r : r;
}

/* One step down for everything. 1: the scale has tipped over */
static int fall(void)
{
    for (int i = 0; i < THINGS; i++) {
        if (things[i].sign == 0) {
            if (random_to(12) == 0) {
                things[i].sign = random_to(2) ? 1 : -1;
                things[i].col = random_to(WIDTH);
                things[i].row = 1;
            }
            continue;
        }
        at(LEFT + things[i].col, things[i].row, ' ', DARK);
        if (++things[i].row == GROUND) {
            if (things[i].col >= basket - 2 && things[i].col <= basket + 2) {
                scale += things[i].sign;
                caught++;
                bios_sound(1, scale * things[i].sign > 0 ? 220 : 440, 7);
                if (scale == 0) {
                    points += caught * caught;
                    caught = 0;
                }
                draw_scale();
            }
            things[i].sign = 0;
            continue;
        }
        at(LEFT + things[i].col, things[i].row, things[i].sign > 0 ? '+' : '-', things[i].sign > 0 ? PLUS : MINUS);
    }
    return scale == 4 || scale == -4;
}

int main(void)
{
    int step = 0;
    int next = bios_millis();
    basket = WIDTH / 2;
    bios_clear(BIOS_COLOR(0, -13));
    bios_shape(-1);
    for (int row = 0; row < 25; row++) {
        at(LEFT - 3, row, 0x2502, DARK);
        at(LEFT + WIDTH + 2, row, 0x2502, DARK);
    }
    draw_scale();
    draw_basket(0x2580);
    do {
        int was = basket;
        next += 30;
        while (bios_millis() - next < 0) {
        }
        basket += bios_held(KEY_RIGHT) - bios_held(KEY_LEFT);
        basket = basket < 2 ? 2 : basket > WIDTH - 3 ? WIDTH - 3 : basket;
        if (basket != was) {
            int now = basket;
            basket = was;
            draw_basket(0);
            basket = now;
            draw_basket(0x2580);
        }
        bios_sound(1, 0, 0);
        if (bios_held(KEY_ESC)) {
            break;
        }
    } while (++step % 4 || !fall());
    bios_cursor(LEFT + 9, 12);
    bios_text(" The scale says ", LIGHT);
    bios_number(scale);
    bios_text(", and you have ", 0);
    bios_number(points);
    bios_text(" points. ", 0);
    bios_wait(800);
    while (bios_key(0)) {
    }
    bios_key(1);
    return points;
}
