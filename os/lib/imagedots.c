/* imagedots.c - pictures with few colours: which ones, and how dots of them are mixed. */
#include <image.h>
#include <stdlib.h>
#include <string.h>
#include <limits.h>
#include <sys.h>

#define BLUE3  13                          /* the parts of a pixel, see imagework.c */
#define GREEN3 351
#define RED3   9477
#define FOUR   0t001111001111001111        /* the lower four trits of each lane */

/* In a square of 4 x 4 the places get their turn in this order. */
static const char order[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

/* A pen of text and fine graphics as a pixel: each trit is a part, full, half or off. */
static int look_of(int pen)
{
    int red = pen >> 2;
    int two = pen >> 1;
    return 13 * (729 * red + 27 * (two - 3 * red) + pen - 3 * two);
}

/* --- which colours --- */

void image_standard(struct image_colors *c)
{
    c->count = 27;
    c->cube = 1;
    for (int i = 0; i < 27; i++) {
        c->pens[i] = i - 13;
        c->values[i] = look_of(i - 13);
    }
    for (int i = -364; i <= 364; i++) {
        int red = i >> 4;                  /* two trits for each part: from 3 or -3 upwards it is the full one */
        int green = (i >> 2) - (red << 2);
        int blue = i - ((i >> 2) << 2);
        c->near[i + 364] = 9 * (red > 2 ? 1 : red < -2 ? -1 : 0) + 3 * (green > 2 ? 1 : green < -2 ? -1 : 0) + (blue > 2 ? 1 : blue < -2 ? -1 : 0) + 13;
    }
}

/* WIN has mixed six of the 27 colours anew for its windows. The nearest other one stands for each of them. */
void image_paint(struct image_colors *c)
{
    static const char allowed[27] = {
        BLACK, DARKBLUE, BLUE, DARKGREEN, DARKCYAN, LIGHTBLUE, GREEN, GREEN, CYAN, DARKRED, PURPLE, PURPLE, OLIVE, GREY,
        LIGHTBLUE, LIGHTGREEN, LIGHTGREEN, LIGHTCYAN, RED, RED, MAGENTA, ORANGE, PINK, PINK, YELLOW, CREAM, WHITE
    };
    image_standard(c);
    for (int i = 0; i < 27; i++) {
        c->pens[i] = allowed[i];
        c->values[i] = look_of(allowed[i]);
    }
}

/* Colours that look alike: a box in the room of red, green and blue, two trits for each part */
struct box { int low[3]; int high[3]; int count; };

static const int steps[3] = { 81, 9, 1 };

static void count_box(struct box *b, const int *counts, int *sides)
{
    int low[3] = { 4, 4, 4 };
    int high[3] = { -4, -4, -4 };
    b->count = 0;
    if (sides) {
        memset(sides, 0, 27 * sizeof(int));
    }
    for (int red = b->low[0]; red <= b->high[0]; red++) {
        for (int green = b->low[1]; green <= b->high[1]; green++) {
            const int *p = counts + 364 + 81 * red + 9 * green + b->low[2];
            for (int blue = b->low[2]; blue <= b->high[2]; blue++) {
                int n = *p++;
                if (n == 0) {
                    continue;
                }
                b->count += n;
                low[0] = red < low[0] ? red : low[0];
                high[0] = red > high[0] ? red : high[0];
                low[1] = green < low[1] ? green : low[1];
                high[1] = green > high[1] ? green : high[1];
                low[2] = blue < low[2] ? blue : low[2];
                high[2] = blue > high[2] ? blue : high[2];
                if (sides) {
                    sides[red + 4] += n;
                    sides[green + 13] += n;
                    sides[blue + 22] += n;
                }
            }
        }
    }
    for (int i = 0; i < 3 && b->count; i++) {
        b->low[i] = low[i];
        b->high[i] = high[i];
    }
}

/* Cuts the box in two with about as many pixels in each. */
static void cut_box(struct box *b, struct box *new, const int *counts)
{
    int sides[27];
    int side = 1;
    int cut;
    int sum = 0;
    count_box(b, counts, sides);
    for (int i = 0; i < 3; i++) {
        side = b->high[i] - b->low[i] > b->high[side] - b->low[side] ? i : side;
    }
    cut = b->low[side];
    while (cut < b->high[side] - 1 && 2 * (sum + sides[9 * side + 4 + cut]) < b->count) {
        sum += sides[9 * side + 4 + cut];
        cut++;
    }
    *new = *b;
    b->high[side] = cut;
    new->low[side] = cut + 1;
    count_box(b, counts, NULL);
    count_box(new, counts, NULL);
}

/* For each of 729 colours the one that is nearest. The eye sees green best. */
static void make_near(struct image_colors *c)
{
    int red[27];
    int green[27];
    int blue[27];
    int squares[27];
    for (int i = 0; i < 27; i++) {
        squares[i] = i * i;
    }
    for (int i = 0; i < c->count; i++) {
        red[i] = c->values[i] >> 6;
        green[i] = (c->values[i] @ GREEN3) >> 3;
        blue[i] = c->values[i] @ BLUE3;
    }
    for (int i = -364; i <= 364; i++) {
        int r = i >> 4;
        int g = 3 * ((i >> 2) - (r << 2));
        int b = 3 * (i - ((i >> 2) << 2));
        int best = INT_MAX;
        r *= 3;
        for (int k = 0; k < c->count; k++) {
            int far = 3 * squares[abs(red[k] - r)] + 5 * squares[abs(green[k] - g)] + squares[abs(blue[k] - b)];
            if (far < best) {
                best = far;
                c->near[i + 364] = k;
            }
        }
    }
}

int image_choose(struct image_colors *c, const struct image *im, int count)
{
    int *counts = calloc(4 * 729, sizeof(int));
    int *reds = counts + 729;
    int *greens = reds + 729;
    int *blues = greens + 729;
    struct box *boxes = malloc(27 * sizeof(struct box));
    int all = im->width * im->height;
    int step = all / 20000 + 1;            /* not every pixel is asked */
    if (counts == NULL || boxes == NULL) {
        free(counts);
        free(boxes);
        return E_NOMEM;
    }
    step += step % 3 == 0;
    for (int i = 0; i < all; i += step) {
        int v = im->dots[i];
        int red = v >> 6;
        int green = (v @ GREEN3) >> 3;
        int blue = v @ BLUE3;
        int cell = 364 + 81 * (red >> 1) + 9 * (green >> 1) + (blue >> 1);
        counts[cell]++;
        reds[cell] += red;
        greens[cell] += green;
        blues[cell] += blue;
    }
    count = count < 1 ? 1 : count > 27 ? 27 : count;
    for (int i = 0; i < 3; i++) {
        boxes[0].low[i] = -4;
        boxes[0].high[i] = 4;
    }
    count_box(&boxes[0], counts, NULL);
    c->count = 1;
    while (c->count < count) {
        int best = -1;
        int most = 0;
        for (int i = 0; i < c->count; i++) {
            struct box *b = &boxes[i];
            int wide = 0;
            int worth;
            for (int k = 0; k < 3; k++) {
                wide += b->high[k] - b->low[k];
            }
            worth = b->count * wide;
            if (worth > most) {
                most = worth;
                best = i;
            }
        }
        if (best < 0) {
            break;                         /* there are no more colours */
        }
        cut_box(&boxes[best], &boxes[c->count], counts);
        c->count++;
    }
    for (int i = 0; i < c->count; i++) {   /* the mean of all that is in a box */
        struct box *b = &boxes[i];
        int red = 0;
        int green = 0;
        int blue = 0;
        int n = b->count ? b->count : 1;
        for (int r = b->low[0]; r <= b->high[0]; r++) {
            for (int g = b->low[1]; g <= b->high[1]; g++) {
                for (int k = b->low[2]; k <= b->high[2]; k++) {
                    int cell = 364 + 81 * r + 9 * g + k;
                    red += reds[cell];
                    green += greens[cell];
                    blue += blues[cell];
                }
            }
        }
        red = (red + (red < 0 ? -n : n) / 2) / n;
        green = (green + (green < 0 ? -n : n) / 2) / n;
        blue = (blue + (blue < 0 ? -n : n) / 2) / n;
        c->values[i] = 729 * red + 27 * green + blue;
        c->pens[i] = i - 13;
    }
    c->cube = 0;
    free(counts);
    free(boxes);
    make_near(c);
    return 1;
}

/* --- mixing --- */

struct mixing {
    const struct image_colors *c;
    int how;
    int width;
    char *row;                             /* the numbers of the colours of one row */
    char *levels;                          /* 16 places, 27 values, for red, green and blue */
    int *now;                              /* what the rows above have left over, 9 times, in lanes */
    int *next;
    int *lanes;                            /* how each colour looks, in lanes */
    int *parts;                            /* -39 to 39 for each part: cut to -13 to 13, in its lane */
};

static void end_mixing(struct mixing *m)
{
    free(m->row);
    free(m->levels);
    free(m->now);
    free(m->next);
    free(m->lanes);
    free(m->parts);
}

static int begin_mixing(struct mixing *m, const struct image *im, const struct image_colors *c, int how)
{
    memset(m, 0, sizeof(struct mixing));
    m->c = c;
    m->how = how;
    m->width = im->width;
    m->row = malloc(im->width + 2);
    if (how == IMAGE_SPREAD) {
        m->now = calloc(im->width + 2, sizeof(int));
        m->next = calloc(im->width + 2, sizeof(int));
        m->lanes = malloc(27 * sizeof(int));
        m->parts = malloc(3 * 79 * sizeof(int));
        if (m->now && m->next && m->lanes && m->parts && m->row) {
            for (int i = 0; i < c->count; i++) {
                int v = c->values[i];
                m->lanes[i] = (v @ BLUE3) + ((v @ GREEN3) << 3) + ((v @ RED3) << 6);
            }
            for (int i = 0; i < 79; i++) {
                int v = i < 26 ? -13 : i > 52 ? 13 : i - 39;
                m->parts[i] = v << 12;
                m->parts[i + 79] = v << 6;
                m->parts[i + 158] = v;
            }
            return 1;
        }
    } else {
        m->levels = malloc(16 * 81);
        if (m->levels && m->row) {
            for (int place = 0; place < 16; place++) {
                int turn = how == IMAGE_PATTERN ? order[place] : -1;
                char *to = m->levels + 81 * place;
                for (int v = 0; v < 27; v++) {
                    int level;
                    if (c->cube) {         /* off, half or full. Colour 0 is black */
                        level = (32 * v + 13 * (turn < 0 ? 16 : 2 * turn + 1)) / 416;
                    } else {               /* one of nine values */
                        level = v - 13 + (turn < 0 ? 0 : (9 * (2 * turn - 15)) / 32);
                        level = (level < -13 ? -13 : level > 13 ? 13 : level) >> 1;
                    }
                    to[v] = c->cube ? 9 * level : 81 * level;
                    to[v + 27] = c->cube ? 3 * level : 9 * level;
                    to[v + 54] = level;
                }
            }
            return 1;
        }
    }
    end_mixing(m);
    return E_NOMEM;
}

/* Every pixel takes the nearest colour, and what is wrong with it then goes to the neighbours that come later: three ninths
   to the right, two, three and one ninth to the row below. */
static void spread_row(struct mixing *m, const char *from)
{
    const char *near = m->c->near + 364;
    const int *lanes = m->lanes;
    const int *parts = m->parts + 39;
    char *to = m->row;
    int *now = m->now + 1;
    int *next = m->next;
    int carried = 0;
    int below = 0;                         /* for next[1], not yet complete */
    next[0] = 0;
    for (int i = m->width; i > 0; i--) {
        int v = *from++;
        int sum = carried + *now++;
        int two;
        int high;
        int color;
        v = (v @ BLUE3) + ((v @ GREEN3) << 3) + ((v @ RED3) << 6) + ((sum >> 2) @ FOUR);
        two = v >> 6;
        high = v >> 12;
        v = parts[high] + parts[79 + two - (high << 6)] + parts[158 + v - (two << 6)];
        color = near[(((v >> 13) @ 0t11) << 4) + (((v >> 7) @ 0t11) << 2) + ((v >> 1) @ 0t11)];
        *to++ = color;
        v -= lanes[color];
        carried = v << 1;
        *next += v + v;                    /* below left */
        next++;
        *next = below + carried;
        below = v;
    }
    {
        int *keep = m->now;
        m->now = m->next;
        m->next = keep;
    }
}

static void mix_row(struct mixing *m, const char *from, int y)
{
    char *to = m->row;
    const char *first = m->levels + y % 4 * 4 * 81;
    const char *last = first + 3 * 81;
    const char *look = first;
    if (m->how == IMAGE_SPREAD) {
        spread_row(m, from);
        return;
    }
    if (m->c->cube) {
        for (int i = m->width; i > 0; i--) {
            int v = *from++;
            *to++ = look[(v >> 6) + 13] + look[((v @ GREEN3) >> 3) + 40] + look[(v @ BLUE3) + 67];
            look = look == last ? first : look + 81;
        }
        return;
    }
    for (int i = m->width; i > 0; i--) {
        int v = *from++;
        *to++ = m->c->near[364 + look[(v >> 6) + 13] + look[((v @ GREEN3) >> 3) + 40] + look[(v @ BLUE3) + 67]];
        look = look == last ? first : look + 81;
    }
}

int image_reduce(struct image *im, const struct image_colors *c, int how)
{
    struct mixing m;
    char *p = im->dots;
    if (begin_mixing(&m, im, c, how) != 1) {
        return E_NOMEM;
    }
    for (int y = 0; y < im->height; y++) {
        const char *from = m.row;
        mix_row(&m, p, y);
        for (int i = im->width; i > 0; i--) {
            *p++ = c->values[*from++];
        }
    }
    end_mixing(&m);
    return 1;
}

int image_dots(const struct image *im, const struct image_colors *c, int how, char *to)
{
    struct mixing m;
    char pens[27];
    int last = im->width % 3;
    if (begin_mixing(&m, im, c, how) != 1) {
        return E_NOMEM;
    }
    memcpy(pens, c->pens, 27);
    for (int y = 0; y < im->height; y++) {
        const char *from = m.row;
        mix_row(&m, im->dots + y * im->width, y);
        for (int i = im->width / 3; i > 0; i--) {
            int left = pens[*from++];
            int middle = pens[*from++];
            *to++ = left + (middle << 3) + (pens[*from++] << 6);
        }
        if (last) {
            int left = pens[*from++];
            *to++ = left + (last > 1 ? pens[*from] << 3 : 0);
        }
    }
    end_mixing(&m);
    return 1;
}

/* One tryte of dots as three pixels */
void __image_look(char *to, int three)
{
    for (int i = 0; i < 3; i++) {
        int rest = three >> 3;
        *to++ = look_of(three - (rest << 3));
        three = rest;
    }
}

int image_from_dots(struct image *im, const char *dots, int width, int height)
{
    int result = image_new(im, width, height);
    char *to = im->dots;
    char looks[27];
    if (result != 1) {
        return result;
    }
    for (int i = 0; i < 27; i++) {
        looks[i] = look_of(i - 13);
    }
    for (int y = 0; y < height; y++) {
        for (int x = 0; x < width; x += 3) {
            int three = *dots++;
            for (int i = 0; i < 3 && x + i < width; i++) {
                *to++ = looks[(three @ 0t111) + 13];
                three >>= 3;
            }
        }
    }
    return 1;
}
