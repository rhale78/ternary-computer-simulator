/* paint.c - the paint program. The picture is a piece of memory with three pixels in a tryte, like the screen. The tools
   draw into it, and the part that has changed is copied to the window. While a line or a shape is pulled out, the picture
   from before is put back at every step and the shape drawn anew. */
#include "win.h"
#include <image.h>

#define WIDTH   432
#define HEIGHT  288
#define ROW     (WIDTH / 3)            /* trytes */
#define LEFT    57                     /* of the picture in the window */
#define TOP     3
#define HEADER  6                      /* trytes in a file before the picture: P I C, version, width, height */
#define COLORS  21
#define SWATCH  20

enum { T_BRUSH, T_LINE, T_BOX, T_BLOCK, T_ELLIPSE, T_DISC, T_POUR, T_RUBBER, TOOLS };
static const char *tool_names[TOOLS] = { "Brush", "Line", "Box", "Filled box", "Ellipse", "Filled ellipse", "Fill", "Rubber" };

/* All colours of fine graphics but the six that WIN has mixed anew for itself. */
static const char palette[COLORS] = {
    BLACK, GREY, WHITE, -4, RED, 9, 8, 12, YELLOW, -1, -10, GREEN, 3, 4, CYAN, -9, -12, BLUE, 1, -3, MAGENTA
};

/* Half the width of each row of the four brushes */
static const char sizes[4] = { 1, 3, 5, 9 };
static const char brushes[4][9] = { { 0 }, { 1, 1, 1 }, { 1, 2, 2, 2, 1 }, { 2, 3, 4, 4, 4, 4, 4, 3, 2 } };

struct painting {
    char *file;                        /* the header, then the pixels */
    char *pixels;
    char *before;                      /* for undo, and while a shape is pulled out */
    int undo;                          /* there is something to take back */
    int cutting;                       /* the next frame that is pulled says what stays */
    int tool;
    int color;
    int size;
    int drawing;
    int from_x;
    int from_y;
    int last_x;
    int last_y;
    struct rect drawn;                 /* where the shape is that will be taken back */
    int changed;
    char path[PATH_MAX];
};

enum { P_NEW = 1, P_OPEN, P_SAVE, P_SAVE_AS, P_CLOSE, P_UNDO, P_CLEAR, P_TOOL = 20, P_SIZE = 40,
       P_CHANGE = 60, P_BRIGHTER = P_CHANGE, P_DARKER, P_MORE, P_LESS, P_INVERT, P_GREY, P_BLUR, P_SHARPEN, P_EDGES, P_RIGHT, P_LEFT,
       P_MIRROR, P_FLIP, P_PERCENT, P_COLORS, P_CUT };

static const struct entry file_entries[] = {
    { "&New", NULL, 0, P_NEW },
    { "&Open\u{2026}", "Ctrl+O", KEYS('O', MOD_CTRL), P_OPEN },
    { "&Save", "Ctrl+S", KEYS('S', MOD_CTRL), P_SAVE },
    { "Save &as\u{2026}", NULL, 0, P_SAVE_AS },
    { "-", NULL, 0, 0 },
    { "&Close", "Alt+F12", 0, P_CLOSE },
    { NULL, NULL, 0, 0 }
};
static const struct entry edit_entries[] = {
    { "&Undo", "Ctrl+Z", KEYS('Z', MOD_CTRL), P_UNDO },
    { "&Clear the picture", NULL, 0, P_CLEAR },
    { NULL, NULL, 0, 0 }
};
static const struct entry tool_entries[] = {
    { "&Brush", "B", 0, P_TOOL + T_BRUSH }, { "&Line", "L", 0, P_TOOL + T_LINE },
    { "B&ox", "O", 0, P_TOOL + T_BOX }, { "Fille&d box", "D", 0, P_TOOL + T_BLOCK },
    { "&Ellipse", "E", 0, P_TOOL + T_ELLIPSE }, { "Filled ell&ipse", "I", 0, P_TOOL + T_DISC },
    { "&Fill", "F", 0, P_TOOL + T_POUR }, { "&Rubber", "R", 0, P_TOOL + T_RUBBER },
    { "-", NULL, 0, 0 },
    { "&1 pixel", "1", 0, P_SIZE }, { "&3 pixels", "3", 0, P_SIZE + 1 }, { "&5 pixels", "5", 0, P_SIZE + 2 },
    { "&9 pixels", "9", 0, P_SIZE + 3 },
    { NULL, NULL, 0, 0 }
};
/* 2026-12-26: new. The work is done by image.h, as in VIEW and IMAGE. */
static const struct entry picture_entries[] = {
    { "&Brighter", NULL, 0, P_BRIGHTER }, { "&Darker", NULL, 0, P_DARKER },
    { "M&ore contrast", NULL, 0, P_MORE }, { "&Less contrast", NULL, 0, P_LESS },
    { "&Invert", NULL, 0, P_INVERT }, { "&Grey", NULL, 0, P_GREY },
    { "-", NULL, 0, 0 },
    { "Bl&ur", NULL, 0, P_BLUR }, { "S&harpen", NULL, 0, P_SHARPEN }, { "&Edges", NULL, 0, P_EDGES },
    { "-", NULL, 0, 0 },
    { "&Right turn", NULL, 0, P_RIGHT }, { "Le&ft turn", NULL, 0, P_LEFT },
    { "&Mirror", NULL, 0, P_MIRROR }, { "U&pside down", NULL, 0, P_FLIP },
    { "-", NULL, 0, 0 },
    { "&Size\u{2026}", NULL, 0, P_PERCENT }, { "Fe&wer colours\u{2026}", NULL, 0, P_COLORS }, { "&Cut out\u{2026}", NULL, 0, P_CUT },
    { NULL, NULL, 0, 0 }
};
static const struct menu menus[] = {
    { "&File", file_entries }, { "&Edit", edit_entries }, { "&Tools", tool_entries }, { "&Picture", picture_entries }, { NULL, NULL }
};

/* --- pixels ------------------------------------------------------------------------------------------------------------- */

/* A colour is three trits, so `>> 3` steps from one pixel of a tryte to the next, and rounding leaves the lowest. */
static int pixel(const char *pixels, int x, int y)
{
    int three = pixels[y * ROW + x / 3];
    for (int i = x % 3; i > 0; i--) {
        three >>= 3;
    }
    return three - (three >> 3 << 3);
}

static void put(char *at, int which, int color)
{
    int three = *at;
    int old = which == 0 ? three : three >> (which == 1 ? 3 : 6);
    old -= old >> 3 << 3;
    *at = three + (which == 0 ? color - old : (color - old) * (which == 1 ? 27 : 729));
}

/* A row of pixels from x to the one before `end`. Everything is drawn with it. */
static void row_of(char *pixels, int x, int end, int y, int color)
{
    char *at;
    x = x < 0 ? 0 : x;
    end = end > WIDTH ? WIDTH : end;
    if (y < 0 || y >= HEIGHT || x >= end) {
        return;
    }
    at = pixels + y * ROW + x / 3;
    for (; x % 3 && x < end; x++) {
        put(at, x % 3, color);
        at += x % 3 == 2;
    }
    if (end - x >= 3) {
        memset(at, color * 757, (end - x) / 3);        /* 757 = 1 + 27 + 729: the same colour three times */
        at += (end - x) / 3;
        x += (end - x) / 3 * 3;
    }
    for (; x < end; x++) {
        put(at, x % 3, color);
    }
}

static int color_of(struct painting *p)
{
    return p->tool == T_RUBBER ? WHITE : p->color;
}

static void dab(struct painting *p, int x, int y)
{
    int size = sizes[p->size];
    int top = y - size / 2;
    for (int i = 0; i < size; i++) {
        int half = brushes[p->size][i];
        row_of(p->pixels, x - half, x + half + 1, top + i, color_of(p));
    }
}

static void stroke(struct painting *p, int x, int y, int to_x, int to_y)
{
    int dx = abs(to_x - x);
    int dy = abs(to_y - y);
    int step_x = x < to_x ? 1 : -1;
    int step_y = y < to_y ? 1 : -1;
    int error = dx - dy;
    if (dx == 0 && dy > 0) {           /* straight down: the middle in whole rows, and only the ends are round */
        int half = sizes[p->size] / 2;
        for (int i = y; i != to_y; i += step_y) {
            row_of(p->pixels, x - half, x + half + 1, i, color_of(p));
        }
        dab(p, x, y);
        dab(p, x, to_y);
        return;
    }
    if (dy == 0) {                     /* straight across: one row after the other */
        int size = sizes[p->size];
        for (int i = 0; i < size; i++) {
            int half = brushes[p->size][i];
            row_of(p->pixels, (x < to_x ? x : to_x) - half, (x < to_x ? to_x : x) + half + 1, y - size / 2 + i, color_of(p));
        }
        return;
    }
    for (;;) {
        int twice = 2 * error;
        dab(p, x, y);
        if (x == to_x && y == to_y) {
            return;
        }
        if (twice > -dy) {
            error -= dy;
            x += step_x;
        }
        if (twice < dx) {
            error += dx;
            y += step_y;
        }
    }
}

static int root(int n)
{
    int r = 0;
    while ((r + 32) * (r + 32) <= n) {
        r += 32;
    }
    while ((r + 1) * (r + 1) <= n) {
        r++;
    }
    return r;
}

/* The ellipse in a rectangle, row by row. An outline joins the ends of neighbouring rows. */
static void ellipse(struct painting *p, const struct rect *r, int filled)
{
    int wide = r->right - 1 - r->left;
    int high = r->bottom - 1 - r->top;
    int before = -1;
    for (int i = 0; i <= high; i++) {
        int y = 2 * i - high;          /* twice the distance from the middle */
        int half = high ? wide * root(81 * (high * high - y * y)) / (9 * high) : wide;     /* twice, too */
        int left = r->left + (wide - half) / 2;
        int right = r->left + (wide + half) / 2;
        if (filled) {
            row_of(p->pixels, left, right + 1, r->top + i, p->color);
        } else if (before < 0) {
            stroke(p, left, r->top + i, right, r->top + i);
        } else {
            stroke(p, before, r->top + i - 1, left, r->top + i);
            stroke(p, r->left + r->right - 1 - before, r->top + i - 1, right, r->top + i);
            if (i == high) {
                stroke(p, left, r->bottom - 1, right, r->bottom - 1);
            }
        }
        before = left;
    }
}

/* --- filling -------------------------------------------------------------------------------------------------------------------- */

#define MOST_SEEDS 2000
struct seeds { int count; int lost; int at[MOST_SEEDS]; };

/* The end of a run of this colour. Whole trytes go by quickly. */
static int run_end(const char *pixels, int x, int y, int color, int most)
{
    while (x < most && pixel(pixels, x, y) == color) {
        x++;
        if (x % 3 == 0 && x + 3 <= most) {
            x += 3 * win_run(pixels + y * ROW + x / 3, color * 757, (most - x) / 3);
        }
    }
    return x;
}

/* Notes a place in every run of the old colour that touches the row between `from` and `end`. */
static void seed_row(struct painting *p, struct seeds *s, int from, int end, int y, int old)
{
    int x = from;
    if (y < 0 || y >= HEIGHT) {
        return;
    }
    while (x < end) {
        if (pixel(p->pixels, x, y) == old) {
            if (s->count < MOST_SEEDS) {
                s->at[s->count++] = y * WIDTH + x;
            } else {
                s->lost = 1;
            }
            x = run_end(p->pixels, x, y, old, end);
        } else {
            x++;
            if (x % 3 == 0 && x + 3 <= end) {
                x += 3 * win_run(p->pixels + y * ROW + x / 3, p->color * 757, (end - x) / 3);
            }
        }
    }
}

static void pour(struct window *w, int x, int y)
{
    struct painting *p = w->data;
    int old = pixel(p->pixels, x, y);
    struct seeds *s;
    if (old == p->color) {
        return;
    }
    s = malloc(sizeof(struct seeds));
    if (s == NULL) {
        problem("Fill", E_NOMEM);
        return;
    }
    s->count = 1;
    s->lost = 0;
    s->at[0] = y * WIDTH + x;
    while (s->count) {
        int end;
        y = s->at[--s->count];
        x = y % WIDTH;
        y /= WIDTH;
        if (pixel(p->pixels, x, y) != old) {
            continue;
        }
        end = run_end(p->pixels, x, y, old, WIDTH);
        while (x > 0 && pixel(p->pixels, x - 1, y) == old) {
            x--;
        }
        row_of(p->pixels, x, end, y, p->color);
        seed_row(p, s, x, end, y - 1, old);
        seed_row(p, s, x, end, y + 1, old);
    }
    if (s->lost) {
        message(I_NOTICE, "Fill", "This shape is too fine to be filled at once. Fill again where something is left.", "&OK");
    }
    free(s);
}

/* --- the window -------------------------------------------------------------------------------------------------------------------- */

static void show_part(struct window *w, const struct rect *r)
{
    window_part(w, LEFT + r->left, TOP + r->top, r->right - r->left, r->bottom - r->top);
}

static void show_all(struct window *w)
{
    window_part(w, LEFT, TOP, WIDTH, HEIGHT);
}

static void name_window(struct window *w)
{
    struct painting *p = w->data;
    char title[60];
    snprintf(title, sizeof(title), "%s%s", p->path[0] ? path_name(p->path) : "Paint", p->changed ? " (changed)" : "");
    window_title(w, title);
}

static void set_changed(struct window *w, int changed)
{
    struct painting *p = w->data;
    if (p->changed != changed) {
        p->changed = changed;
        name_window(w);
    }
}

/* The picture as it is now can be brought back. */
static void remember(struct painting *p)
{
    memcpy(p->before, p->pixels, ROW * HEIGHT);
    p->undo = 1;
}

/* Two pictures change places, so a second undo brings the change again. */
static void undo(struct window *w)
{
    struct painting *p = w->data;
    int *a = (int *)p->pixels;
    int *b = (int *)p->before;
    if (!p->undo) {
        return;
    }
    for (int i = ROW * HEIGHT / 2; i > 0; i--) {
        int keep = *a;
        *a++ = *b;
        *b++ = keep;
    }
    set_changed(w, 1);
    show_all(w);
}

static void choose_tool(struct window *w, int tool)
{
    ((struct painting *)w->data)->tool = tool;
    window_part(w, 0, 0, LEFT, w->height);
}

static void choose_size(struct window *w, int size)
{
    ((struct painting *)w->data)->size = size;
    window_part(w, 0, 0, LEFT, w->height);
}

static void paint_tools(struct window *w)
{
    struct painting *p = w->data;
    int y = TOP + HEIGHT + 7;
    for (int i = 0; i < TOOLS; i++) {
        int x = 3 + i % 2 * 26;
        int top = 3 + i / 2 * 26;
        d_button(x, top, 25, 25, i == p->tool);
        if (i == p->tool) {
            d_fill(x + 2, top + 2, 21, 21, C_LIGHT);
        }
        d_picture(x + 3, top + 6, &win_small[S_BRUSH + i]);
    }
    for (int i = 0; i < 4; i++) {
        int top = 118 + i * 19;
        d_fill(3, top, 51, 18, i == p->size ? C_LIGHT : C_FACE);
        d_box(3, top, 51, 18, i == p->size ? C_INK : C_SHADE);
        d_fill(9, top + 9 - sizes[i] / 2, 39, sizes[i], C_INK);
    }
    d_box(3, y, 51, SWATCH, C_INK);
    d_fill(4, y + 1, 49, SWATCH - 2, p->color);
    for (int i = 0; i < COLORS; i++) {
        d_box(LEFT + i * SWATCH, y, SWATCH, SWATCH, palette[i] == p->color ? C_INK : C_SHADE);
        d_fill(LEFT + i * SWATCH + 1, y + 1, SWATCH - 2, SWATCH - 2, palette[i]);
        if (palette[i] == p->color) {
            d_box(LEFT + i * SWATCH + 1, y + 1, SWATCH - 2, SWATCH - 2, C_LIGHT);
        }
    }
}

static void paint_all(struct window *w)
{
    struct painting *p = w->data;
    d_box(LEFT - 1, TOP - 1, WIDTH + 2, HEIGHT + 2, C_INK);
    if (is_visible(LEFT, TOP, WIDTH, HEIGHT)) {
        d_bitmap(LEFT, TOP, WIDTH, HEIGHT, p->pixels);
    }
    if (is_visible(0, 0, LEFT - 1, w->height) || is_visible(0, TOP + HEIGHT + 1, w->width, 40)) {
        paint_tools(w);
        d_text(3, 200, tool_names[p->tool], C_INK);
    }
}

/* --- drawing with the mouse ------------------------------------------------------------------------------------------------------------ */

static void grow(struct rect *r, int by)
{
    struct rect all;
    set_rect(&all, 0, 0, WIDTH, HEIGHT);
    r->left -= by;
    r->top -= by;
    r->right += by;
    r->bottom += by;
    cut(r, &all);
}

static void between(struct rect *r, int x, int y, int to_x, int to_y)
{
    r->left = x < to_x ? x : to_x;
    r->right = (x < to_x ? to_x : x) + 1;
    r->top = y < to_y ? y : to_y;
    r->bottom = (y < to_y ? to_y : y) + 1;
}

static void put_back(struct painting *p, const struct rect *r)
{
    int from = r->left / 3;
    int count = (r->right + 2) / 3 - from;
    for (int y = r->top; y < r->bottom; y++) {
        memcpy(p->pixels + y * ROW + from, p->before + y * ROW + from, count);
    }
}

static void draw_shape(struct window *w, int x, int y)
{
    struct painting *p = w->data;
    struct rect r;
    if (p->drawn.right > p->drawn.left) {
        put_back(p, &p->drawn);
        show_part(w, &p->drawn);
    }
    between(&r, p->from_x, p->from_y, x, y);
    switch (p->cutting ? T_BOX : p->tool) {
    case T_LINE:
        stroke(p, p->from_x, p->from_y, x, y);
        break;
    case T_BOX:
        stroke(p, r.left, r.top, r.right - 1, r.top);
        stroke(p, r.left, r.bottom - 1, r.right - 1, r.bottom - 1);
        stroke(p, r.left, r.top, r.left, r.bottom - 1);
        stroke(p, r.right - 1, r.top, r.right - 1, r.bottom - 1);
        break;
    case T_BLOCK:
        for (int i = r.top; i < r.bottom; i++) {
            row_of(p->pixels, r.left, r.right, i, p->color);
        }
        break;
    case T_ELLIPSE:
    case T_DISC:
        ellipse(p, &r, p->tool == T_DISC);
        break;
    }
    grow(&r, sizes[p->size] / 2 + 1);
    p->drawn = r;
    show_part(w, &r);
}

static void begin(struct window *w, int x, int y)
{
    struct painting *p = w->data;
    remember(p);
    if (!p->cutting) {
        set_changed(w, 1);
    }
    if (p->tool == T_POUR && !p->cutting) {
        pointer_shape(P_BUSY);
        pour(w, x, y);
        pointer_shape(P_CROSS);
        show_all(w);
        return;
    }
    p->drawing = 1;
    p->from_x = p->last_x = x;
    p->from_y = p->last_y = y;
    p->drawn.right = p->drawn.left = 0;
}

static void go_on(struct window *w, int x, int y)
{
    struct painting *p = w->data;
    if (!p->cutting && (p->tool == T_BRUSH || p->tool == T_RUBBER)) {
        struct rect r;
        stroke(p, p->last_x, p->last_y, x, y);
        between(&r, p->last_x, p->last_y, x, y);
        grow(&r, sizes[p->size] / 2 + 1);
        show_part(w, &r);
    } else {
        x = x < 0 ? 0 : x >= WIDTH ? WIDTH - 1 : x;
        y = y < 0 ? 0 : y >= HEIGHT ? HEIGHT - 1 : y;
        draw_shape(w, x, y);
    }
    p->last_x = x;
    p->last_y = y;
}

static void press(struct window *w, int x, int y)
{
    struct painting *p = w->data;
    int in_x = x - LEFT;
    int in_y = y - TOP;
    if (in_x >= 0 && in_x < WIDTH && in_y >= 0 && in_y < HEIGHT) {
        begin(w, in_x, in_y);
        if (p->drawing) {
            go_on(w, in_x, in_y);
        }
    } else if (x < LEFT && y < 3 + 4 * 26) {
        choose_tool(w, y / 26 * 2 + (x >= 29));
    } else if (x < LEFT && y >= 118 && y < 118 + 4 * 19) {
        choose_size(w, (y - 118) / 19);
    } else if (in_x >= 0 && in_x < COLORS * SWATCH && y >= TOP + HEIGHT + 7 && y < TOP + HEIGHT + 7 + SWATCH) {
        p->color = palette[in_x / SWATCH];
        window_part(w, 0, TOP + HEIGHT + 7, w->width, SWATCH);
    }
}

/* --- the picture as a whole ------------------------------------------------------------------------------------------------------- */

/* The changed picture in the upper left corner, the rest white. What does not fit is cut off. */
static int put_picture(struct painting *p, const struct image *im)
{
    static struct image_colors colors;
    struct image all;
    int width = im->width < WIDTH ? im->width : WIDTH;
    int height = im->height < HEIGHT ? im->height : HEIGHT;
    int result = image_new(&all, WIDTH, HEIGHT);
    if (result != 1) {
        return result;
    }
    memset(all.dots, IMAGE_WHITE, WIDTH * HEIGHT);
    for (int y = 0; y < height; y++) {
        memcpy(all.dots + y * WIDTH, im->dots + y * im->width, width);
    }
    image_paint(&colors);
    result = image_dots(&all, &colors, IMAGE_PATTERN, p->pixels);
    image_free(&all);
    return result;
}

/* A number that the user types; 0: none */
static int ask_number(const char *title, const char *text, const char *proposal, int least, int most)
{
    char answer[8];
    int n;
    strcpy(answer, proposal);
    if (!ask_text(title, text, answer, sizeof(answer))) {
        return 0;
    }
    n = atoi(answer);
    if (n < least || n > most) {
        message(I_NOTICE, title, "This number is too small or too large.", "&OK");
        return 0;
    }
    return n;
}

static int turn(struct image *im, int how)
{
    int width;
    int height;
    int result = image_turn(im, how);
    width = im->width;
    height = im->height;
    image_fit(&width, &height, WIDTH, HEIGHT);
    return result == 1 ? image_resize(im, width, height) : result;
}

static int do_change(struct image *im, int id, int number)
{
    static struct image_colors colors;
    int result = 1;
    switch (id) {
    case P_BRIGHTER: image_light(im, 4, 100); break;
    case P_DARKER:   image_light(im, -4, 100); break;
    case P_MORE:     image_light(im, 0, 150); break;
    case P_LESS:     image_light(im, 0, 67); break;
    case P_INVERT:   image_invert(im); break;
    case P_GREY:     image_grey(im); break;
    case P_BLUR:     return image_blur(im);
    case P_SHARPEN:  return image_sharpen(im);
    case P_EDGES:    return image_edges(im);
    case P_RIGHT:    return turn(im, IMAGE_RIGHT);
    case P_LEFT:     return turn(im, IMAGE_LEFT);
    case P_MIRROR:   return image_turn(im, IMAGE_MIRROR);
    case P_FLIP:     return image_turn(im, IMAGE_FLIP);
    case P_PERCENT:
        return image_resize(im, (WIDTH * number + 50) / 100, (HEIGHT * number + 50) / 100);
    case P_COLORS:
        result = image_choose(&colors, im, number);
        return result == 1 ? image_reduce(im, &colors, IMAGE_NEAREST) : result;
    }
    return result;
}

/* rest: what stays, or NULL */
static void change_picture(struct window *w, int id, const struct rect *rest)
{
    struct painting *p = w->data;
    struct image im;
    int number = 0;
    int result;
    if (id == P_PERCENT && (number = ask_number("Size", "Its new size in percent, 5 to 300:", "50", 5, 300)) == 0
        || id == P_COLORS && (number = ask_number("Fewer colours", "How many of them, 1 to 21:", "5", 1, 21)) == 0) {
        return;
    }
    pointer_shape(P_BUSY);
    remember(p);
    result = image_from_dots(&im, p->pixels, WIDTH, HEIGHT);
    if (result == 1) {
        result = rest ? image_crop(&im, rest->left, rest->top, rest->right - rest->left, rest->bottom - rest->top) : do_change(&im, id, number);
        if (result == 1) {
            result = put_picture(p, &im);
        }
        image_free(&im);
    }
    pointer_shape(P_ARROW);
    if (result != 1) {
        memcpy(p->pixels, p->before, ROW * HEIGHT);
        problem("Paint", result == IMAGE_LARGE ? E_INVALID : result);
        return;
    }
    set_changed(w, 1);
    show_all(w);
}

/* The frame is complete. It was only drawn to be seen. */
static void end_cut(struct window *w)
{
    struct painting *p = w->data;
    struct rect r;
    p->cutting = 0;
    memcpy(p->pixels, p->before, ROW * HEIGHT);
    between(&r, p->from_x, p->from_y, p->last_x, p->last_y);
    change_picture(w, P_CUT, &r);
}

/* --- files --------------------------------------------------------------------------------------------------------------------------------- */

static int save(struct window *w, int other_name)
{
    struct painting *p = w->data;
    char path[PATH_MAX];
    int result;
    strcpy(path, p->path);
    if ((other_name || path[0] == 0) && !choose_file("Save the picture", path, "*.PIC", 1)) {
        return 0;
    }
    p->file[0] = 'P';
    p->file[1] = 'I';
    p->file[2] = 'C';
    p->file[3] = 1;
    p->file[4] = WIDTH;
    p->file[5] = HEIGHT;
    pointer_shape(P_BUSY);
    result = save_file(path, p->file, HEADER + ROW * HEIGHT);
    pointer_shape(P_ARROW);
    if (result < 0) {
        problem(path, result);
        return 0;
    }
    strcpy(p->path, path);
    p->changed = 0;
    name_window(w);
    files_again(NULL);
    return 1;
}

static int may_go(struct window *w)
{
    struct painting *p = w->data;
    char text[80];
    int answer;
    if (!p->changed) {
        return 1;
    }
    window_raise(w);
    snprintf(text, sizeof(text), "%s was changed. Save it?", p->path[0] ? path_name(p->path) : "This picture");
    answer = message(I_QUESTION, "Paint", text, "&Save|&Don't save|&Cancel");
    return answer == 0 ? save(w, 0) : answer == 1;
}

static int read_picture(struct window *w, const char *path)
{
    struct painting *p = w->data;
    char *file;
    int length = load_file(path, &file, HEADER + ROW * HEIGHT);
    int row;
    if (length < 0 && length != E_NOMEM) {
        problem(path, length);
        return 0;
    }
    row = length >= HEADER ? (file[4] + 2) / 3 : 0;
    if (length < HEADER || file[0] != 'P' || file[1] != 'I' || file[2] != 'C' || file[3] != 1 || file[4] < 1 || file[5] < 1
        || file[4] > WIDTH || file[5] > HEIGHT || length < HEADER + row * file[5]) {
        free(file);
        message(I_PROBLEM, "Paint", length == E_NOMEM ? "This file is larger than a picture of Paint, or there is not enough memory."
                : "This is not a picture of Paint.", "&OK");
        return 0;
    }
    memset(p->pixels, WHITE * 757, ROW * HEIGHT);
    for (int y = 0; y < file[5]; y++) {
        memcpy(p->pixels + y * ROW, file + HEADER + y * row, row);
    }
    free(file);
    strcpy(p->path, path);
    p->changed = p->undo = 0;
    name_window(w);
    show_all(w);
    return 1;
}

static void open_other(struct window *w)
{
    struct painting *p = w->data;
    char path[PATH_MAX];
    strcpy(path, p->path);
    if (!choose_file("Open a picture", path, "*.PIC", 0)) {
        return;
    }
    if (p->path[0] == 0 && !p->changed) {
        read_picture(w, path);
    } else {
        paint_open(path);
    }
}

/* --- events ------------------------------------------------------------------------------------------------------------------------------------ */

static void command(struct window *w, int id)
{
    struct painting *p = w->data;
    p->cutting = 0;
    if (id == P_CUT) {
        message(I_NOTICE, "Cut out", "Pull a frame around the part that stays. It goes to the upper left corner.", "&OK");
        p->cutting = 1;
        return;
    }
    if (id >= P_CHANGE) {
        change_picture(w, id, NULL);
        return;
    }
    if (id >= P_SIZE) {
        choose_size(w, id - P_SIZE);
        return;
    }
    if (id >= P_TOOL) {
        choose_tool(w, id - P_TOOL);
        return;
    }
    switch (id) {
    case P_NEW:     paint_open(NULL); break;
    case P_OPEN:    open_other(w); break;
    case P_SAVE:    save(w, 0); break;
    case P_SAVE_AS: save(w, 1); break;
    case P_CLOSE:   window_close(w); break;
    case P_UNDO:    undo(w); break;
    case P_CLEAR:
        remember(p);
        memset(p->pixels, WHITE * 757, ROW * HEIGHT);
        set_changed(w, 1);
        show_all(w);
        break;
    }
}

/* The letters and digits that the menu shows */
static int key(struct window *w, int k)
{
    static const char letters[] = "BLODEIFR1359";
    struct painting *p = w->data;
    const char *at = KEY_CHAR(k) > ' ' && !HAS_CTRL(k) ? strchr(letters, toupper(KEY_CHAR(k))) : NULL;
    int color = 0;
    if (at) {
        int number = at - letters;
        command(w, number < TOOLS ? P_TOOL + number : P_SIZE + number - TOOLS);
        return 1;
    }
    if (KEY_CODE(k) != KEY_LEFT && KEY_CODE(k) != KEY_RIGHT) {
        return 0;
    }
    while (color < COLORS - 1 && palette[color] != p->color) {
        color++;
    }
    p->color = palette[(color + (KEY_CODE(k) == KEY_LEFT ? COLORS - 1 : 1)) % COLORS];
    window_part(w, 0, TOP + HEIGHT + 7, w->width, SWATCH);
    return 1;
}

static int paint_run(struct window *w, int what, int a, int b)
{
    struct painting *p = w->data;
    int inside_picture = a >= LEFT && a < LEFT + WIDTH && b >= TOP && b < TOP + HEIGHT;
    switch (what) {
    case W_PAINT:
        paint_all(w);
        break;
    case W_KEY:
        return key(w, a);
    case W_DOWN:
    case W_DOUBLE:
        press(w, a, b);
        break;
    case W_DRAG:
    case W_UP:
        if (p->drawing && (a - LEFT != p->last_x || b - TOP != p->last_y)) {
            go_on(w, a - LEFT, b - TOP);
        }
        if (p->drawing && what == W_UP && p->cutting) {
            end_cut(w);
        }
        p->drawing = p->drawing && what == W_DRAG;
        break;
    case W_RIGHT:                      /* takes a colour from the picture */
        if (inside_picture) {
            p->color = pixel(p->pixels, a - LEFT, b - TOP);
            window_part(w, 0, TOP + HEIGHT + 7, w->width, SWATCH);
        }
        break;
    case W_MOVE:
        return inside_picture ? P_CROSS : P_ARROW;
    case W_COMMAND:
        command(w, a);
        break;
    case W_STATE:
        return a >= P_CHANGE ? 0 : a >= P_SIZE ? a - P_SIZE == p->size : a >= P_TOOL ? a - P_TOOL == p->tool : a == P_UNDO && !p->undo ? -1 : 0;
    case W_CLOSE:
        return !may_go(w);
    case W_GONE:
        free(p->file);
        free(p->before);
        free(p);
        break;
    }
    return 0;
}

void paint_open(const char *path)
{
    struct painting *p = calloc(1, sizeof(struct painting));
    struct window *w;
    if (p) {
        p->file = malloc(HEADER + ROW * HEIGHT);
        p->before = malloc(ROW * HEIGHT);
    }
    if (p == NULL || p->file == NULL || p->before == NULL) {
        if (p) {
            free(p->file);
            free(p->before);
            free(p);
        }
        problem("Paint", E_NOMEM);
        return;
    }
    p->pixels = p->file + HEADER;
    memset(p->pixels, WHITE * 757, ROW * HEIGHT);
    p->color = BLACK;
    p->size = 1;
    w = window_open("Paint", I_PAINT, 0, LEFT + WIDTH + 3, TOP + HEIGHT + SWATCH + 13, paint_run, p);
    if (w == NULL) {
        free(p->file);
        free(p->before);
        free(p);
        return;
    }
    window_menus(w, menus);
    if (path && !read_picture(w, path)) {
        window_drop(w);
    }
}
