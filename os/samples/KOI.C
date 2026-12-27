/* KOI.C - three koi in a pond, drawn with one picture and with two.

   Every picture is made anew: first the whole pond, over the fish of the time
   before, then the fish. With one picture you see that happen, and it flickers.
   With two you never do: the program draws in a hidden one, and gr_show() puts
   it on the screen when it is finished.

   Space changes between one and two pictures, Esc ends. */

#include <conio.h>
#include <dos.h>
#include <graph.h>
#include <math.h>
#include <stdio.h>
#include <string.h>

#define TURN  243                       /* steps of a full circle */
#define PARTS 7                         /* round pieces of a fish, from the nose to the tail */
#define PALE    GR_RGB(13, 12, 10)
#define SCARLET GR_RGB(13, -3, -11)
#define GOLD    GR_RGB(13, 7, -9)
#define INK     GR_RGB(-11, -11, -10)

struct koi {
    int across, down, late;             /* so many rounds to the side and up and down, and how far ahead it is */
    int color[PARTS];
};

const struct koi school[] = {
    { 1, 2, 0,   { PALE, SCARLET, SCARLET, PALE, SCARLET, SCARLET, PALE } },
    { 2, 1, 90,  { GOLD, GOLD, GOLD, GOLD, GOLD, GOLD, PALE } },
    { 1, 1, 170, { PALE, INK, INK, PALE, SCARLET, INK, PALE } }
};
const int radius[PARTS] = { 6, 9, 10, 9, 7, 4, 6 };

int  wave[TURN];                        /* a sine from -729 to 729 */
char pond[GR_WIDTH * GR_HEIGHT];        /* the picture without fish */

void draw_water(int from, int rows)
{
    for (; rows > 0; rows--, from++) {
        gr_hline(0, from, GR_WIDTH, GR_RGB(-12, from / 20 - 6, from / 12 - 5));
    }
}

void draw_pond(void)
{
    int i;

    draw_water(0, GR_HEIGHT);
    for (i = 0; i < 9; i++) {           /* leaves of water lilies, each with a cut */
        int r = 9 + i * 5 % 11;
        int x = i * 101 % 211 + 16;
        int y = i * 67 % 113 + 32;
        gr_disc(x, y, r, GR_RGB(-9, 2 + i % 3, -8));
        gr_line(x, y, x + r, y - r / 3, GR_RGB(-12, -2, -1));
    }
    memcpy(pond, gr_address(0, 0), sizeof(pond));
}

/* The text becomes a part of the pond, so it costs time only when it changes. */
void write_text(const char *text)
{
    draw_water(0, 11);
    gr_text(2, 2, text, GR_WHITE);
    memcpy(pond, gr_address(0, 0), GR_WIDTH * 11);
}

/* Where a fish is follows from the time alone, so its tail is simply where its nose was a little earlier. */
void draw_koi(const struct koi *k, int time)
{
    int i;

    for (i = PARTS - 1; i >= 0; i--) {
        int t = time + k->late - i * 3 / k->across + TURN;
        gr_disc(GR_WIDTH / 2 + wave[t * k->across % TURN] / 7,
                GR_HEIGHT / 2 + 5 + wave[(t * k->down + k->late) % TURN] / 12, radius[i], k->color[i]);
    }
}

int main(void)
{
    char text[40];
    int two, i, time = 0, count = 0, key = 0;
    int since;

    for (i = 0; i < TURN; i++) {
        wave[i] = (int)(729 * sin(i * 6.2831853 / TURN));
    }
    if (gr_open() < 0) {
        puts("Another program has the graphics. End it first.");
        return 1;
    }
    draw_pond();
    two = gr_double(1);
    since = dos_millis();
    while (key != 27) {
        memcpy(gr_address(0, 0), pond, sizeof(pond));   /* ask each time where the picture is */
        for (i = 0; i < 3; i++) {
            draw_koi(&school[i], time);
        }
        gr_show();
        time = (time + 1) % TURN;
        count++;
        if (dos_millis() - since >= 1000) {
            sprintf(text, "%s, %d a second", two ? "Two pictures" : "One picture", count);
            write_text(text);
            count = 0;
            since = dos_millis();
        }
        key = con_keyready() ? con_getch() : 0;
        if (key == ' ') {
            two = gr_double(!two);
        }
    }
    gr_close();
    return 0;
}
