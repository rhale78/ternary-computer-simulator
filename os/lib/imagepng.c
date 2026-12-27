/* imagepng.c - reads PNG: all its kinds of colours, 1 to 16 bits, also interlaced (Adam7).

   The sums of the parts (CRC-32) are not checked, because "exclusive or" is slow without bits; damage in the pixels is
   found by the sum inside the packed data. */
#include "imageread.h"
#include <inflate.h>
#include <stdlib.h>
#include <string.h>
#include <sys.h>

struct png {
    int width;
    int height;
    int depth;
    int type;                              /* 0 grey, 2 colours, 3 a table, 4 grey and opacity, 6 colours and opacity */
    int unit;                              /* bytes from a value to the same one of the pixel before, at least 1 */
    int bits;                              /* of a pixel */
    int interlaced;
    int pass;                              /* 0..6, or 7 for a picture without */
    int row_bytes;                         /* of this pass, without the filter */
    int row_pixels;
    int row;                               /* of this pass */
    int rows;
    int have;                              /* bytes of the row that have come, with its filter */
    int done;                              /* rows in all */
    int complete;                          /* the last row is there */
    int left;                              /* bytes to come in this part of the file */
    int clear[3];                          /* one colour that is transparent; clear[0] -1: none */
    char *now;                             /* the row, behind `unit` zeros and the filter */
    char *before;
    char *line;                            /* its pixels */
    char colors[256];                      /* of a table, or of the greys */
    int count;
    char red[256];                         /* a byte as a part of a pixel */
    char green[256];
    char blue[256];
};
static struct png *g;

/* first x, first y, steps */
static const char passes[8][4] = { { 0, 0, 8, 8 }, { 4, 0, 8, 8 }, { 0, 4, 4, 8 }, { 2, 0, 4, 4 }, { 0, 2, 2, 4 }, { 1, 0, 2, 2 }, { 0, 1, 1, 2 }, { 0, 0, 1, 1 } };

/* A number of 4 bytes. 190 million stand for all that are larger: no file has so many, and a little can still be added.
   2026-12-26: was INT_MAX, and with the 4 bytes of a sum behind a part it became negative, so nothing was skipped. */
#define MANY 190000000
static int long_number(void)
{
    int high = __image_byte();
    int n = __image_byte();
    n = 256 * n + __image_byte();
    n = 256 * n + __image_byte();
    return high > 10 ? MANY : high * 16777216 + n;
}

/* The next pass that has pixels. 0: there is none */
static int begin_pass(void)
{
    const char *p = passes[g->pass];
    g->row_pixels = (g->width - p[0] + p[2] - 1) / p[2];
    g->rows = (g->height - p[1] + p[3] - 1) / p[3];
    g->row_bytes = (g->row_pixels * g->bits + 7) / 8;
    g->row = 0;
    g->have = 0;
    memset(g->before, 0, g->unit + 1 + g->row_bytes);
    return g->row_pixels > 0 && g->rows > 0;
}

static int next_pass(void)
{
    while (++g->pass < 7) {
        if (begin_pass()) {
            return 1;
        }
    }
    return 0;
}

/* --- a row --- */

/* What was taken away from each byte is added again. before and now begin with `unit` zeros. */
static int unfilter(void)
{
    int unit = g->unit;
    int filter = g->now[unit];
    char *p = g->now + unit + 1;
    const char *a = p - unit;              /* the pixel to the left */
    const char *b = g->before + unit + 1;  /* above */
    const char *c = b - unit;              /* and both */
    int v;
    g->now[unit] = 0;                      /* a pixel to the left may begin here */
    switch (filter) {
    case 0:
        break;
    case 1:
        for (int i = g->row_bytes; i > 0; i--) {
            v = *p + *a++;
            *p++ = v > 255 ? v - 256 : v;
        }
        break;
    case 2:
        for (int i = g->row_bytes; i > 0; i--) {
            v = *p + *b++;
            *p++ = v > 255 ? v - 256 : v;
        }
        break;
    case 3:
        for (int i = g->row_bytes; i > 0; i--) {
            v = *p + (*a++ + *b++) / 2;
            *p++ = v > 255 ? v - 256 : v;
        }
        break;
    case 4:
        for (int i = g->row_bytes; i > 0; i--) {
            int left = *a++;
            int up = *b++;
            int corner = *c++;
            int to_left = up - corner;     /* how far left + up - corner is from each */
            int to_up = left - corner;
            int to_corner = to_left + to_up;
            to_left = to_left < 0 ? -to_left : to_left;
            to_up = to_up < 0 ? -to_up : to_up;
            to_corner = to_corner < 0 ? -to_corner : to_corner;
            v = *p + (to_left <= to_up && to_left <= to_corner ? left : to_up <= to_corner ? up : corner);
            *p++ = v > 255 ? v - 256 : v;
        }
        break;
    default:
        return 0;
    }
    return 1;
}

/* One part of a colour in front of another one. */
static int mix(int value, int behind, int opacity)
{
    return (value * opacity + ((behind + 13) * 255 + 13) / 26 * (255 - opacity) + 127) / 255;
}

static void colour_row(const char *p, char *to)
{
    int wide = g->depth / 8;               /* of 16 bits the lower 8 are left away */
    int behind = __image_behind;
    int back_red = behind >> 6;
    int back_green = (behind >> 3) - (back_red << 3);
    int back_blue = behind - (behind >> 3 << 3);
    int i = g->row_pixels;
    if (g->type == 0 || g->type == 3) {
        if (wide < 2) {
            __image_unpack(to, p, i, g->depth, g->colors);
            return;
        }
        for (; i > 0; i--) {
            *to++ = 256 * p[0] + p[1] == g->clear[0] ? behind : g->colors[*p];
            p += 2;
        }
        return;
    }
    if (g->type == 2) {
        int see = g->clear[0] >= 0;
        for (; i > 0; i--) {
            *to = g->red[p[0]] + g->green[p[wide]] + g->blue[p[2 * wide]];
            if (see && (wide == 1 ? p[0] == g->clear[0] && p[1] == g->clear[1] && p[2] == g->clear[2]
                : 256 * p[0] + p[1] == g->clear[0] && 256 * p[2] + p[3] == g->clear[1] && 256 * p[4] + p[5] == g->clear[2])) {
                *to = behind;
            }
            to++;
            p += 3 * wide;
        }
        return;
    }
    for (; i > 0; i--) {
        int red = p[0];
        int green = g->type == 6 ? p[wide] : red;
        int blue = g->type == 6 ? p[2 * wide] : red;
        int opacity;
        p += g->type == 6 ? 3 * wide : wide;
        opacity = *p;
        p += wide;
        if (opacity == 0) {
            *to++ = behind;
            continue;
        }
        if (opacity < 255) {
            red = mix(red, back_red, opacity);
            green = mix(green, back_green, opacity);
            blue = mix(blue, back_blue, opacity);
        }
        *to++ = g->red[red] + g->green[green] + g->blue[blue];
    }
}

/* Unpacked bytes come. 0: more than belongs to the picture, or a filter that does not exist. After the last row it is 1, so
   that the sum behind the data is looked at. */
static int take(void *with, const char *bytes, int count)
{
    while (count > 0 && !g->complete) {
        int some = g->row_bytes + 1 - g->have;
        const char *p = passes[g->pass];
        some = some < count ? some : count;
        memcpy(g->now + g->unit + g->have, bytes, some);
        g->have += some;
        bytes += some;
        count -= some;
        if (g->have <= g->row_bytes) {
            break;
        }
        if (!unfilter()) {
            return 0;
        }
        colour_row(g->now + g->unit + 1, g->line);
        __image_row(g->line, g->row_pixels, p[0], p[2], p[1] + g->row * p[3]);
        g->done++;
        g->have = 0;
        {
            char *old = g->before;
            g->before = g->now;
            g->now = old;
            memset(old, 0, g->unit);
        }
        if (++g->row == g->rows && !next_pass()) {
            g->complete = 1;
        }
    }
    return count == 0 || !g->complete;
}

/* --- the parts of the file --- */

/* The name of the next part, 0 at the end. g->left is its length. */
static int part(void)
{
    int name;
    g->left = long_number();
    name = __image_byte() - 'A';
    for (int i = 0; i < 3; i++) {
        name = 64 * name + __image_byte() - 'A';
    }
    return __image_bad ? 0 : name;
}
#define NAME(a, b, c, d) ((((a) - 'A') * 64 + (b) - 'A') * 64 + (c) - 'A') * 64 + (d) - 'A'
#define IHDR (NAME('I', 'H', 'D', 'R'))
#define PLTE (NAME('P', 'L', 'T', 'E'))
#define TRNS (NAME('t', 'R', 'N', 'S'))
#define IDAT (NAME('I', 'D', 'A', 'T'))
#define IEND (NAME('I', 'E', 'N', 'D'))

/* The packed bytes, which may be spread over many parts */
static int more(void *with, const char **bytes)
{
    int count;
    while (g->left == 0) {
        __image_skip(4);
        if (part() != IDAT) {
            return 0;
        }
    }
    if (__image_bad || __image_in >= __image_end && !__image_more()) {
        return 0;
    }
    count = __image_end - __image_in;
    count = count < g->left ? count : g->left;
    *bytes = __image_in;
    __image_in += count;
    g->left -= count;
    return count;
}

static int read_head(void)
{
    int depth;
    int type;
    int packing;
    if (part() != IHDR || g->left != 13) {
        return IMAGE_DAMAGED;
    }
    g->width = long_number();
    g->height = long_number();
    depth = g->depth = __image_byte();
    type = g->type = __image_byte();
    packing = __image_byte() + __image_byte();
    g->interlaced = __image_byte();
    __image_skip(4);
    if (__image_bad || packing != 0 || g->interlaced > 1 || type > 6 || type == 1 || type == 5
        || depth != 8 && !(depth == 16 && type != 3) && !((depth == 1 || depth == 2 || depth == 4) && (type == 0 || type == 3))) {
        return IMAGE_DAMAGED;
    }
    g->bits = depth * (type == 2 ? 3 : type == 4 ? 2 : type == 6 ? 4 : 1);
    g->unit = g->bits < 8 ? 1 : g->bits / 8;
    return __image_begin(g->width, g->height);
}

static int read_table(void)
{
    int count = g->left / 3;
    if (g->type != 3) {                    /* only a proposal for screens with few colours */
        __image_skip(g->left + 4);
        return 1;
    }
    if (g->left % 3 || count > 256 || count < 1) {
        return IMAGE_DAMAGED;
    }
    for (int i = 0; i < count; i++) {
        int red = __image_byte();
        int green = __image_byte();
        g->colors[i] = __image_color(red, green, __image_byte());
    }
    g->count = count;
    __image_skip(4);
    return 1;
}

static int read_clear(void)
{
    int behind = __image_behind;
    if (g->type == 3) {
        if (g->left > g->count) {
            return IMAGE_DAMAGED;
        }
        for (int i = 0; i < g->left; i++) {
            int opacity = __image_byte();
            int red = g->colors[i] >> 6;
            int green = (g->colors[i] >> 3) - (red << 3);
            int blue = g->colors[i] - (g->colors[i] >> 3 << 3);
            int back_red = behind >> 6;
            int back_green = (behind >> 3) - (back_red << 3);
            int back_blue = behind - (behind >> 3 << 3);
            if (opacity < 255) {
                g->colors[i] = 729 * ((red * opacity + back_red * (255 - opacity)) / 255)
                    + 27 * ((green * opacity + back_green * (255 - opacity)) / 255) + (blue * opacity + back_blue * (255 - opacity)) / 255;
            }
        }
        g->left = 0;
    } else if (g->type == 0 && g->left == 2 || g->type == 2 && g->left == 6) {
        for (int i = 0; i < g->left / 2; i++) {
            g->clear[i] = 256 * __image_byte();
            g->clear[i] += __image_byte();
        }
        if (g->type == 0 && g->depth <= 8 && g->clear[0] < 256) {
            g->colors[g->clear[0]] = behind;
        }
        g->left = 0;
    }
    __image_skip(g->left + 4);
    return 1;
}

static int read_all(void)
{
    int result = read_head();
    int name;
    int most;
    if (result != 1) {
        return result;
    }
    g->clear[0] = -1;
    for (int i = 0; i < 256; i++) {
        int level = __image_level(i);
        g->red[i] = 729 * level;
        g->green[i] = 27 * level;
        g->blue[i] = level;
    }
    most = g->depth >= 8 ? 255 : (g->depth == 1 ? 1 : g->depth == 2 ? 3 : 15);
    g->count = 0;
    memset(g->colors, IMAGE_BLACK, 256);
    if (g->type == 0) {
        for (int i = 0; i <= most; i++) {
            g->colors[i] = 757 * __image_level(i * 255 / most);
        }
    }
    while ((name = part()) != IDAT) {
        if (name == 0 || name == IEND) {
            return IMAGE_DAMAGED;
        }
        result = name == PLTE ? read_table() : name == TRNS ? read_clear() : 1;
        if (result != 1) {
            return result;
        }
        if (name != PLTE && name != TRNS) {
            __image_skip(g->left + 4);
        }
    }
    if (g->type == 3 && g->count == 0) {
        return IMAGE_DAMAGED;
    }
    most = g->unit + 1 + (g->width * g->bits + 7) / 8;
    g->now = calloc(most, 1);
    g->before = calloc(most, 1);
    g->line = malloc(g->width);
    if (g->now == NULL || g->before == NULL || g->line == NULL) {
        return E_NOMEM;
    }
    g->pass = g->interlaced ? 0 : 7;
    begin_pass();                          /* the first pass has the first pixel */
    result = inflate(more, take, NULL, 1);
    if (result < 0) {
        return result;
    }
    __image->part = result == 0 || !g->complete;
    return g->done > 0 ? 1 : IMAGE_DAMAGED;
}

int __image_png(void)
{
    int result;
    g = calloc(1, sizeof(struct png));
    if (g == NULL) {
        return E_NOMEM;
    }
    result = read_all();
    free(g->now);
    free(g->before);
    free(g->line);
    free(g);
    g = NULL;
    return result;
}
