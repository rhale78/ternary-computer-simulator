/* imagebmp.c - reads BMP: 1, 4 or 8 bits with a table of colours, 24 or 32 bits without; not the packed ones. And writes it. */
#include "imageread.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <limits.h>
#include <sys.h>

struct bmp {
    char table[256];
    char red[256];
    char green[256];
    char blue[256];
};

/* Lowest byte first. What does not fit into a word becomes INT_MAX or -INT_MAX. */
static int number(int bytes)
{
    int n = __image_byte();
    int high;
    n += 256 * __image_byte();
    if (bytes == 2) {
        return n;
    }
    n += 65536 * __image_byte();
    high = __image_byte();
    high -= high >= 128 ? 256 : 0;
    return high > 10 ? INT_MAX : high < -10 ? -INT_MAX : n + 16777216 * high;
}

static int read_all(struct bmp *b, char **row, char **line)
{
    int start;
    int head;
    int width;
    int height;
    int bits;
    int packing;
    int colors;
    int row_size;
    int from_top;
    int result;
    int done = 0;
    __image_skip(8);
    start = number(4);
    head = number(4);
    if (__image_bad || head < 40 || head > 200) {
        return __image_bad ? IMAGE_DAMAGED : IMAGE_KIND;
    }
    if (start < 54) {                      /* also: what is taken from it below cannot run over */
        return IMAGE_DAMAGED;
    }
    width = number(4);
    height = number(4);
    number(2);
    bits = number(2);
    packing = number(4);
    __image_skip(12);
    colors = number(4);
    __image_skip(4);
    if (__image_bad) {
        return IMAGE_DAMAGED;
    }
    from_top = height < 0;
    height = abs(height);
    start -= 54;                           /* from here on */
    if (packing == 3 && bits == 32) {      /* it says which byte is which colour: only the usual order */
        int red = number(4);
        int green = number(4);
        if (red != 16711680 || green != 65280 || number(4) != 255) {
            return __image_bad ? IMAGE_DAMAGED : IMAGE_KIND;
        }
        start -= 12;
        head = head == 40 ? 52 : head;     /* they stand behind a short head, and inside of a long one */
        packing = 0;
        __image_skip(head - 52);
        start -= head - 52;
    } else {
        __image_skip(head - 40);
        start -= head - 40;
    }
    if (packing != 0 || bits != 1 && bits != 4 && bits != 8 && bits != 24 && bits != 32) {
        return __image_bad ? IMAGE_DAMAGED : IMAGE_KIND;
    }
    result = __image_begin(width, height);
    if (result != 1) {
        return result;
    }
    memset(b->table, IMAGE_BLACK, 256);
    if (bits <= 8) {
        int most = bits == 1 ? 2 : bits == 4 ? 16 : 256;
        colors = colors < 1 || colors > most ? most : colors;
        for (int i = 0; i < colors; i++) {
            int blue = __image_byte();
            int green = __image_byte();
            b->table[i] = __image_color(__image_byte(), green, blue);
            __image_byte();
        }
        start -= 4 * colors;
    }
    if (start < 0) {
        return IMAGE_DAMAGED;
    }
    __image_skip(start);
    for (int i = 0; i < 256; i++) {
        int level = __image_level(i);
        b->red[i] = 729 * level;
        b->green[i] = 27 * level;
        b->blue[i] = level;
    }
    row_size = (width * bits + 31) / 32 * 4;
    *row = malloc(row_size);
    *line = malloc(width);
    if (*row == NULL || *line == NULL) {
        return E_NOMEM;
    }
    while (done < height && __image_bytes(*row, row_size)) {
        const char *p = *row;
        if (bits <= 8) {
            __image_unpack(*line, p, width, bits, b->table);
        } else {
            char *to = *line;
            int size = bits / 8;
            for (int i = width; i > 0; i--) {
                *to++ = b->blue[p[0]] + b->green[p[1]] + b->red[p[2]];
                p += size;
            }
        }
        __image_row(*line, width, 0, 1, from_top ? done : height - 1 - done);
        done++;
    }
    __image->part = done < height;
    return done > 0 ? 1 : IMAGE_DAMAGED;
}

int __image_bmp(void)
{
    struct bmp *b = malloc(sizeof(struct bmp));
    char *row = NULL;
    char *line = NULL;
    int result;
    if (b == NULL) {
        return E_NOMEM;
    }
    result = read_all(b, &row, &line);
    free(row);
    free(line);
    free(b);
    return result;
}
