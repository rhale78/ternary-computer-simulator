/* imagegif.c - reads the first picture of a GIF file (LZW). What moves in it stands still here.

   Every code means some bytes that came before in one piece, so there is no list of them: a code is only the place where it
   came first and its length, and copying from there gives it again. For that the whole picture is kept in numbers of colours. */
#include "imageread.h"
#include <stdlib.h>
#include <string.h>
#include <sys.h>

#define CODES 4096

struct gif {
    int places[CODES];                     /* in `all`, for the codes behind the two special ones */
    char lengths[CODES];
    char table[256];                       /* colours */
    char *all;
    int size;
};
static struct gif *g;

static int short_number(void)
{
    int low = __image_byte();
    return low + 256 * __image_byte();
}

static int read_table(int count)
{
    for (int i = 0; i < count; i++) {
        int red = __image_byte();
        int green = __image_byte();
        g->table[i] = __image_color(red, green, __image_byte());
    }
    return !__image_bad;
}

static void skip_blocks(void)
{
    int count;
    while ((count = __image_byte()) > 0) {
        __image_skip(count);
    }
}

/* The numbers of the colours into g->all. Returns how many have come; less than g->size when something is wrong. */
static int unpack(void)
{
    int least = __image_byte();            /* bits */
    int clear;
    int bits;                              /* 2 ^ the length of a code */
    int next = 0;                          /* code that will be known */
    int hold = 0;                          /* bits, the next one lowest */
    int weight = 1;                        /* 2 ^ how many there are */
    int left = 0;                          /* bytes of this block */
    int before = -1;                       /* place and length of what the code before meant */
    int before_length = 0;
    int have = 0;
    if (least < 2 || least > 8) {
        return 0;
    }
    clear = 1;
    for (int i = 0; i < least; i++) {
        clear *= 2;
    }
    bits = 2 * clear;
    for (;;) {
        int code;
        int place;
        int length;
        while (weight < bits) {
            if (left == 0) {
                left = __image_byte();
                if (left == 0) {
                    return have;
                }
            }
            hold += weight * (__image_in < __image_end ? *__image_in++ : __image_byte());
            weight *= 256;
            left--;
            if (__image_bad || hold < 0) {
                return have;
            }
        }
        code = hold % bits;
        hold /= bits;
        weight /= bits;
        if (code == clear) {
            bits = 2 * clear;
            next = clear + 2;
            before = -1;
            continue;
        }
        if (code == clear + 1 || have >= g->size) {
            return have;
        }
        if (code < clear) {
            place = -1;
            length = 1;
        } else if (before >= 0 && code < next) {
            place = g->places[code];
            length = g->lengths[code];
        } else if (before >= 0 && code == next && next < CODES) {      /* what it means begins with the code before and ends with its first byte */
            place = before;
            length = before_length + 1;
        } else {
            return have;
        }
        if (before >= 0 && next < CODES) {     /* the code before and the first byte of this one */
            g->places[next] = before;
            g->lengths[next] = before_length + 1;
            next++;
            if (next == bits && bits < CODES) {
                bits *= 2;
            }
        }
        length = length < g->size - have ? length : g->size - have;
        before = have;
        before_length = length;
        if (place < 0) {
            g->all[have++] = code;
        } else {
            const char *from = g->all + place;
            char *to = g->all + have;
            have += length;
            for (; length > 0; length--) { /* one after the other: the end may be the beginning */
                *to++ = *from++;
            }
        }
    }
}

/* 2, 4, 8 ... 256 colours */
static int table_size(int flags)
{
    int size = 2;
    for (int i = flags % 8; i > 0; i--) {
        size *= 2;
    }
    return size;
}

/* The rows of the picture, which may be smaller than its screen, or reach out of it. rows: so many have come of `height` */
static void show_rows(int left, int top, int width, int height, int rows, int interlaced, int clear)
{
    static const char firsts[5] = { 0, 4, 2, 1, 0 };
    static const char steps[5] = { 8, 8, 4, 2, 1 };
    int see = __image->full_width - left < width ? __image->full_width - left : width;
    int pass = interlaced ? 0 : 4;
    int y = 0;
    const char *from = g->all;
    char *line = malloc(width);
    for (int i = 0; i < rows && line && see > 0; i++) {
        while (y >= height && pass < 3) {
            y = firsts[++pass];
        }
        if (top + y < __image->full_height) {
            if (clear < 0 || memchr(from, clear, see) == NULL) {
                for (int x = 0; x < see; x++) {
                    line[x] = g->table[from[x]];
                }
                __image_row(line, see, left, 1, top + y);
            } else {
                for (int x = 0; x < see; x++) {
                    if (from[x] != clear) {
                        __image_row(&g->table[from[x]], 1, left + x, 1, top + y);
                    }
                }
            }
        }
        from += width;
        y += steps[pass];
    }
    free(line);
}

static int read_picture(int clear)
{
    int left = short_number();
    int top = short_number();
    int width = short_number();
    int height = short_number();
    int flags = __image_byte();
    int have;
    if (flags >= 128) {
        read_table(table_size(flags));
    }
    if (__image_bad || width < 1 || height < 1) {
        return IMAGE_DAMAGED;
    }
    /* 2026-12-26: only the sides were looked at. A small file could ask for all the memory. */
    if (width > IMAGE_SIDE || height > IMAGE_SIDE || width * height > __image_most) {
        return IMAGE_LARGE;
    }
    if (left >= __image->full_width || top >= __image->full_height) {
        return IMAGE_DAMAGED;              /* nothing of it is on the screen. What reaches out is cut in show_rows() */
    }
    g->size = width * height;
    g->all = malloc(g->size);
    if (g->all == NULL) {
        return E_NOMEM;
    }
    have = unpack();
    if (have < width) {
        return IMAGE_DAMAGED;
    }
    show_rows(left, top, width, height, have / width, flags / 64 % 2, clear);
    __image->part = have < g->size;
    return 1;
}

static int read_all(void)
{
    int width = short_number();
    int height = short_number();
    int flags = __image_byte();
    int clear = -1;                        /* the colour that is transparent */
    int result;
    __image_skip(2);
    if (__image_bad) {
        return IMAGE_DAMAGED;
    }
    result = __image_begin(width, height);
    if (result != 1) {
        return result;
    }
    if (flags >= 128) {
        read_table(table_size(flags));
    }
    for (;;) {
        int kind = __image_byte();
        int size;
        if (__image_bad || kind == 0x3B) {
            return IMAGE_DAMAGED;          /* the end, and there was no picture */
        }
        if (kind == 0x2C) {
            return read_picture(clear);
        }
        if (kind != 0x21) {
            return IMAGE_DAMAGED;
        }
        kind = __image_byte();
        size = __image_byte();
        if (kind == 0xF9 && size == 4) {
            int transparent = __image_byte() % 2;
            __image_skip(2);
            clear = __image_byte();
            clear = transparent ? clear : -1;
        } else {
            __image_skip(size);
        }
        if (size > 0) {
            skip_blocks();
        }
    }
}

int __image_gif(void)
{
    int result;
    g = calloc(1, sizeof(struct gif));
    if (g == NULL) {
        return E_NOMEM;
    }
    result = read_all();
    free(g->all);
    free(g);
    g = NULL;
    return result;
}
