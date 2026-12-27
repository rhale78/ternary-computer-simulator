/* imagework.c - changes pictures.

   Three trits for each part of a colour make the work short. In a word of 18 trits each part gets a lane of six, so one
   addition adds red, green and blue at once, also when some are negative: in balanced ternary nothing is ever borrowed from
   the next lane. A lane holds -364 to 364, and that is 28 times a full colour. To divide by 9 means to cut two trits, which
   rounds to the nearest. A shift does that for all three lanes, and `@`, the product trit by trit, takes away what has come
   from the next lane. The weights of a filter are trits, too: x @ 0t111111111111111111 is x, x @ -that is -x, x @ 0 is 0. */
#include <image.h>
#include <stdlib.h>
#include <string.h>
#include <sys.h>

#define ALL    193710244                   /* a one in each of the 18 trits */
#define BLUE3  13                          /* 0t111, 0t111000 and 0t111000000: the parts of a pixel */
#define GREEN3 351
#define RED3   9477

/* A pixel as lanes, and lanes whose upper trits are 0 as a pixel */
#define LANES(p) (((p) @ BLUE3) + (((p) @ GREEN3) << 3) + (((p) @ RED3) << 6))
/* The ninth part of each lane as a pixel */
#define NINTH(w) ((((w) >> 2) @ BLUE3) + (((w) >> 5) @ GREEN3) + (((w) >> 8) @ RED3))

/* --- pixel by pixel --- */

void image_light(struct image *im, int more, int contrast)
{
    char blue[27];
    char green[27];
    char red[27];
    char *p = im->dots;
    for (int i = 0; i < 27; i++) {
        int v = (i - 13) * contrast;
        v = (v < 0 ? v - 50 : v + 50) / 100 + more;
        v = v < -13 ? -13 : v > 13 ? 13 : v;
        blue[i] = v;
        green[i] = 27 * v;
        red[i] = 729 * v;
    }
    for (int i = im->width * im->height; i > 0; i--) {
        int v = *p;
        *p++ = red[(v >> 6) + 13] + green[((v @ GREEN3) >> 3) + 13] + blue[(v @ BLUE3) + 13];
    }
}

/* The other way round is minus: for two pixels at once */
void image_invert(struct image *im)
{
    int count = im->width * im->height;
    int *p = (int *)im->dots;
    for (int i = count / 2; i > 0; i--) {
        *p = -*p;
        p++;
    }
    if (count % 2) {
        im->dots[count - 1] = -im->dots[count - 1];
    }
}

/* As bright as the eye sees it: 3 parts red, 5 green, 1 blue. Together 9, so two trits are cut. */
void image_grey(struct image *im)
{
    char *p = im->dots;
    for (int i = im->width * im->height; i > 0; i--) {
        int v = *p;
        int red = v >> 6;
        int green = (v @ GREEN3) >> 3;
        int grey = ((red << 1) + (green << 2) - (green << 1) - green + (v @ BLUE3)) >> 2;
        *p++ = grey + (grey << 3) + (grey << 6);
    }
}

/* --- with the neighbours --- */

/* One row as lanes. The pixels at the edges stand there twice. */
static void widen(int *to, const char *row, int width)
{
    int v = *row;
    *to++ = LANES(v);
    for (int i = width; i > 0; i--) {
        v = *row++;
        *to++ = LANES(v);
    }
    *to = to[-1];
}

static int *rows3(int width)
{
    return malloc(3 * (width + 2) * sizeof(int));
}

int image_blur(struct image *im)
{
    int width = im->width;
    int *all = rows3(width);
    int *above = all;
    int *here = all + width + 2;
    int *below = here + width + 2;
    char *to = im->dots;
    if (all == NULL) {
        return E_NOMEM;
    }
    widen(above, to, width);
    widen(here, to, width);
    for (int y = 1; y <= im->height; y++) {
        const int *a = above;
        const int *b = here;
        const int *c = below;
        int left;
        int middle;
        widen(below, to + (y < im->height ? width : 0), width);
        left = *a++ + *b++ + *c++;             /* sums of a column */
        middle = *a++ + *b++ + *c++;
        for (int i = width; i > 0; i--) {
            int right = *a++ + *b++ + *c++;
            int sum = left + middle + right;
            left = middle;
            middle = right;
            *to++ = NINTH(sum);
        }
        a = above;
        above = here;
        here = below;
        below = (int *)a;
    }
    free(all);
    return 1;
}

/* The new pixel is center * itself + side * the four beside it + corner * the four others. side and corner are trits, center
   has three of them. table[364 + sum] is what becomes of a part. */
static int filter(struct image *im, int center, int side, int corner, const char *table)
{
    int width = im->width;
    int *all = rows3(width);
    char *green = malloc(2 * 729);
    char *red = green + 729;
    int *above = all;
    int *here = all + width + 2;
    int *below = here + width + 2;
    int nines = ALL * (center >> 2);
    int threes = ALL * ((center >> 1) - (center >> 2) * 3);
    int singles = ALL * (center - (center >> 1) * 3);
    char *to = im->dots;
    side = side * ALL;
    corner = corner * ALL;
    if (all == NULL || green == NULL) {
        free(all);
        free(green);
        return E_NOMEM;
    }
    for (int i = 0; i < 729; i++) {
        green[i] = 27 * table[i];
        red[i] = 729 * table[i];
    }
    widen(above, to, width);
    widen(here, to, width);
    for (int y = 1; y <= im->height; y++) {
        const int *a = above;
        const int *b = here;
        const int *c = below;
        int *keep = above;
        int left;                              /* above and below, one column to the left */
        int outer;
        int before;                            /* the pixel to the left */
        int now;
        widen(below, to + (y < im->height ? width : 0), width);
        left = *a++ + *c++;
        outer = *a++ + *c++;
        before = *b++;
        now = *b++;
        for (int i = width; i > 0; i--) {
            int right = *a++ + *c++;
            int next = *b++;
            int sum = (now @ singles) + ((now << 1) @ threes) + ((now << 2) @ nines) + ((before + next + outer) @ side) + ((left + right) @ corner);
            int two = sum >> 6;                /* without blue */
            int high = sum >> 12;              /* only red */
            *to++ = red[364 + high] + green[364 + two - (high << 6)] + table[364 + sum - (two << 6)];
            left = outer;
            outer = right;
            before = now;
            now = next;
        }
        above = here;
        here = below;
        below = keep;
    }
    free(all);
    free(green);
    return 1;
}

int image_sharpen(struct image *im)
{
    char table[729];
    for (int i = 0; i < 729; i++) {
        table[i] = i < 351 ? -13 : i > 377 ? 13 : i - 364;
    }
    return filter(im, 5, -1, 0, table);
}

int image_edges(struct image *im)
{
    char table[729];
    for (int i = 0; i < 729; i++) {
        int v = abs(i - 364) / 2;
        table[i] = v > 26 ? 13 : v - 13;
    }
    return filter(im, 8, -1, -1, table);
}

/* --- other sizes and places --- */

int image_turn(struct image *im, int how)
{
    int width = im->width;
    int height = im->height;
    int count = width * height;
    char *new;
    char *to;
    if (how == IMAGE_HALF) {
        char *a = im->dots;
        char *b = a + count - 1;
        while (a < b) {
            int keep = *a;
            *a++ = *b;
            *b-- = keep;
        }
        return 1;
    }
    if (how == IMAGE_MIRROR) {
        for (int y = 0; y < height; y++) {
            char *a = im->dots + y * width;
            char *b = a + width - 1;
            while (a < b) {
                int keep = *a;
                *a++ = *b;
                *b-- = keep;
            }
        }
        return 1;
    }
    new = malloc(count);
    if (new == NULL) {
        return E_NOMEM;
    }
    to = new;
    if (how == IMAGE_FLIP) {
        for (int y = height - 1; y >= 0; y--) {
            memcpy(to, im->dots + y * width, width);
            to += width;
        }
    } else {
        for (int x = 0; x < width; x++) {
            const char *from = im->dots + (how == IMAGE_RIGHT ? count - width + x : width - 1 - x);
            int step = how == IMAGE_RIGHT ? -width : width;
            for (int i = height; i > 0; i--) {
                *to++ = *from;
                from += step;
            }
        }
        im->width = height;
        im->height = width;
    }
    free(im->dots);
    im->dots = new;
    return 1;
}

/* Three places for each of the `new` pixels, evenly over `old` of them. */
static void places(int *to, int old, int new)
{
    int all = 6 * new;
    int place = old / all;
    int rest = old % all;
    int step = 2 * old / all;
    int more = 2 * old % all;
    for (int i = 3 * new; i > 0; i--) {
        *to++ = place;
        place += step;
        rest += more;
        if (rest >= all) {
            rest -= all;
            place++;
        }
    }
}

int image_resize(struct image *im, int width, int height)
{
    struct image new;
    int *across;
    int *down;
    int *wide;
    int *part;                             /* the row from the file, three places added for each new pixel */
    int *sum;
    int made = -1;
    char *to;
    int result;
    if (width == im->width && height == im->height) {
        return 1;
    }
    result = image_new(&new, width, height);
    if (result != 1) {
        return result;
    }
    across = malloc(3 * width * sizeof(int));
    down = malloc(3 * height * sizeof(int));
    wide = malloc((im->width + 2) * sizeof(int));
    part = malloc(width * sizeof(int));
    sum = malloc(width * sizeof(int));
    if (across && down && wide && part && sum) {
        places(across, im->width, width);
        places(down, im->height, height);
        to = new.dots;
        for (int y = 0; y < 3 * height; y++) {
            int *s = sum;
            const int *p = part;
            int first = y % 3 == 0;
            if (down[y] != made) {
                const int *at = across;
                int *q = part;
                made = down[y];
                widen(wide, im->dots + made * im->width, im->width);
                for (int i = width; i > 0; i--) {
                    int v = wide[1 + *at++];
                    v += wide[1 + *at++];
                    *q++ = v + wide[1 + *at++];
                }
            }
            if (first) {
                memcpy(sum, part, width * sizeof(int));
            } else if (y % 3 == 1) {
                for (int i = width; i > 0; i--) {
                    *s++ += *p++;
                }
            } else {
                for (int i = width; i > 0; i--) {
                    int v = *s++ + *p++;
                    *to++ = NINTH(v);
                }
            }
        }
        new.step = im->step;
        new.part = im->part;
        new.full_width = im->full_width;
        new.full_height = im->full_height;
        free(im->dots);
        *im = new;
    } else {
        image_free(&new);
        result = E_NOMEM;
    }
    free(across);
    free(down);
    free(wide);
    free(part);
    free(sum);
    return result;
}

void image_fit(int *width, int *height, int most_width, int most_height)
{
    int w = *width;
    int h = *height;
    if (w > most_width) {
        h = (h * most_width + w / 2) / w;
        w = most_width;
    }
    if (h > most_height) {
        w = (w * most_height + h / 2) / h;
        h = most_height;
    }
    *width = w < 1 ? 1 : w;
    *height = h < 1 ? 1 : h;
}

int image_crop(struct image *im, int x, int y, int width, int height)
{
    int right;
    int bottom;
    if (width < 1 || height < 1 || x >= im->width || y >= im->height) {
        return IMAGE_LARGE;
    }
    width += x < 0 ? x : 0;                /* first smaller, so that no sum runs over */
    height += y < 0 ? y : 0;
    x = x < 0 ? 0 : x;
    y = y < 0 ? 0 : y;
    if (width < 1 || height < 1) {
        return IMAGE_LARGE;
    }
    right = width < im->width - x ? x + width : im->width;
    bottom = height < im->height - y ? y + height : im->height;
    for (int i = y; i < bottom; i++) {     /* never to a place behind the one it comes from */
        memmove(im->dots + (i - y) * (right - x), im->dots + i * im->width + x, right - x);
    }
    im->width = right - x;
    im->height = bottom - y;
    return 1;
}
