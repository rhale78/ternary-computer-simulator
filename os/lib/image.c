/* image.c - pictures in memory, and what kind of file somebody gives us. The kinds themselves are in imagepng.c, imagegif.c
   and imagebmp.c. They read the file from the front to the end, so it may also come from a network. */
#include "imageread.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>

#define PIECE 1458
#define HEAD  6                            /* of a .PIC: P I C 1 width height */

const char *__image_in;
const char *__image_end;
int __image_bad;
struct image *__image;
int __image_most;
int __image_behind;

static char *piece;
static int (*source)(void *with, char *to, int most);
static void *argument;

/* --- bytes --- */

int __image_more(void)
{
    int count = source(argument, piece, PIECE);
    __image_in = __image_end = piece;
    if (count <= 0) {
        return 0;
    }
    __image_end = piece + count;
    return 1;
}

int __image_byte(void)
{
    int byte;
    if (__image_bad || __image_in >= __image_end && !__image_more()) {
        __image_bad = 1;
        return 0;
    }
    byte = *__image_in++;
    if (byte < 0 || byte > 255) {
        __image_bad = 1;
        return 0;
    }
    return byte;
}

int __image_bytes(char *to, int count)
{
    for (; count > 0 && !__image_bad; count--) {
        *to++ = __image_byte();
    }
    return !__image_bad;
}

void __image_skip(int count)
{
    while (count > 0 && !__image_bad) {
        int some = __image_end - __image_in;
        if (some == 0) {
            __image_bad = !__image_more();
            continue;
        }
        some = some < count ? some : count;
        __image_in += some;
        count -= some;
    }
}

/* --- pictures --- */

int image_new(struct image *im, int width, int height)
{
    memset(im, 0, sizeof(struct image));
    if (width < 1 || height < 1 || width > IMAGE_SIDE || height > IMAGE_SIDE) {
        return IMAGE_LARGE;
    }
    im->dots = malloc(width * height);     /* at most 96,845,281 */
    if (im->dots == NULL) {
        return E_NOMEM;
    }
    im->width = im->full_width = width;
    im->height = im->full_height = height;
    im->step = 1;
    return 1;
}

void image_free(struct image *im)
{
    free(im->dots);
    im->dots = NULL;
    im->width = im->height = 0;
}

int image_copy(struct image *to, const struct image *from)
{
    int result = image_new(to, from->width, from->height);
    if (result == 1) {
        char *dots = to->dots;
        *to = *from;
        to->dots = dots;
        memcpy(dots, from->dots, from->width * from->height);
    }
    return result;
}

int image_most(void)
{
    struct meminfo m;
    int most;
    dos_meminfo(&m);
    most = (m.largest - 100000) / 2;       /* the unpacking of PNG needs some, and others, too */
    return most < 1000 ? 1000 : most > 2000000 ? 2000000 : most;
}

/* --- for the readers --- */

int __image_level(int value)
{
    return (value * 26 + 127) / 255 - 13;
}

int __image_color(int red, int green, int blue)
{
    return 729 * __image_level(red) + 27 * __image_level(green) + __image_level(blue);
}

int __image_begin(int width, int height)
{
    int step = 1;
    int result;
    if (width < 1 || height < 1) {
        return IMAGE_DAMAGED;
    }
    if (width > IMAGE_SIDE || height > IMAGE_SIDE) {
        return IMAGE_LARGE;
    }
    while (((width + step - 1) / step) * ((height + step - 1) / step) > __image_most) {
        step++;
    }
    result = image_new(__image, (width + step - 1) / step, (height + step - 1) / step);
    if (result == 1) {
        memset(__image->dots, __image_behind, __image->width * __image->height);
        __image->step = step;
        __image->full_width = width;
        __image->full_height = height;
    }
    return result;
}

void __image_row(const char *colors, int count, int x, int dx, int y)
{
    int step = __image->step;
    char *to;
    if (step > 1) {
        if (y % step) {
            return;
        }
        to = __image->dots + y / step * __image->width;
        for (; count > 0; count--) {
            if (x % step == 0) {
                to[x / step] = *colors;
            }
            colors++;
            x += dx;
        }
        return;
    }
    to = __image->dots + y * __image->width + x;
    if (dx == 1) {
        memcpy(to, colors, count);
        return;
    }
    for (; count > 0; count--) {
        *to = *colors++;
        to += dx;
    }
}

void __image_unpack(char *to, const char *bytes, int count, int depth, const char *colors)
{
    int values = depth == 1 ? 2 : depth == 2 ? 4 : 16;
    if (depth == 8) {
        for (; count > 0; count--) {
            *to++ = colors[*bytes++];
        }
        return;
    }
    while (count > 0) {
        int byte = *bytes++;
        for (int part = 256 / values; part > 0 && count > 0; count--) {
            int value = byte / part;
            *to++ = colors[value];
            byte -= value * part;
            part /= values;
        }
    }
}

/* --- reading --- */

const char *image_error(int error)
{
    switch (error) {
    case IMAGE_UNKNOWN: return "this is no picture that TernDOS knows";
    case IMAGE_DAMAGED: return "the picture is damaged";
    case IMAGE_LARGE:   return "the picture is too large";
    case IMAGE_JPG:     return "JPG pictures cannot be shown";
    case IMAGE_KIND:    return "this kind of BMP is not known here";
    }
    return strerror(error);
}

/* A picture of Paint, three pixels in each tryte. They are no bytes.
   2026-12-26: was read as a whole, with as much memory as its head asked for. Now row by row, like the others. */
static int read_pic(void)
{
    int width = __image_in[4];
    int height = __image_in[5];
    int done = 0;
    int result = __image_begin(width, height);
    char *line;
    if (result != 1) {
        return result;
    }
    __image_in += HEAD;
    line = malloc(width + 2);
    if (line == NULL) {
        return E_NOMEM;
    }
    while (done < height) {
        char *to = line;
        int left = (width + 2) / 3;
        while (left > 0 && (__image_in < __image_end || __image_more())) {
            __image_look(to, *__image_in++);
            to += 3;
            left--;
        }
        if (left > 0) {
            break;                         /* the end, in the middle of a row */
        }
        __image_row(line, width, 0, 1, done);
        done++;
    }
    free(line);
    __image->part = done < height;
    return done > 0 ? 1 : IMAGE_DAMAGED;
}

static int begins(const char *with, int count)
{
    return __image_end - __image_in >= count && memcmp(__image_in, with, count) == 0;
}

static int read_kind(void)
{
    int count = 0;
    int more;
    /* The first bytes say what it is. A network may give them one by one. */
    while (count < 8 && (more = source(argument, piece + count, 8 - count)) > 0) {
        count += more;
    }
    __image_in = piece;
    __image_end = piece + count;
    if (begins("\u{89}PNG\r\n\u{1A}\n", 8)) {
        __image_in += 8;
        return __image_png();
    }
    if (begins("GIF87a", 6) || begins("GIF89a", 6)) {
        __image_in += 6;
        return __image_gif();
    }
    if (begins("BM", 2)) {
        __image_in += 2;
        return __image_bmp();
    }
    if (begins("PIC\u{1}", 4) && count >= HEAD) {
        return read_pic();
    }
    return begins("\u{FF}\u{D8}\u{FF}", 3) ? IMAGE_JPG : IMAGE_UNKNOWN;
}

int image_read(struct image *im, int (*read)(void *with, char *to, int most), void *with, int most, int behind)
{
    int result;
    memset(im, 0, sizeof(struct image));
    piece = malloc(PIECE);
    if (piece == NULL) {
        return E_NOMEM;
    }
    source = read;
    argument = with;
    __image = im;
    __image_most = most < 1 ? 1 : most;    /* with 0 there would be no step that is large enough */
    __image_behind = behind;
    __image_bad = 0;
    result = read_kind();
    free(piece);
    piece = NULL;
    if (result != 1) {
        image_free(im);
    }
    return result;
}

static int read_file(void *with, char *to, int most)
{
    return dos_read(*(int *)with, to, most);
}

int image_load(struct image *im, const char *path, int most, int behind)
{
    int result;
    int f = dos_open(path, O_READ);
    if (f < 0) {
        memset(im, 0, sizeof(struct image));
        return f;
    }
    result = image_read(im, read_file, &f, most, behind);
    dos_close(f);
    return result;
}
