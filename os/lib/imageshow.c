/* imageshow.c - a picture on the whole screen: 19,683 colours with 243 x 162 pixels, or 648 x 486 with 27 chosen ones. */
#include <image.h>
#include <graph.h>
#include <conio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <sys.h>

/* The pixels of the first mode are a little narrower than high, 8 to 9. */
static int show_colors(struct image *im)
{
    int width = (im->width * 9 + 4) / 8;
    int height = im->height;
    int x;
    int y;
    int result;
    image_fit(&width, &height, GR_WIDTH, GR_HEIGHT);
    result = image_resize(im, width, height);
    if (result != 1) {
        return result;
    }
    result = gr_open();
    if (result < 0) {                      /* another program has the graphics */
        return result;
    }
    x = (GR_WIDTH - width) / 2;
    y = (GR_HEIGHT - height) / 2;
    for (int i = 0; i < height; i++) {
        memcpy(gr_address(x, y + i), im->dots + i * width, width);
    }
    return 1;
}

static int show_fine(struct image *im)
{
    struct image_colors c;
    int width = im->width;
    int height = im->height;
    int row;
    char *dots;
    int result;
    image_fit(&width, &height, GR_FINE_WIDTH, GR_FINE_HEIGHT);
    result = image_resize(im, width, height);
    if (result == 1) {
        result = image_choose(&c, im, 26);         /* one is left for the black around it */
    }
    if (result != 1) {
        return result;
    }
    row = (width + 2) / 3;
    dots = malloc(row * height);
    if (dots == NULL) {
        return E_NOMEM;
    }
    for (int i = 0; i < c.count; i++) {
        c.pens[i] = i - 12;
    }
    result = image_dots(im, &c, IMAGE_SPREAD, dots);
    if (result == 1) {
        result = gr_openfine();
        result = result < 0 ? result : 1;
    }
    if (result == 1) {
        int x = (GR_FINE_WIDTH - width) / 6 * 3;
        int y = (GR_FINE_HEIGHT - height) / 2;
        gr_clear(-13);
        gr_palette(-13, GR_BLACK);
        for (int i = 0; i < c.count; i++) {
            gr_palette(c.pens[i], c.values[i]);
        }
        for (int i = 0; i < height; i++) {
            char *to = gr_address(x, y + i);
            memcpy(to, dots + i * row, row);
            if (width % 3) {               /* 0 in the rest of the last tryte is a colour, too */
                to[row - 1] += width % 3 == 1 ? -13 * 756 : -13 * 729;
            }
        }
    }
    free(dots);
    return result;
}

int image_show(const struct image *im)
{
    int fine = 0;
    int result = 1;
    for (;;) {
        struct image work;
        int key;
        int next = image_copy(&work, im);
        if (next == 1) {
            next = fine ? show_fine(&work) : show_colors(&work);
        }
        image_free(&work);
        if (next != 1) {
            result = next;
            break;
        }
        key = con_key();
        if (toupper(KEY_CHAR(key)) != 'S') {
            break;
        }
        fine = !fine;
    }
    gr_close();
    return result;
}
