/* imagesave.c - writes a picture: a .BMP for other computers, or a .PIC for Paint. */
#include <image.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <errno.h>
#include <tools.h>

#define TABLE 243                          /* so many colours fit into a table, and one byte for each pixel is enough */

struct saving {
    char known[19683];                     /* number of a colour, and one more. 0: not met */
    int  colors[TABLE];
    char bytes[27];                        /* -13..13 as 0..255 */
};

static char *put_number(char *to, int value, int bytes)
{
    for (; bytes > 0; bytes--) {
        *to++ = value % 256;
        value /= 256;
    }
    return to;
}

/* How many colours there are, or 0 when they are too many for a table. */
static int count_colors(struct saving *s, const struct image *im)
{
    const char *p = im->dots;
    int count = 0;
    for (int i = im->width * im->height; i > 0; i--) {
        int v = *p++;
        if (s->known[v + 9841] == 0) {
            if (count == TABLE) {
                return 0;
            }
            s->colors[count++] = v;
            s->known[v + 9841] = count;
        }
    }
    return count;
}

static char *put_color(const struct saving *s, char *to, int v)
{
    int red = v >> 6;
    int two = v >> 3;
    *to++ = s->bytes[v - (two << 3) + 13];
    *to++ = s->bytes[two - (red << 3) + 13];
    *to++ = s->bytes[red + 13];
    return to;
}

static int write_bmp(const struct image *im, FILE *f)
{
    struct saving *s = calloc(1, sizeof(struct saving));
    char head[54];
    char *p = head;
    char *row = NULL;
    int count;
    int size;
    int good;
    if (s == NULL) {
        return E_NOMEM;
    }
    for (int i = 0; i < 27; i++) {
        s->bytes[i] = (i * 255 + 13) / 26;
    }
    count = count_colors(s, im);
    size = count ? (im->width + 3) / 4 * 4 : (3 * im->width + 3) / 4 * 4;
    row = calloc(size + 4, 1);
    if (row == NULL) {
        free(s);
        return E_NOMEM;
    }
    *p++ = 'B';
    *p++ = 'M';
    p = put_number(p, 54 + 4 * count + size * im->height, 4);
    p = put_number(p, 0, 4);
    p = put_number(p, 54 + 4 * count, 4);
    p = put_number(p, 40, 4);
    p = put_number(p, im->width, 4);
    p = put_number(p, im->height, 4);
    p = put_number(p, 1, 2);
    p = put_number(p, count ? 8 : 24, 2);
    p = put_number(p, 0, 4);
    p = put_number(p, size * im->height, 4);
    p = put_number(p, 2835, 4);
    p = put_number(p, 2835, 4);
    p = put_number(p, count, 4);
    put_number(p, 0, 4);
    good = fwrite(head, 1, 54, f) == 54;
    for (int i = 0; i < count; i++) {
        char color[4];
        *put_color(s, color, s->colors[i]) = 0;
        good = good && fwrite(color, 1, 4, f) == 4;
    }
    for (int y = im->height - 1; y >= 0 && good; y--) {    /* the lowest row comes first */
        const char *from = im->dots + y * im->width;
        char *to = row;
        if (count) {
            for (int i = im->width; i > 0; i--) {
                *to++ = s->known[*from++ + 9841] - 1;
            }
        } else {
            for (int i = im->width; i > 0; i--) {
                to = put_color(s, to, *from++);
            }
        }
        good = fwrite(row, 1, size, f) == size;
    }
    free(row);
    free(s);
    return good ? 1 : errno ? errno : E_DISKFULL;
}

static int write_pic(const struct image *im, FILE *f)
{
    struct image_colors c;
    int size = 6 + (im->width + 2) / 3 * im->height;
    char *file = malloc(size);
    int result;
    if (file == NULL) {
        return E_NOMEM;
    }
    memcpy(file, "PIC\u{1}", 4);
    file[4] = im->width;
    file[5] = im->height;
    image_paint(&c);
    result = image_dots(im, &c, IMAGE_PATTERN, file + 6);
    if (result == 1 && fwrite(file, 1, size, f) != size) {
        result = errno ? errno : E_DISKFULL;
    }
    free(file);
    return result;
}

/* The old file stays until the new one is complete. */
int image_save(const struct image *im, const char *path)
{
    char spare[PATH_MAX];
    int error = tool_sparename(path, spare);
    FILE *f;
    int result;
    if (error < 0) {
        return error;
    }
    f = fopen(spare, "w");
    if (f == NULL) {
        return errno;
    }
    result = stricmp(path_extension(path), ".PIC") == 0 ? write_pic(im, f) : write_bmp(im, f);
    if (fclose(f) != 0 && result == 1) {
        result = errno ? errno : E_DISKFULL;
    }
    if (result == 1) {
        error = dos_replace(spare, path);
        result = error < 0 ? error : 1;
    }
    if (result != 1) {
        dos_delete(spare);
    }
    return result;
}
