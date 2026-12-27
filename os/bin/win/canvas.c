/* canvas.c - pictures that guests draw. They are kept in memory, three pixels in a tryte as on the screen, so WIN can show
   any part of them at any time. A guest may send any number: nothing here ever writes beside the picture. */
#include "win.h"

int canvas_make(struct canvas *c, int width, int height)
{
    c->width = width;
    c->height = height;
    c->row = width / 3;
    c->pixels = malloc(c->row * height);
    if (c->pixels == NULL) {
        return 0;
    }
    canvas_fill(c, 0, 0, width, height, WHITE);
    return 1;
}

static int pure(int color)
{
    return color < BLACK ? BLACK : color > WHITE ? WHITE : color;
}

static void dot(struct canvas *c, int x, int y, int color)
{
    char *at;
    int old;
    int place;
    if (x < 0 || y < 0 || x >= c->width || y >= c->height) {
        return;
    }
    at = c->pixels + y * c->row + x / 3;
    place = x % 3;
    old = place == 0 ? *at : *at >> (place == 1 ? 3 : 6);
    old -= old >> 3 << 3;
    *at += (color - old) * (place == 0 ? 1 : place == 1 ? 27 : 729);
}

void canvas_fill(struct canvas *c, int x, int y, int width, int height, int color)
{
    int right = x + width > c->width ? c->width : x + width;
    int bottom = y + height > c->height ? c->height : y + height;
    int first;
    int last;
    color = pure(color);
    x = x < 0 ? 0 : x;
    y = y < 0 ? 0 : y;
    if (x >= right) {
        return;
    }
    first = (x + 2) / 3;               /* whole trytes from here ... */
    last = right / 3;                  /* ... to here */
    for (; y < bottom; y++) {
        for (int i = x; i < right && i < 3 * first; i++) {
            dot(c, i, y, color);
        }
        if (first < last) {
            memset(c->pixels + y * c->row + first, color * 757, last - first);
        }
        for (int i = 3 * (last > first ? last : first); i < right; i++) {
            dot(c, i, y, color);
        }
    }
}

/* A row of pixels, three in a tryte. */
void canvas_dots(struct canvas *c, int x, int y, int count, const char *dots)
{
    if (y < 0 || y >= c->height) {
        return;
    }
    if (x >= 0 && x % 3 == 0 && count % 3 == 0 && x + count <= c->width) {
        memcpy(c->pixels + y * c->row + x / 3, dots, count / 3);
        return;
    }
    for (int i = 0; i < count; i++) {
        int three = dots[i / 3];
        int place = i % 3;
        three = place == 0 ? three : three >> (place == 1 ? 3 : 6);
        dot(c, x + i, y, three - (three >> 3 << 3));
    }
}

/* Only the steps that lie inside are made, so that a line from far away takes no longer than others. */
void canvas_line(struct canvas *c, int x1, int y1, int x2, int y2, int color)
{
    int dx = x2 - x1;
    int dy = y2 - y1;
    int steep = abs(dy) > abs(dx);
    int count = steep ? abs(dy) : abs(dx);
    int wide = steep ? abs(dx) : abs(dy);
    int start = steep ? y1 : x1;
    int by = steep ? dy < 0 ? -1 : 1 : dx < 0 ? -1 : 1;
    int side = steep ? x1 : y1;
    int side_by = steep ? dx < 0 ? -1 : 1 : dy < 0 ? -1 : 1;
    int size = steep ? c->height : c->width;
    int first;
    int last;
    int error;
    color = pure(color);
    if (count > 8000) {                /* else the products below would not fit into a word */
        int x = (x1 + x2) / 2;
        int y = (y1 + y2) / 2;
        canvas_line(c, x1, y1, x, y, color);
        canvas_line(c, x, y, x2, y2, color);
        return;
    }
    if (dx == 0 || dy == 0) {
        canvas_fill(c, dx < 0 ? x2 : x1, dy < 0 ? y2 : y1, abs(dx) + 1, abs(dy) + 1, color);
        return;
    }
    first = by > 0 ? -start : start - size + 1;
    last = by > 0 ? size - 1 - start : start;
    first = first < 0 ? 0 : first;
    last = last > count ? count : last;
    error = 2 * first * wide + count;
    side += side_by * (error / (2 * count));
    error = error % (2 * count);
    for (int i = first; i <= last; i++) {
        int along = start + by * i;
        dot(c, steep ? side : along, steep ? along : side, color);
        error += 2 * wide;
        if (error >= 2 * count) {
            error -= 2 * count;
            side += side_by;
        }
    }
}

/* A negative radius: filled */
void canvas_circle(struct canvas *c, int x, int y, int radius, int color)
{
    int size = abs(radius);
    int across = size;                 /* so far it reaches to the left and right in this row */
    int before = 0;
    color = pure(color);
    if (size > 3000) {
        return;
    }
    for (int j = size; j >= 0; j--) {  /* from the top and the bottom to the middle */
        int half = before;
        while ((half + 1) * (half + 1) + j * j <= size * size + size) {
            half++;
        }
        across = half;
        if (radius < 0) {
            canvas_fill(c, x - across, y - j, 2 * across + 1, 1, color);
            canvas_fill(c, x - across, y + j, 2 * across + 1, 1, color);
        } else {
            int from = j == size ? 0 : before + 1 > across ? across : before + 1;
            canvas_fill(c, x + from, y - j, across - from + 1, 1, color);
            canvas_fill(c, x + from, y + j, across - from + 1, 1, color);
            canvas_fill(c, x - across, y - j, across - from + 1, 1, color);
            canvas_fill(c, x - across, y + j, across - from + 1, 1, color);
        }
        before = across;
    }
}

/* Letters of the terminals. x goes to a multiple of three, because then a letter is two whole trytes wide. The color can have
   STYLE_BOLD, once more a pixel to the right, and STYLE_UNDERLINE, a line in the row below the letters. */
void canvas_text(struct canvas *c, int x, int y, const char *text, int color)
{
    int bold = __trit(color, 8) == 1;
    x = x < 0 ? -((1 - x) / 3) : (x + 1) / 3;
    if (__trit(color, 6) == 1) {
        canvas_fill(c, 3 * x, y + CELL_HEIGHT, 6 * strlen(text), 1, __trit(color, 0) + 3 * __trit(color, 1) + 9 * __trit(color, 2));
    }
    color = __trit(color, 0) + 3 * __trit(color, 1) + 9 * __trit(color, 2);
    color = color * 757;
    for (; *text; text++, x += 2) {
        const char *mask = (const char *)cell_mask(*text);     /* two trytes for each row */
        if (x < 0 || x + 2 > c->row) {
            continue;
        }
        for (int i = 0; i < CELL_HEIGHT; i++, mask += 2) {
            if (y + i >= 0 && y + i < c->height) {
                char *at = c->pixels + (y + i) * c->row + x;
                if (bold) {
                    int both = *(const int *)mask;             /* six pixels; 27 times that are five of them one further */
                    both = both | 27 * both;
                    at[0] = at[0] - (at[0] @ ((char *)&both)[0]) + (color @ ((char *)&both)[0]);
                    at[1] = at[1] - (at[1] @ ((char *)&both)[1]) + (color @ ((char *)&both)[1]);
                    continue;
                }
                at[0] = at[0] - (at[0] @ mask[0]) + (color @ mask[0]);
                at[1] = at[1] - (at[1] @ mask[1]) + (color @ mask[1]);
            }
        }
    }
}
