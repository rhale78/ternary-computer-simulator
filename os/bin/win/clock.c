/* clock.c - a clock with hands. */
#include <time.h>
#include "win.h"

#define MIDDLE_X 75
#define MIDDLE_Y 73
#define RADIUS   66

/* 243 times the sine of 0, 6, 12 ... degrees */
static const char sines[60] = {
    0, 25, 51, 75, 99, 121, 143, 163, 181, 197, 210, 222, 231, 238, 242, 243, 242, 238, 231, 222,
    210, 197, 181, 163, 143, 121, 99, 75, 51, 25, 0, -25, -51, -75, -99, -122, -143, -163, -181,
    -197, -210, -222, -231, -238, -242, -243, -242, -238, -231, -222, -210, -197, -181, -163, -143,
    -122, -99, -75, -51, -25
};

static struct window *window;
static struct tm now;
static char half[2 * RADIUS + 1];      /* half the width of the face in each row */

static int across(int minute, int length)
{
    return MIDDLE_X + sines[minute] * length / 243;
}

static int down(int minute, int length)
{
    return MIDDLE_Y - sines[(minute + 15) % 60] * length / 243;
}

static void hand(int minute, int length, int back, int thick, int color)
{
    for (int i = 0; i < thick * thick; i++) {
        int x = i % thick - thick / 2;
        int y = i / thick - thick / 2;
        d_line(across((minute + 30) % 60, back) + x, down((minute + 30) % 60, back) + y, across(minute, length) + x,
               down(minute, length) + y, color);
    }
}

static void paint_clock(void)
{
    char text[30];
    for (int y = -RADIUS; y <= RADIUS; y++) {          /* a black disc, and a smaller white one */
        int wide = half[y + RADIUS];
        int inner = y > 2 - RADIUS && y < RADIUS - 2 ? half[y + RADIUS + (y < 0 ? -2 : 2)] - 2 : -1;
        if (is_visible(0, MIDDLE_Y + y, 150, 1)) {
            d_fill(MIDDLE_X - wide, MIDDLE_Y + y, 2 * wide + 1, 1, C_INK);
            d_fill(MIDDLE_X - inner, MIDDLE_Y + y, 2 * inner + 1, 1, C_LIGHT);
        }
    }
    for (int i = 0; i < 60; i++) {
        int size = i % 15 == 0 ? 5 : i % 5 == 0 ? 3 : 1;
        d_fill(across(i, 58) - size / 2, down(i, 58) - size / 2, size, size, i % 5 == 0 ? C_TITLE : C_SHADE);
    }
    hand((now.tm_hour % 12) * 5 + now.tm_min / 12, 34, 8, 3, C_INK);
    hand(now.tm_min, 50, 10, 3, C_INK);
    hand(now.tm_sec, 52, 14, 1, RED);
    d_fill(MIDDLE_X - 2, MIDDLE_Y - 2, 5, 5, RED);
    strftime(text, sizeof(text), "%H:%M:%S", &now);
    d_bold(MIDDLE_X - bold_width("00:00:00") / 2, 145, text, C_INK);
    strftime(text, sizeof(text), "%a %d %b %Y", &now);
    d_text(MIDDLE_X - text_width(text) / 2, 159, text, C_INK);
}

static int clock_run(struct window *w, int what, int a, int b)
{
    int seconds;
    int before = now.tm_sec;
    switch (what) {
    case W_PAINT:
        paint_clock();
        break;
    case W_TIMER:
        w->timer = dos_millis() + 100; /* looks often, so that the hand steps evenly */
        seconds = time(NULL);
        now = *localtime(&seconds);
        if (now.tm_sec != before) {
            window_part(w, 9, MIDDLE_Y - RADIUS, 132, 2 * RADIUS + 1);
            window_part(w, 9, 143, 132, now.tm_sec ? 15 : 31);
        }
        break;
    case W_GONE:
        window = NULL;
        break;
    }
    return 0;
}

void clock_open(void)
{
    if (window) {
        window_raise(window);
        return;
    }
    for (int y = 0; y <= 2 * RADIUS; y++) {
        int wide = RADIUS;
        while (wide * wide + (y - RADIUS) * (y - RADIUS) > RADIUS * RADIUS + RADIUS) {
            wide--;
        }
        half[y] = wide;
    }
    window = window_open("Clock", I_CLOCK, 0, 150, 176, clock_run, NULL);
    if (window) {
        clock_run(window, W_TIMER, 0, 0);
    }
}
