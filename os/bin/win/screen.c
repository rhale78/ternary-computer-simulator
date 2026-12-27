/* screen.c - drawing, the mouse pointer and the colours of WIN.

   Everything is drawn between screen_open() and screen_shut(), in one part of the screen at a time. A part that is
   small enough is drawn in a place of the video memory that is not on the screen, and copied when it is complete:
   nobody ever sees a field without its text. Larger parts are drawn where they are, because copying them would take
   longer than the eye forgives. */
#include "win.h"

/* The video memory goes on behind the picture. Rows 684 to 758 are used for drawing out of sight. The rows between
   belong to programs with graphics of 243 x 162 on the other screens. */
#define HIDDEN_ROW  684
#define HIDDEN_ROWS 75
#define HIDDEN_MOST 45000              /* pixels */
#define SIX 14900788                   /* times a colour: this colour in six pixels */

void win_strip(int *screen, const int *colours, const int *masks, int rows, int keep);
void win_cell(int *screen, const int *mask, int ink, int paper, int rows);
void win_turn(char *screen, int trytes, int step);

extern const struct picture win_pointers[];
extern const char win_cell_latin[];
extern const char win_cell_shapes[];
extern const char win_cell_others[];
extern const int win_cell_unknown;
extern const int win_cell_masks[];
extern const int __gr_pixels[7];

static struct rect part;               /* what is being painted, on the screen */
static struct rect clip;               /* where drawing is allowed now, in the picture memory */
static struct rect outer;              /* the same before d_limit() */
static int hidden;                     /* it is drawn out of sight ... */
static int shift;                      /* ... so many rows below its place */
static int origin_x;
static int origin_y;

int cut(struct rect *r, const struct rect *by)
{
    r->left = r->left > by->left ? r->left : by->left;
    r->top = r->top > by->top ? r->top : by->top;
    r->right = r->right < by->right ? r->right : by->right;
    r->bottom = r->bottom < by->bottom ? r->bottom : by->bottom;
    return r->left < r->right && r->top < r->bottom;
}

int inside(const struct rect *r, int x, int y)
{
    return x >= r->left && x < r->right && y >= r->top && y < r->bottom;
}

void set_rect(struct rect *r, int x, int y, int width, int height)
{
    r->left = x;
    r->top = y;
    r->right = x + width;
    r->bottom = y + height;
}

int screen_start(void)
{
    int result = gr_openfine();
    if (result >= 0) {
        gr_height = HIDDEN_ROW + HIDDEN_ROWS;          /* the library may draw in the hidden rows, too */
        gr_noclip();
    }
    return result;
}

void screen_stop(void)
{
    gr_close();
}

/* --- the pointer -------------------------------------------------------------------------------------------------
   The chip has no pointer. It is drawn into the picture, and what was there before is kept in `under`, always in whole
   trytes: 7 of them are 21 pixels, enough for a pointer that begins in the middle of a tryte. */

#define UNDER_TRYTES 7
#define UNDER_ROWS   18

static const char hot_x[] = { 0, 4, 6, 6, 7, 6, 6 };       /* the point of each shape that counts */
static const char hot_y[] = { 0, 8, 9, 7, 5, 7, 6 };
static char under[UNDER_TRYTES * UNDER_ROWS];
static struct rect place;              /* what `under` holds */
static int on_show;
static int point_x = 324;
static int point_y = 243;
static int shape;

/* Copies whole trytes between the picture and `under`, only where `r` is; r lies `down` rows deeper in the memory. */
static void swap_under(const struct rect *r, int down, int save)
{
    struct rect common = place;
    int trytes;
    if (!cut(&common, r)) {
        return;
    }
    trytes = (common.right - common.left) / 3;
    for (int y = common.top; y < common.bottom; y++) {
        char *screen = gr_address(common.left, y + down);
        char *kept = under + (y - place.top) * UNDER_TRYTES + (common.left - place.left) / 3;
        if (save) {
            memcpy(kept, screen, trytes);
        } else {
            memcpy(screen, kept, trytes);
        }
    }
}

static void draw_strips(const struct picture *p, int x, int y, const struct rect *by)
{
    int first = by->top > y ? by->top - y : 0;
    int rows = (by->bottom < y + p->height ? by->bottom - y : p->height) - first;
    if (rows <= 0) {
        return;
    }
    for (int i = 0; i < p->strips; i++, x += 6) {
        int from = by->left > x ? by->left - x : 0;
        int to = by->right < x + 6 ? by->right - x : 6;
        if (from < to) {
            int skip = i * p->height + first;
            win_strip((int *)gr_address(x, y + first), p->colours + skip, p->masks + skip, rows,
                      __gr_pixels[to] - __gr_pixels[from]);
        }
    }
}

static void draw_pointer(const struct rect *r, int down)
{
    struct rect by = *r;
    int x = place.left;
    const struct picture *p = &win_pointers[3 * shape + (point_x - hot_x[shape] > 0 ? (point_x - hot_x[shape]) % 3 : 0)];
    cut(&by, &place);
    by.top += down;
    by.bottom += down;
    draw_strips(p, x, place.top + down, &by);
}

static void put_place(struct rect *r)
{
    int x = point_x - hot_x[shape];
    int y = point_y - hot_y[shape];
    x = x > 0 ? x - x % 3 : 0;
    y = y > 0 ? y : 0;
    set_rect(r, x, y, 3 * UNDER_TRYTES, UNDER_ROWS);
    r->right = r->right < GR_FINE_WIDTH ? r->right : GR_FINE_WIDTH;
    r->bottom = r->bottom < GR_FINE_HEIGHT ? r->bottom : GR_FINE_HEIGHT;
}

void pointer_hide(void)
{
    if (on_show) {
        on_show = 0;
        swap_under(&place, 0, 0);
    }
}

void pointer_show(void)
{
    if (!on_show) {
        on_show = 1;
        put_place(&place);
        swap_under(&place, 0, 1);
        draw_pointer(&place, 0);
    }
}

/* A step of the pointer: old and new place are put together out of sight and appear at once. */
static void pointer_changed(void)
{
    struct rect now;
    struct rect both = place;
    int down;
    if (!on_show) {
        return;
    }
    put_place(&now);
    both.left = now.left < both.left ? now.left : both.left;
    both.top = now.top < both.top ? now.top : both.top;
    both.right = now.right > both.right ? now.right : both.right;
    both.bottom = now.bottom > both.bottom ? now.bottom : both.bottom;
    if (both.bottom - both.top > HIDDEN_ROWS || both.right - both.left > 99) {
        pointer_hide();
        pointer_show();
        return;
    }
    gr_noclip();
    down = HIDDEN_ROW - both.top;
    gr_copy(both.left, both.top, both.right - both.left, both.bottom - both.top, both.left, HIDDEN_ROW);
    swap_under(&place, down, 0);
    place = now;
    swap_under(&place, down, 1);
    draw_pointer(&place, down);
    gr_copy(both.left, HIDDEN_ROW, both.right - both.left, both.bottom - both.top, both.left, both.top);
}

void pointer_move(int x, int y)
{
    if (x != point_x || y != point_y) {
        point_x = x;
        point_y = y;
        if (dos_picture()) {
            pointer_changed();
        }
    }
}

void pointer_shape(int now)
{
    if (now != shape) {
        if (on_show && dos_picture()) {
            pointer_hide();
            shape = now;
            pointer_show();
        } else {
            shape = now;
        }
    }
}

/* The frame that follows the mouse while a window is moved. */
void outline(const struct rect *r, int step)
{
    struct rect screen;
    struct rect in = *r;
    int trytes;
    set_rect(&screen, 0, 0, GR_FINE_WIDTH, GR_FINE_HEIGHT);
    if (!cut(&in, &screen)) {
        return;
    }
    trytes = (in.right - in.left) / 3;
    for (int i = 0; i < 2; i++) {
        if (r->top + i >= 0 && r->top + i < in.bottom) {
            win_turn(gr_address(in.left, r->top + i), trytes, step);
        }
        if (r->bottom - 1 - i < GR_FINE_HEIGHT) {
            win_turn(gr_address(in.left, r->bottom - 1 - i), trytes, step);
        }
    }
    for (int y = in.top + (r->top >= 0 ? 2 : 0); y < in.bottom - (r->bottom <= GR_FINE_HEIGHT ? 2 : 0); y++) {
        if (r->left >= 0) {
            win_turn(gr_address(r->left, y), 1, step);
        }
        if (r->right <= GR_FINE_WIDTH) {
            win_turn(gr_address(r->right - 3, y), 1, step);
        }
    }
}

/* --- the part that is painted --------------------------------------------------------------------------------------- */

static void use_clip(const struct rect *r)
{
    clip = *r;
    gr_clip(r->left, r->top, r->right - r->left, r->bottom - r->top);
}

void screen_open(const struct rect *r)
{
    int height = r->bottom - r->top;
    struct rect common = *r;
    part = *r;
    hidden = height <= HIDDEN_ROWS && height * (r->right - r->left) <= HIDDEN_MOST;
    shift = hidden ? HIDDEN_ROW - r->top : 0;
    if (!hidden && on_show && cut(&common, &place)) {
        pointer_hide();
    }
    screen_limit(r);
}

void screen_shut(void)
{
    gr_noclip();
    if (hidden) {
        if (on_show) {
            struct rect common = part;
            if (cut(&common, &place)) {        /* the pointer lies over it: it comes along */
                swap_under(&common, shift, 1);
                draw_pointer(&common, shift);
            }
        }
        gr_copy(part.left, HIDDEN_ROW, part.right - part.left, part.bottom - part.top, part.left, part.top);
    }
}

int screen_limit(const struct rect *area)
{
    struct rect r = part;
    origin_x = area->left;
    origin_y = area->top + shift;
    if (!cut(&r, area)) {
        return 0;
    }
    r.top += shift;
    r.bottom += shift;
    use_clip(&r);
    outer = clip;
    return 1;
}

int is_visible(int x, int y, int width, int height)
{
    x += origin_x;
    y += origin_y;
    return x < clip.right && x + width > clip.left && y < clip.bottom && y + height > clip.top;
}

void d_limit(int x, int y, int width, int height)
{
    struct rect r;
    set_rect(&r, x + origin_x, y + origin_y, width, height);
    if (!cut(&r, &outer)) {
        r.right = r.left;
        r.bottom = r.top;
    }
    use_clip(&r);
}

void d_free(void)
{
    use_clip(&outer);
}

/* --- shapes ------------------------------------------------------------------------------------------------------------ */

void d_fill(int x, int y, int width, int height, int color)
{
    gr_fill(x + origin_x, y + origin_y, width, height, color);
}

void d_box(int x, int y, int width, int height, int color)
{
    gr_box(x + origin_x, y + origin_y, width, height, color);
}

void d_line(int x1, int y1, int x2, int y2, int color)
{
    gr_line(x1 + origin_x, y1 + origin_y, x2 + origin_x, y2 + origin_y, color);
}

static void edges(int x, int y, int width, int height, int light, int dark)
{
    d_fill(x, y, width, 1, light);
    d_fill(x, y + 1, 1, height - 1, light);
    d_fill(x + 1, y + height - 1, width - 1, 1, dark);
    d_fill(x + width - 1, y + 1, 1, height - 2, dark);
}

void d_raised(int x, int y, int width, int height)
{
    edges(x, y, width, height, C_LIGHT, C_SHADE);
    d_fill(x + 1, y + 1, width - 2, height - 2, C_FACE);
}

void d_sunken(int x, int y, int width, int height, int color)
{
    edges(x, y, width, height, C_SHADE, C_LIGHT);
    d_fill(x + 1, y + 1, width - 2, height - 2, color);
}

/* A black line around, light from the upper left. A pressed one lies in its own shadow. */
void d_button(int x, int y, int width, int height, int down)
{
    d_box(x, y, width, height, C_INK);
    if (down) {
        d_fill(x + 1, y + 1, width - 2, height - 2, C_FACE);
        d_fill(x + 1, y + 1, width - 2, 1, C_SHADE);
        d_fill(x + 1, y + 1, 1, height - 2, C_SHADE);
    } else {
        d_raised(x + 1, y + 1, width - 2, height - 2);
    }
}

void d_picture(int x, int y, const struct picture *p)
{
    draw_strips(p, (x + origin_x) / 3 * 3, y + origin_y, &clip);
}

void d_bitmap(int x, int y, int width, int height, const char *from)
{
    gr_draw(x + origin_x, y + origin_y, width, height, from);
}

/* The desktop: r is on the screen, and its rows are copied as they are. */
void d_rows(const struct rect *r, const char *rows, int count)
{
    int trytes = (r->right - r->left) / 3;
    char *to = gr_address(r->left, r->top + shift);
    for (int y = r->top; y < r->bottom; y++) {
        memcpy(to, rows + y % count * GR_FINE_ROW + r->left / 3, trytes);
        to += GR_FINE_ROW;
    }
}

/* --- text ---------------------------------------------------------------------------------------------------------------- */

#define MOST_CODES 240
static char codes[MOST_CODES + 3];

/* Text becomes the numbers of the pieces of which its letters are made; wide letters have two. Returns the width. */
static int to_codes(const char *text, const struct font *f, int most)
{
    char *to = codes;
    const char *widths = f->letters.widths - 1;
    int width = 0;
    int c;
    while ((c = *text++) != 0 && to < codes + MOST_CODES) {
        int first;
        int second;
        int wide;
        if (c >= 32 && c < 256) {
            first = f->first[c - 32];
            second = f->second[c - 32];
        } else {
            const char *other = f->others;
            while (*other && *other != c) {
                other += 3;
            }
            first = *other ? other[1] : f->first['?' - 32];
            second = *other ? other[2] : f->second['?' - 32];
        }
        wide = widths[first] + (second ? widths[second] : 0);
        if (width + wide > most) {
            break;
        }
        width += wide;
        *to++ = first;
        if (second) {
            *to++ = second;
        }
    }
    *to = 0;
    return width;
}

static int draw_text(int x, int y, const char *text, int color, const struct font *f, int most)
{
    int width = to_codes(text, f, most);
    if (is_visible(x, y, width, LINE)) {
        gr_print(x + origin_x, y + origin_y, codes, color, GR_NONE, &f->letters);
    }
    return x + width;
}

int d_text(int x, int y, const char *text, int color)
{
    return draw_text(x, y, text, color, &win_plain, 9999);
}

int d_bold(int x, int y, const char *text, int color)
{
    return draw_text(x, y, text, color, &win_bold, 9999);
}

int text_width(const char *text)
{
    return to_codes(text, &win_plain, 9999);
}

int bold_width(const char *text)
{
    return to_codes(text, &win_bold, 9999);
}

/* How many letters lie before the place x of a text; a letter counts when more than half of it does. */
int text_fit(const char *text, int x)
{
    char letter[2];
    int count = 0;
    letter[1] = 0;
    while (*text) {
        int width;
        letter[0] = *text++;
        width = to_codes(letter, &win_plain, 9999);
        if (x < width / 2) {
            break;
        }
        x -= width;
        count++;
    }
    return count;
}

void d_text_in(int x, int y, int width, const char *text, int color)
{
    if (text_width(text) <= width) {
        d_text(x, y, text, color);
    } else if (width > 12) {
        x = draw_text(x, y, text, color, &win_plain, width - 6);
        d_text(x, y, "\u{2026}", color);
    }
}

/* A copy of the label without the mark; returns the width of what stands before the marked letter, or -1. */
static int unmark(char *to, const char *text, int size)
{
    int before = -1;
    char *start = to;
    while (*text && to < start + size - 1) {
        if (*text == '&' && before < 0) {
            *to = 0;
            before = text_width(start);
            text++;
        }
        *to++ = *text++;
    }
    *to = 0;
    return before;
}

int d_label(int x, int y, const char *text, int color)
{
    char plain[90];
    int before = unmark(plain, text, sizeof(plain));
    int next = d_text(x, y, plain, color);
    if (before >= 0) {
        char letter[2];
        letter[0] = strchr(text, '&')[1];
        letter[1] = 0;
        d_fill(x + before, y + LINE - 1, text_width(letter) - 1, 1, color);
    }
    return next;
}

int label_width(const char *text)
{
    char plain[90];
    unmark(plain, text, sizeof(plain));
    return text_width(plain);
}

int label_key(const char *text)
{
    const char *mark = strchr(text, '&');
    return mark ? toupper(mark[1]) : 0;
}

const int *cell_mask(int c)
{
    int number;
    if (c >= 32 && c < 256) {
        number = win_cell_latin[c - 32];
    } else if (c >= 0x2500 && c < 0x2600) {
        number = win_cell_shapes[c - 0x2500];
    } else {
        const char *other = win_cell_others;
        while (*other && *other != c) {
            other += 2;
        }
        number = *other ? other[1] : c < 32 ? 0 : win_cell_unknown;
    }
    return win_cell_masks + number * CELL_HEIGHT;
}

/* A row of cells as they are in the page of a terminal. x must be a multiple of 3 on the screen. Cells that are cut go
   the slow way through the library. */
void d_cells(int x, int y, const int *cells, int count)
{
    int whole;
    x += origin_x;
    y += origin_y;
    if (y >= clip.bottom || y + CELL_HEIGHT <= clip.top) {
        return;
    }
    while (count > 0 && x + CELL_WIDTH <= clip.left) {
        x += CELL_WIDTH;
        cells++;
        count--;
    }
    whole = y >= clip.top && y + CELL_HEIGHT <= clip.bottom;
    while (count > 0 && x < clip.right) {
        int cell = *cells;
        int c = (char)cell;
        int attr = cell - c >> 9;
        int ink = attr - (attr >> 3 << 3);
        int paper = (attr >> 3) - (attr >> 6 << 3);
        int style = attr >> 6;
        int run = 1;
        if (c == ' ' || c == 0) {
            while (run < count && cells[run] == cell) {
                run++;
            }
            gr_fill(x, y, run * CELL_WIDTH, CELL_HEIGHT, paper);
        } else if (whole && x >= clip.left && x + CELL_WIDTH <= clip.right) {
            win_cell((int *)gr_address(x, y), cell_mask(c), ink * SIX, paper * SIX, CELL_HEIGHT);
        } else {
            gr_stamp(x, y, CELL_WIDTH, CELL_HEIGHT, cell_mask(c), ink, paper);
        }
        if (__trit(style, 0) == 1) {
            gr_fill(x, y + CELL_HEIGHT - 1, run * CELL_WIDTH, 1, ink);
        }
        x += run * CELL_WIDTH;
        cells += run;
        count -= run;
    }
}
