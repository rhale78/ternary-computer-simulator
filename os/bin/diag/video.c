/* video.c - the registers of the video chip, and pictures to look at. */
#include "diag.h"
#include <graph.h>

#define PORT_BORDER   42
#define PORT_PALDATA  43
#define PORT_PALINDEX 44
#define PORT_MODE     45
#define PORT_START    46
#define PORT_CURSOR   47
#define PORT_SHAPE    48
#define PORT_FRAME    49

/* Writes some values to a register, reads them back and puts the old one back. */
static void try(const char *name, int port, const int *values, int count)
{
    int before;
    interrupts_off();
    before = __in(port);
    for (int i = 0; i < count; i++) {
        __out(port, values[i]);
        if (__in(port) != values[i]) {
            fail("%s is %d, not %d", name, __in(port), values[i]);
        }
    }
    __out(port, before);
    interrupts_on();
}

static void try_palette(void)
{
    int index;
    interrupts_off();
    index = __in(PORT_PALINDEX);
    for (int i = -13; i <= 13; i++) {
        int before;
        __out(PORT_PALINDEX, i);
        before = __in(PORT_PALDATA);
        for (int value = -9841; value <= 9841; value += 9841 - 100 * i) {
            __out(PORT_PALDATA, value);
            if (__in(PORT_PALDATA) != value || __in(PORT_PALINDEX) != i) {
                fail("Colour %d is %d, not %d", i, __in(PORT_PALDATA), value);
            }
        }
        __out(PORT_PALDATA, before);
    }
    __out(PORT_PALINDEX, index);
    interrupts_on();
}

void test_video(void)
{
    static const int modes[] = { 0, 1, 2 };
    static const int starts[] = { 0, MAX_WORD, -MAX_WORD, 75452, -88573 };
    static const int cursors[] = { 0, 1999, 1000 };
    static const int shapes[] = { -1, 0, 1 };
    static const int borders[] = { -13, 0, 13, 5 };
    int frame = __in(PORT_FRAME);
    int looks = 0;
    try("MODE", PORT_MODE, modes, 3);
    try("START", PORT_START, starts, 5);
    try("CURSOR", PORT_CURSOR, cursors, 3);
    try("SHAPE", PORT_SHAPE, shapes, 3);
    try("BORDER", PORT_BORDER, borders, 4);
    try_palette();
    while (__in(PORT_FRAME) == frame) {
        if (++looks > 5000000) {
            fail("The frame counter stands still");
            break;
        }
    }
    note("6 registers, 27 colours, frames");
}

/* All 19,683 colours at once, each of them twice. */
static void show_colours(void)
{
    int wrong = 0;
    if (gr_open() < 0) {
        skip("there is no picture memory");
        return;
    }
    for (int y = 0; y < GR_HEIGHT; y++) {
        for (int x = 0; x < GR_WIDTH; x++) {
            gr_pixel(x, y, (y * GR_WIDTH + x) % 19683 - 9841);
        }
    }
    for (int y = 0; y < GR_HEIGHT && dos_picture(); y++) {
        for (int x = 0; x < GR_WIDTH; x++) {
            wrong += gr_get(x, y) != (y * GR_WIDTH + x) % 19683 - 9841;
        }
    }
    if (wrong && dos_picture()) {
        fail("%d dots have a wrong colour", wrong);
    }
    dos_sleep(700);
}

static void show_fine(void)
{
    int wrong = 0;
    if (gr_openfine() < 0) {
        return;
    }
    for (int i = 0; i < 27; i++) {
        gr_fill(24 * i, 0, 24, 160, i - 13);
    }
    for (int i = 0; i < 27; i++) {
        wrong += gr_get(24 * i, 0) != i - 13 || gr_get(24 * i + 23, 159) != i - 13 || gr_get(24 * i + 11, 80) != i - 13;
    }
    if (wrong && dos_picture()) {
        fail("%d of 27 bars have a wrong colour", wrong);
    }
    for (int i = 0; i <= 27; i++) {        /* sharp lines, no gaps, and round circles: that is for the eye */
        gr_vline(24 * i - (i == 27), 170, 300, DARKGREEN);
        if (i % 3 == 0) {
            gr_hline(0, 170 + 11 * i, 648, DARKGREEN);
        }
    }
    for (int radius = 20; radius <= 140; radius += 30) {
        gr_circle(324, 318, radius, radius % 60 == 20 ? YELLOW : CYAN);
    }
    gr_line(0, 170, 647, 469, RED);
    gr_line(647, 170, 0, 469, RED);
    gr_box(0, 0, 648, 486, WHITE);
    gr_text(270, 314, "TERN-1 fine graphics", WHITE);
    dos_sleep(700);
}

void test_pictures(void)
{
    show_colours();
    progress(1, 2);
    show_fine();
    gr_close();
    note("all 19683 colours, fine graphics");
}

/* ---------------------------------------------------------------- page flip */

#define FRAME_CYCLES 83349                 /* the beam draws a picture in this time */
#define PAUSE_CYCLES 6191                  /* and is below it for this part */
#define FLIPS        12

/* Two pictures: one is on the screen while the other one is drawn. They change places only while the beam is below the
   picture, so each stays for whole frames, and the times between two changes differ from that by no more than the pause.
   Other programs can hold us up for a while, so most of them have to be right and not all. */
void test_flip(void)
{
    int last = 0;
    int in_time = 0;
    if (gr_open() < 0) {
        skip("there is no picture memory");
        return;
    }
    if (!gr_double(1)) {
        gr_close();
        skip("no second picture: another program shows one");
        return;
    }
    for (int i = 0; i < FLIPS && dos_picture(); i++) {
        int shown = __in(PORT_START);
        int now;
        int wrong = 0;
        gr_fill(0, 0, GR_WIDTH, GR_HEIGHT, i % 2 ? 2000 : -4000);
        gr_fill(20 * i, 60, 20, 40, 9841);
        if (__in(PORT_START) != shown) {
            fail("The picture on show has changed while the other was drawn");
        }
        gr_show();
        now = read_cycles();
        if (__in(PORT_START) == shown) {
            fail("START is still %d after a page flip", shown);
        }
        for (int x = 0; x < GR_WIDTH; x++) {           /* what is on show is what we have drawn */
            int right = x >= 20 * i && x < 20 * i + 20 ? 9841 : i % 2 ? 2000 : -4000;
            wrong += *(char *)(1594323 + __in(PORT_START) + 80 * GR_WIDTH + x) != right;
        }
        wrong += *(char *)(1594323 + __in(PORT_START)) != (i % 2 ? 2000 : -4000);
        if (wrong && dos_picture()) {
            fail("%d dots of the picture on show are wrong", wrong);
        }
        if (i > 0 && now > last) {
            int over = (now - last) % FRAME_CYCLES;
            if (now - last < FRAME_CYCLES - PAUSE_CYCLES) {
                fail("A picture was on show for %d cycles, not %d", now - last, FRAME_CYCLES);
            }
            in_time += over < PAUSE_CYCLES + 2000 || over > FRAME_CYCLES - PAUSE_CYCLES - 2000;
        }
        last = now;
        progress(i, FLIPS);
    }
    if (in_time < FLIPS / 2 && dos_picture()) {
        fail("Only %d of %d pictures changed below the beam", in_time, FLIPS - 1);
    }
    gr_double(0);
    gr_close();
    note("%d page flips, %d on time", FLIPS, in_time);
}
