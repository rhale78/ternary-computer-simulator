/* graph.c - drawing in graphics mode. The picture is plain memory: one tryte per pixel, 243 in a row, or in fine
   graphics three pixels per tryte, 648 in a row of 216 trytes. The loops are in fine.asm and draw.asm, in assembly; here
   everything is cut to the screen and prepared for them. */
#include <graph.h>
#include <dos.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define PICTURE    1614006                 /* VRAM centre 1,594,323 + 19,683 */
#define FINE       1505750                 /* VRAM centre - 88,573: the first tryte of video memory */
#define PORT_FRAME 49
#define PORT_PALINDEX 44
#define PORT_PALDATA  43
#define ALL_TRITS  193710244               /* a word of 1s */
#define SIX_PIXELS 14900788                /* times a colour: that colour in all six pixels of a word */

extern const char __font[95][4];

int gr_width = GR_WIDTH;
int gr_height = GR_HEIGHT;

static int fine;                           /* this is fine graphics */
int __gr_picture = PICTURE;                /* where pixels of the other mode go: with two pictures the hidden one */
int __gr_two;                              /* there are two, see graphtwo.c */
static int left;                           /* drawing changes only pixels from here ... */
static int top;
static int right = GR_WIDTH;               /* ... to just before here */
static int bottom = GR_HEIGHT;

/* What the loops work on. The comments in fine.asm and draw.asm describe the fields; draw.asm uses some of them for other things. */
struct job {
    int to, from, to_step, from_step, rows, fours, ones;
    int first, first_not, last, last_not, more, late;
};
struct job __gr_job;
void __gr_fill(void);
void __gr_copy0(void);
void __gr_copy1(void);
void __gr_copy2(void);
void __gr_strip(void);
void __gr_line0(void);
void __gr_line1(void);
void __gr_ring0(void);
void __gr_ring1(void);
void __gr_rect(void);
void __gr_strip0(void);
void __gr_sprite0(void);
void __gr_sprite1(void);

struct run {
    int x, row;
    const char *text;
    int first, count;
    const char *widths;
    int width;
    const int *masks;
    int size, rows, color, room, strange, plain;
};
struct run __gr_run;
void __gr_letters(void);

/* A 1 in every trit of the lowest n pixels of a word */
const int __gr_pixels[7] = { 0, 13, 364, 9841, 265720, 7174453, ALL_TRITS };

static int open_mode(int mode, int width, int height)
{
    int result;
    fflush(stdout);
    result = dos_setmode(mode);            /* the kernel makes the picture black */
    if (result >= 0) {
        fine = mode == 2;
        __gr_picture = PICTURE;
        __gr_two = 0;
        gr_width = width;
        gr_height = height;
        gr_noclip();
    }
    return result;
}

int gr_open(void)
{
    return open_mode(1, GR_WIDTH, GR_HEIGHT);
}

int gr_openfine(void)
{
    return open_mode(2, GR_FINE_WIDTH, GR_FINE_HEIGHT);
}

void gr_close(void)
{
    dos_setmode(0);
}

void gr_clip(int x, int y, int width, int height)
{
    left = x > 0 ? x : 0;
    top = y > 0 ? y : 0;
    right = x + width < gr_width ? x + width : gr_width;
    bottom = y + height < gr_height ? y + height : gr_height;
}

void gr_noclip(void)
{
    gr_clip(0, 0, gr_width, gr_height);
}

/* The block mover of the board, by way of the kernel */
static void move_block(int to, int from, int count, int rows, int step, int fill, int value)
{
    struct blockmove m;
    m.to = to;
    m.from = from;
    m.count = count;
    m.rows = rows;
    m.to_step = m.from_step = step;
    m.fill = fill;
    m.value = value;
    dos_blockmove(&m);
}

void gr_clear(int color)
{
    if (fine) {
        /* 2026-12-25: were memset(). The block mover needs a fifth less time for a whole picture. */
        move_block(FINE, 0, GR_FINE_ROW * GR_FINE_HEIGHT, 1, 0, 1, color * 757);     /* 757 = 1 + 27 + 729 */
    } else {
        move_block(__gr_picture, 0, GR_WIDTH * GR_HEIGHT, 1, 0, 1, color);
    }
}

/* x >> 1 is a third of x, rounded to the nearest number. Of x - 1 that is a third of x, rounded down. */
static char *tryte_of(int x, int y)
{
    return (char *)FINE + (y << 5) - (y << 3) + (x - 1 >> 1);                /* 243 y - 27 y = 216 y */
}

char *gr_address(int x, int y)
{
    return fine ? tryte_of(x, y) : (char *)__gr_picture + (y << 5) + x;
}

/* The pixel number `place` of a tryte, lowest first */
static int part_of(int tryte, int place)
{
    return tryte >> 3 * place @ 0t111;
}

void gr_pixel(int x, int y, int color)
{
    char *p;
    if (x < left || x >= right || y < top || y >= bottom) {
        return;
    }
    p = gr_address(x, y);
    if (fine) {
        int place = x - (x - 1 >> 1) * 3;
        *p += color - part_of(*p, place) << 3 * place;
    } else {
        *p = color;
    }
}

int gr_get(int x, int y)
{
    char *p;
    if (x < 0 || x >= gr_width || y < 0 || y >= gr_height) {
        return 0;
    }
    p = gr_address(x, y);
    return fine ? part_of(*p, x - (x - 1 >> 1) * 3) : *p;
}

/* --- rectangles ---------------------------------------------------------------------------------------------- */

static int most(int a, int b)
{
    int more = a > b ? a : b;
    return more > 0 ? more : 0;
}

/* Rectangles in fine graphics: the block mover does whole trytes, and what sticks out at the left and right is left to
   the loops in fine.asm. That pays when the rectangle is large enough; the numbers have been measured on 2026-12-25 and
   are cycles: what a row of so many whole trytes with so many edges saves, and what the call costs once. */
#define FILL_GAIN(trytes, edges) (55 + ((trytes) >> 1) - 38 * (edges))       /* >> 1 is a third */
#define COPY_GAIN(trytes, edges) (100 + (trytes) - 63 * (edges))
#define CALL_COST(edges) (2500 + 800 * (edges))        /* most of it is filling the empty caches again */
#define FILL_ROWS 20                       /* with fewer rows not even the widest rectangle gains anything */
#define COPY_ROWS 8

/* What split() finds. An edge is drawn by the same function again, but it is too narrow to come back here. */
static int before;                         /* pixels in front of the first whole tryte */
static int whole;                          /* whole trytes */
static int after;                          /* pixels behind the last one */

static void split(int x, int width)
{
    before = (x + 1 >> 1) * 3 - x;         /* rounded to the nearest, x + 1 gives the third that is not below x */
    whole = width - before - 1 >> 1;
    after = width - before - whole * 3;
}

/* Which words and pixels a row of `width` pixels touches when its first one is number `place` of a tryte */
static void plan(int place, int width)
{
    int end = place + width;
    int words = (end + 5) / 6;
    int last = __gr_pixels[end - (words - 1) * 6];
    if (words == 1) {
        last -= __gr_pixels[place];
        __gr_job.fours = -1;
    } else {
        __gr_job.fours = (words - 2) / 4;
        __gr_job.ones = (words - 2) % 4;
        __gr_job.first = ALL_TRITS - __gr_pixels[place];
        __gr_job.first_not = __gr_pixels[place];
    }
    __gr_job.last = last;
    __gr_job.last_not = ALL_TRITS - last;
}

void gr_fill(int x, int y, int width, int height, int color)
{
    int edges;
    if (x < left) {
        width -= left - x;
        x = left;
    }
    if (y < top) {
        height -= top - y;
        y = top;
    }
    if (x + width > right) {
        width = right - x;
    }
    if (y + height > bottom) {
        height = bottom - y;
    }
    if (width <= 0 || height <= 0) {
        return;
    }
    if (!fine) {
        /* 2027-01-01: was a memset() for each row. That is still the best for a single one, and the block mover for many. */
        if (height == 1) {
            memset(gr_address(x, y), color, width);
            return;
        }
        if (width > 80 && height * width > 8000) {
            move_block((int)gr_address(x, y), 0, width, height, GR_WIDTH, 1, color);
            return;
        }
        __gr_job.to = (int)gr_address(x, y);
        __gr_job.from = (char)color * 19684;             /* what does not fit into a tryte is cut off, as memset() does */
        __gr_job.to_step = GR_WIDTH;
        __gr_job.rows = height;
        __gr_job.ones = width;
        __gr_rect();
        return;
    }
    if (height >= FILL_ROWS && width > 8) {
        split(x, width);
        edges = (before > 0) + (after > 0);
        if (whole > 0 && height * FILL_GAIN(whole, edges) > CALL_COST(edges)) {
            move_block((int)tryte_of(x + before, y), 0, whole, height, GR_FINE_ROW, 1, color * 757);
            if (before) {
                gr_fill(x, y, before, height, color);
            }
            if (after) {
                gr_fill(x + width - after, y, after, height, color);
            }
            return;
        }
    }
    if (width == GR_FINE_WIDTH) {          /* whole rows are one piece of memory */
        memset(tryte_of(0, y), color * 757, GR_FINE_ROW * height);
        return;
    }
    plan(x - (x - 1 >> 1) * 3, width);
    color *= SIX_PIXELS;
    __gr_job.to = (int)tryte_of(x, y);
    __gr_job.from = color;
    __gr_job.rows = height;
    __gr_job.first = color @ __gr_job.first;
    __gr_job.last = color @ __gr_job.last;
    __gr_fill();
}

void gr_hline(int x, int y, int width, int color)
{
    gr_fill(x, y, width, 1, color);
}

void gr_vline(int x, int y, int height, int color)
{
    gr_fill(x, y, 1, height, color);
}

void gr_box(int x, int y, int width, int height, int color)
{
    gr_fill(x, y, width, 1, color);
    gr_fill(x, y + height - 1, width, 1, color);
    gr_fill(x, y + 1, 1, height - 2, color);
    gr_fill(x + width - 1, y + 1, 1, height - 2, color);
}

static int last_aside;                     /* for copy_rows(): the source is memory of the program */

/* Copies rows of pixels between places that begin with pixel number `to_place` and `from_place` of a tryte. */
static void copy_rows(int to, int to_place, int to_step, int from, int from_place, int from_step, int width, int rows)
{
    char row[GR_FINE_ROW + 3];
    int move = from_place - to_place;      /* so many places to the left */
    int count = rows;
    int trytes = 0;
    int end;
    if (rows <= 0 || width <= 0) {
        last_aside = 0;
        return;
    }
    if (last_aside) {
        /* The rows are read in whole words. Behind the last row of a picture in memory the block of the program can end, so that row
           goes aside first. (Until 2026-12-31 the page guard let one tryte more pass.) */
        last_aside = 0;
        rows--;
        copy_rows(to, to_place, to_step, from, from_place, from_step, width, rows);
        to += rows * to_step;
        memcpy(row, (char *)(from + rows * from_step), (from_place + width + 2) / 3);
        from = (int)row;
        rows = count = 1;
    }
    plan(to_place, width);
    end = to_place + width;
    end -= ((end + 5) / 6 - 1) * 6;        /* pixels in the last word */
    __gr_job.to_step = to_step;
    __gr_job.from_step = from_step;
    __gr_job.late = move < 0;
    __gr_job.more = move < 0 ? end + move > 3 : end + move > 6;
    if (to_step == from_step && to - from >= 0 && to - from < GR_FINE_ROW) {
        trytes = (from_place + width + 2) / 3;         /* to the right over itself: each row goes aside first */
        count = 1;
    }
    do {
        __gr_job.to = to;
        __gr_job.from = from;
        __gr_job.rows = count;
        if (trytes) {
            memcpy(row, (char *)from, trytes);
            __gr_job.from = (int)row;
            to += to_step;
            from += from_step;
        }
        switch (move) {
        case 0:
            __gr_copy0();
            break;
        case 1:
        case -2:
            __gr_copy1();
            break;
        default:
            __gr_copy2();
        }
        rows -= count;
    } while (rows);
}

/* From one place of the picture to another one, also when they overlap: the rows are taken in the order in which none
   is overwritten before its turn. Only a move to the right within the same rows needs a copy of each row. */
void gr_copy(int x, int y, int width, int height, int to_x, int to_y)
{
    int dx = to_x - x;
    int dy = to_y - y;
    int from;
    int to;
    int place;
    int to_place;
    int lost;
    int edges;
    /* Both rectangles are cut: the target to where drawing is allowed, the source to the picture. */
    lost = most(left - to_x, -x);
    to_x += lost;
    width -= lost;
    lost = most(top - to_y, -y);
    to_y += lost;
    height -= lost;
    width -= most(to_x + width - right, to_x - dx + width - gr_width);
    height -= most(to_y + height - bottom, to_y - dy + height - gr_height);
    if (width <= 0 || height <= 0 || dx == 0 && dy == 0) {
        return;
    }
    x = to_x - dx;
    y = to_y - dy;
    if (!fine) {
        int step = GR_WIDTH;
        if (height >= COPY_ROWS && width > 40 && height * width > 1500) {
            move_block((int)gr_address(to_x, to_y), (int)gr_address(x, y), width, height, GR_WIDTH, 0, 0);
            return;
        }
        if (dy > 0) {
            y += height - 1;
            to_y += height - 1;
            step = -GR_WIDTH;
        }
        from = (int)gr_address(x, y);
        to = (int)gr_address(to_x, to_y);
        for (; height > 0; height--) {
            memmove((char *)to, (char *)from, width);
            from += step;
            to += step;
        }
        return;
    }
    if (height >= COPY_ROWS && width > 8 && dx == (dx >> 1) * 3) {     /* the pixels keep their places in the trytes */
        split(x, width);
        edges = (before > 0) + (after > 0);
        if (whole > 0 && height * COPY_GAIN(whole, edges) > CALL_COST(edges)) {
            /* The edge that moves ahead goes first and the other one last: nothing is overwritten before it is read. */
            if (dx > 0 && after) {
                gr_copy(x + width - after, y, after, height, to_x + width - after, to_y);
            } else if (dx <= 0 && before) {
                gr_copy(x, y, before, height, to_x, to_y);
            }
            move_block((int)tryte_of(to_x + before, to_y), (int)tryte_of(x + before, y), whole, height, GR_FINE_ROW, 0, 0);
            if (dx > 0 && before) {
                gr_copy(x, y, before, height, to_x, to_y);
            } else if (dx <= 0 && after) {
                gr_copy(x + width - after, y, after, height, to_x + width - after, to_y);
            }
            return;
        }
    }
    place = x - (x - 1 >> 1) * 3;
    to_place = to_x - (to_x - 1 >> 1) * 3;
    if (dy > 0) {
        copy_rows((int)tryte_of(to_x, to_y + height - 1), to_place, -GR_FINE_ROW,
                  (int)tryte_of(x, y + height - 1), place, -GR_FINE_ROW, width, height);
    } else {
        copy_rows((int)tryte_of(to_x, to_y), to_place, GR_FINE_ROW, (int)tryte_of(x, y), place, GR_FINE_ROW, width, height);
    }
}

static void swap_ints(int *a, int *b)
{
    int old = *a;
    *a = *b;
    *b = old;
}

/* How many steps in the long direction until a line has gone `moves` steps sideways */
static int steps_until(int moves, int major, int minor)
{
    if (moves <= 0) {
        return 0;
    }
    return minor ? major * (2 * moves - 1) / (2 * minor) + 1 : 19683;
}

/* The method in its plain form, pixel by pixel, for lines that are much longer than any screen */
static void long_line(int x1, int y1, int x2, int y2, int color)
{
    int dx = abs(x2 - x1);
    int dy = abs(y2 - y1);
    int step_x = x2 <=> x1;
    int step_y = y2 <=> y1;
    int error = dx - dy;
    for (;;) {
        int twice = error + error;
        gr_pixel(x1, y1, color);
        if (x1 == x2 && y1 == y2) {
            return;
        }
        if (twice > -dy) {
            error -= dy;
            x1 += step_x;
        }
        if (twice < dx) {
            error += dx;
            y1 += step_y;
        }
    }
}

/* Bresenham's method: walk along the longer direction and let a sum of errors decide when to step sideways. The loops are
   __gr_line0 and __gr_line1. Until 2027-01-01 it was done here, with a call of gr_pixel() for every pixel: 140 to 200 cycles
   each. Now it is 9 to 20. What sticks out of the screen is left out before, by calculation. */
void gr_line(int x1, int y1, int x2, int y2, int color)
{
    int major = abs(x2 - x1);
    int minor = abs(y2 - y1);
    int step_x = x2 <=> x1;
    int step_y = y2 <=> y1;
    int wide = major >= minor;
    int enter_x = step_x < 0 ? x1 - right + 1 : left - x1;         /* steps to the first column that may be drawn in ... */
    int leave_x = step_x < 0 ? x1 - left + 1 : right - x1;         /* ... and to the first one behind them */
    int enter_y = step_y < 0 ? y1 - bottom + 1 : top - y1;
    int leave_y = step_y < 0 ? y1 - top + 1 : bottom - y1;
    int first;
    int last;
    int moves;
    if (minor == 0) {
        gr_fill(x1 < x2 ? x1 : x2, y1, major + 1, 1, color);
        return;
    }
    if (major == 0) {
        gr_fill(x1, y1 < y2 ? y1 : y2, 1, minor + 1, color);
        return;
    }
    if (major > 6000 || minor > 6000) {    /* the products below would become too large */
        long_line(x1, y1, x2, y2, color);
        return;
    }
    if (x1 < -6000 || x1 > 7000 || y1 < -6000 || y1 > 7000) {
        return;                            /* too far away to reach the picture, and too far for the products as well */
    }
    if (!wide) {
        swap_ints(&major, &minor);
        swap_ints(&enter_x, &enter_y);
        swap_ints(&leave_x, &leave_y);
    }
    /* From here on "x" is the long direction. */
    first = steps_until(enter_y, major, minor);
    if (first < enter_x) {
        first = enter_x;
    }
    last = leave_y <= 0 ? 0 : steps_until(leave_y, major, minor);
    if (last > leave_x) {
        last = leave_x;
    }
    if (last > major + 1) {
        last = major + 1;
    }
    if (first >= last) {
        return;
    }
    moves = (2 * minor * first + major - 1) / (2 * major);         /* sideways before the first pixel that is drawn */
    x1 += step_x * (wide ? first : moves);
    y1 += step_y * (wide ? moves : first);
    __gr_job.to = (int)gr_address(x1, y1);
    __gr_job.rows = last - first;
    __gr_job.fours = major - 2 * minor - 2 * minor * first + 2 * major * moves;
    __gr_job.ones = 2 * minor;
    __gr_job.first = 2 * (major - minor);
    if (fine) {
        __gr_job.from = color * 757;
        __gr_job.to_step = step_y * GR_FINE_ROW;
        __gr_job.from_step = step_x;
        __gr_job.first_not = wide;
        __gr_job.last = 13 << 3 * (x1 - (x1 - 1 >> 1) * 3);
        __gr_line1();
    } else {
        __gr_job.from = color;
        __gr_job.to_step = wide ? step_x : step_y * GR_WIDTH;
        __gr_job.from_step = step_x + step_y * GR_WIDTH;
        __gr_line0();
    }
}

/* One eighth of a circle is computed; the rest follows by symmetry. */
static void circle(int cx, int cy, int radius, int color, int filled)
{
    int x = radius;
    int y = 0;
    int error = 1 - radius;
    if (!filled && radius >= 0 && cx >= left && cx < right && cy >= top && cy < bottom && radius < gr_width && cx - radius >= left && cx + radius < right && cy - radius >= top && cy + radius < bottom) {
        /* 2027-01-01: whole circles have loops of their own, which need a tenth of the time. */
        __gr_job.rows = radius;
        __gr_job.to_step = cx;
        if (fine) {
            __gr_job.to = (int)tryte_of(0, cy);
            __gr_job.from = color * 757;
            __gr_ring1();
        } else {
            __gr_job.to = (int)gr_address(cx, cy);
            __gr_job.from = color;
            __gr_ring0();
        }
        return;
    }
    while (x >= y) {
        if (filled) {
            /* 2026-12-26: the rows at the distance x were drawn for each y. Now once, when they have their full width: that
               makes a disc a third faster. When x never steps down behind the last y, x == y, and the row is there already. */
            gr_fill(cx - x, cy + y, 2 * x + 1, 1, color);
            if (y) {
                gr_fill(cx - x, cy - y, 2 * x + 1, 1, color);
            }
            if (error >= 0 && x > y) {
                gr_fill(cx - y, cy + x, 2 * y + 1, 1, color);
                gr_fill(cx - y, cy - x, 2 * y + 1, 1, color);
            }
        } else {
            gr_pixel(cx + x, cy + y, color);
            gr_pixel(cx - x, cy + y, color);
            gr_pixel(cx + x, cy - y, color);
            gr_pixel(cx - x, cy - y, color);
            gr_pixel(cx + y, cy + x, color);
            gr_pixel(cx - y, cy + x, color);
            gr_pixel(cx + y, cy - x, color);
            gr_pixel(cx - y, cy - x, color);
        }
        y++;
        if (error < 0) {
            error += 2 * y + 1;
        } else {
            x--;
            error += 2 * (y - x) + 1;
        }
    }
}

void gr_circle(int cx, int cy, int radius, int color)
{
    circle(cx, cy, radius, color, 0);
}

void gr_disc(int cx, int cy, int radius, int color)
{
    circle(cx, cy, radius, color, 1);
}

/* --- pieces of the picture in ordinary memory --------------------------------------------------------------------- */

static int row_size(int width)
{
    return fine ? (width + 2) / 3 : width;
}

int gr_size(int width, int height)
{
    return row_size(width) * height;
}

/* What lies outside of the picture stays out: in `to` nothing is written there. */
void gr_save(int x, int y, int width, int height, char *to)
{
    int size = row_size(width);
    int skip = x < 0 ? -x : 0;
    int first = y < 0 ? -y : 0;
    width -= skip + most(x + width - gr_width, 0);
    height -= first + most(y + height - gr_height, 0);
    x += skip;
    y += first;
    to += first * size;
    if (fine) {
        int trytes = skip - 1 >> 1;
        copy_rows((int)to + trytes, skip - trytes * 3, size, (int)tryte_of(x, y), x - (x - 1 >> 1) * 3, GR_FINE_ROW, width, height);
        return;
    }
    for (; width > 0 && height > 0; height--) {
        memcpy(to + skip, gr_address(x, y++), width);
        to += size;
    }
}

void gr_draw(int x, int y, int width, int height, const char *from)
{
    int size = row_size(width);
    int skip = most(left - x, 0);
    int first = most(top - y, 0);
    width -= skip + most(x + width - right, 0);
    height -= first + most(y + height - bottom, 0);
    x += skip;
    y += first;
    from += first * size;
    if (fine) {
        int trytes = skip - 1 >> 1;
        last_aside = 1;
        copy_rows((int)tryte_of(x, y), x - (x - 1 >> 1) * 3, GR_FINE_ROW, (int)from + trytes, skip - trytes * 3, size, width, height);
        return;
    }
    for (; width > 0 && height > 0; height--) {
        memcpy(gr_address(x, y++), from + skip, width);
        from += size;
    }
}

/* --- one colour through a mask, and letters -------------------------------------------------------------------------
   A mask is made of strips six pixels wide, from left to right, and a strip has a word per row: 1 in the three trits of
   each pixel that gets the colour. That is the form in which the loops work fastest. */

void gr_makemask(int *mask, const char *bits, int width, int height)
{
    int row;
    int x;
    for (row = 0; row < height; row++) {
        int *word = mask + row;
        for (x = 0; x < width; x += 6) {
            int part = bits[x / 9];
            int made = 0;
            int i;
            if (x % 9) {                   /* two of three strips begin inside a tryte */
                part >>= x % 9;
                if (x % 9 == 6 && x + 3 < width) {
                    part = part @ 0t111;
                    part += bits[x / 9 + 1] << 3;
                }
            }
            for (i = 0; i < 6 && x + i < width; i++) {
                if (__trit(part, i)) {
                    made += __gr_pixels[i + 1] - __gr_pixels[i];      /* 13 << 15 would be too far for one shift */
                }
            }
            *word = made;
            word += height;
        }
        bits += (width + 8) / 9;
    }
}

/* The strip of a mask whose pixels a to b - 1 may be drawn, with its first pixel at x. The rows are cut already. */
static void draw_strip(int x, int y, const int *mask, int rows, int a, int b, int color)
{
    int third = x - 1 >> 1;
    __gr_job.to = (int)tryte_of(0, y) + third;
    __gr_job.from = (int)mask;
    __gr_job.rows = rows;
    __gr_job.fours = color;
    __gr_job.ones = x - third * 3;
    __gr_job.first = __gr_pixels[b] - __gr_pixels[a];
    __gr_strip();
}

void gr_stamp(int x, int y, int width, int height, const int *mask, int color, int back)
{
    int first = top - y;
    int rows = height;
    int i;
    if (back != GR_NONE) {
        gr_fill(x, y, width, height, back);
    }
    if (y + rows > bottom) {
        rows = bottom - y;
    }
    if (first < 0) {
        first = 0;
    }
    if (first >= rows) {
        return;
    }
    if (fine) {
        color *= SIX_PIXELS;
    }
    for (i = 0; i < width; i += 6) {
        int a = left - x - i;
        int b = width - i;
        if (a < 0) {
            a = 0;
        }
        if (b > 6) {
            b = 6;
        }
        if (b > right - x - i) {
            b = right - x - i;
        }
        if (a < b) {
            if (fine) {
                draw_strip(x + i, y + first, mask + first, rows - first, a, b, color);
            } else {
                __gr_job.to = (int)gr_address(x + i, y + first);
                __gr_job.from = (int)(mask + first);
                __gr_job.rows = rows - first;
                __gr_job.fours = color;
                __gr_job.first = __gr_pixels[b] - __gr_pixels[a];
                __gr_strip0();
            }
        }
        mask += height;
    }
}

/* Three colours, one of them for each trit. Cut here, drawn by __gr_sprite0 or __gr_sprite1. */
void gr_sprite(int x, int y, int width, int height, const char *bits, int plus, int zero, int minus)
{
    int size = (width + 8) / 9;
    int from = most(left - x, 0);
    int count = width - from - most(x + width - right, 0);
    int row = most(top - y, 0);
    int rows = height - row - most(y + height - bottom, 0);
    if (count <= 0 || rows <= 0) {
        return;
    }
    x += from;
    __gr_job.to = (int)gr_address(x, y + row);
    __gr_job.from = (int)(bits + row * size + from / 9);
    __gr_job.from_step = size;
    __gr_job.rows = rows;
    __gr_job.fours = from % 9;
    __gr_job.ones = count;
    if (fine) {
        __gr_job.to_step = GR_FINE_ROW;
        __gr_job.first = minus * 757;      /* GR_NONE stays too large for a colour */
        __gr_job.first_not = zero * 757;
        __gr_job.last = plus * 757;
        __gr_job.more = 13 << 3 * (x - (x - 1 >> 1) * 3);
        __gr_sprite1();
    } else {
        __gr_job.to_step = GR_WIDTH;
        __gr_job.first = minus;
        __gr_job.first_not = zero;
        __gr_job.last = plus;
        __gr_sprite0();
    }
}

static int small_masks[95 * GR_CELLH];
static struct gr_font small = { GR_CELLH, ' ', 95, GR_CELLW, NULL, 1, small_masks };

/* The letters of font.c as masks, made when they are needed for the first time */
const struct gr_font *gr_smallfont(void)
{
    static int made;
    int *word = small_masks;
    int c;
    if (made) {
        return &small;
    }
    made = 1;
    for (c = 0; c < 95; c++) {
        const char *part = __font[c];
        int pixels = 0;
        int there = 0;                     /* pixels still in this tryte */
        int row;
        int col;
        for (row = 0; row < 7; row++) {
            for (col = 0; col < 5; col++) {
                if (there == 0) {
                    pixels = *part++;
                    there = 9;
                }
                if (__trit(pixels, 0)) {
                    word[row] += 13 << 3 * col;
                }
                pixels >>= 1;
                there--;
            }
        }
        word += GR_CELLH;
    }
    return &small;
}

int gr_textwidth(const char *text, const struct gr_font *font)
{
    int width = 0;
    int c;
    if (font == NULL) {
        font = &small;
    }
    if (font->widths == NULL) {
        return strlen(text) * font->width;
    }
    for (; *text; text++) {
        c = *text - font->first;
        if (c < 0 || c >= font->count) {
            c = '?' - font->first;
        }
        width += font->widths[c];
    }
    return width;
}

/* A row of whole letters is drawn by one loop; only those that are cut go one by one through gr_stamp. */
int gr_print(int x, int y, const char *text, int color, int back, const struct gr_font *font)
{
    int whole;
    if (font == NULL) {
        font = gr_smallfont();
    }
    if (back != GR_NONE) {
        gr_fill(x, y, gr_textwidth(text, font), font->height, back);
    }
    whole = font->strips == 1 && y >= top && y + font->height <= bottom;
    if (whole) {
        __gr_run.row = (int)gr_address(0, y);
        __gr_run.plain = !fine;
        __gr_run.first = font->first;
        __gr_run.count = font->count;
        __gr_run.widths = font->widths;
        __gr_run.width = font->width;
        __gr_run.masks = font->masks;
        __gr_run.size = 2 * font->height;
        __gr_run.rows = font->height;
        __gr_run.color = fine ? color * SIX_PIXELS : color;
        __gr_run.strange = '?' - font->first;
    }
    for (;;) {
        int c;
        int width;
        if (whole && x >= left) {
            __gr_run.x = x;
            __gr_run.text = text;
            __gr_run.room = right - x;
            __gr_letters();
            x = __gr_run.x;
            text = __gr_run.text;
        }
        if (*text == 0) {
            return x;
        }
        if (x >= right) {
            return x + gr_textwidth(text, font);
        }
        c = *text++ - font->first;
        if (c < 0 || c >= font->count) {
            c = '?' - font->first;
        }
        width = font->widths ? font->widths[c] : font->width;
        if (x + width > left) {
            gr_stamp(x, y, width, font->height, font->masks + c * font->height * font->strips, color, GR_NONE);
        }
        x += width;
    }
}

void gr_char(int x, int y, int c, int color)
{
    if (c < ' ' || c > '~') {
        c = '?';
    }
    gr_stamp(x, y, GR_CELLW, GR_CELLH, gr_smallfont()->masks + (c - ' ') * GR_CELLH, color, GR_NONE);
}

int gr_text(int x, int y, const char *text, int color)
{
    return gr_print(x, y, text, color, GR_NONE, NULL);
}

/* Walks around the six edges of the colour cube: red, yellow, green, cyan, blue, pink and back. */
int gr_hue(int step)
{
    int edge;
    int up;
    step %= 162;
    if (step < 0) {
        step += 162;
    }
    edge = step / 27;
    up = step % 27 - 13;
    switch (edge) {
    case 0:  return GR_RGB(13, up, -13);
    case 1:  return GR_RGB(-up, 13, -13);
    case 2:  return GR_RGB(-13, 13, up);
    case 3:  return GR_RGB(-13, -up, 13);
    case 4:  return GR_RGB(up, -13, 13);
    }
    return GR_RGB(13, -13, -up);
}

void gr_waitframe(void)
{
    int frame = __in(PORT_FRAME);
    while (__in(PORT_FRAME) == frame) {
        dos_sleep(1);
    }
}

void gr_palette(int color, int value)
{
    __out(PORT_PALINDEX, color);
    __out(PORT_PALDATA, value);
}
