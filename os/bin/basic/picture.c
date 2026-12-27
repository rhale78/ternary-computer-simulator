/* picture.c - SCREEN 1: 243 x 162 points in 19,683 colours, SCREEN 2: 648 x 486 points in 27 colours. PSET, LINE, CIRCLE,
   PAINT, GET, PUT, and letters for PRINT. DRAW, VIEW and WINDOW are in draw.c. */
#include "basic.h"
#include <graph.h>

#define COLS (gr_width / GR_CELLW)     /* 40 letters in a row and 20 rows, or 108 and 60 */
#define ROWS (gr_height / GR_CELLH)
#define FAR  4000                      /* so far outside a line may end */

int ink = GR_WHITE;                    /* the colour when a statement names none */
int last_x;                            /* where the last statement ended */
int last_y;

static int row;                        /* the next letter */

int black(void)
{
    return graphics == 2 ? BLACK : GR_BLACK;
}

void picture_begin(void)
{
    ink = graphics == 2 ? WHITE : GR_WHITE;
    last_x = gr_width / 2;
    last_y = gr_height / 2;
    row = 0;
    column = 0;
    view_begin();
}

/* --- text --- */

int picture_row(void)
{
    return row + 1;
}

void picture_locate(int new_row, int new_col)
{
    if (new_row < 1 || new_row > ROWS || new_col < 1 || new_col > COLS) {
        failf("A picture has %d rows and %d columns for letters", ROWS, COLS);
    }
    row = new_row - 1;
    column = new_col - 1;
}

static void new_line(void)
{
    column = 0;
    if (++row == ROWS) {               /* the whole picture moves up, as text does */
        int stay = (ROWS - 1) * GR_CELLH;
        row--;
        gr_copy(0, GR_CELLH, gr_width, stay, 0, 0);
        gr_fill(0, stay, gr_width, GR_CELLH, black());
    }
}

void picture_out(const char *text, int length)
{
    gr_noclip();                       /* a VIEW is not for letters */
    for (; length > 0; length--) {
        int c = *text++;
        if (c == '\n') {
            new_line();
        } else if (c == '\b') {
            column -= column > 0;
            gr_fill(column * GR_CELLW, row * GR_CELLH, GR_CELLW, GR_CELLH, black());
        } else {
            if (column >= COLS) {
                new_line();
            }
            gr_fill(column * GR_CELLW, row * GR_CELLH, GR_CELLW, GR_CELLH, black());
            gr_char(column * GR_CELLW, row * GR_CELLH, c, ink);
            column++;
        }
    }
    view_clip();
}

/* --- drawing --- */

void color_check(int color)
{
    if (graphics == 2 && (color < BLACK || color > WHITE)) {
        fail("Colours in SCREEN 2 go from -13 to 13. PALETTE changes them");
    }
    if (color < -9841 || color > 9841) {
        fail("Colours in graphics go from -9841 to 9841. RGB makes them");
    }
}

int color_of(int given)
{
    need_screen();
    if (!graphics) {
        fail("Drawing needs SCREEN 1 or SCREEN 2 first");
    }
    if (given == NO_COLOR) {
        return ink;
    }
    color_check(given);
    return given;
}

void near(int n)
{
    if (n > FAR || n < -FAR) {
        fail("This point is too far away from the picture");
    }
}

union cell *do_pset(union cell *sp)
{
    int color = color_of(sp->whole);
    last_x = sp[-2].whole;
    last_y = sp[-1].whole;
    gr_pixel(last_x, last_y, color);
    return sp - 3;
}

/* x1, y1, x2, y2, colour, kind (1 box, 2 filled). x1 is NO_COLOR when the line begins at the last point. */
union cell *do_line(union cell *sp)
{
    int color = color_of(sp[-1].whole);
    int x1 = sp[-5].whole;
    int y1 = sp[-4].whole;
    int x2 = sp[-3].whole;
    int y2 = sp[-2].whole;
    if (x1 == NO_COLOR) {
        x1 = last_x;
        y1 = last_y;
    }
    near(x1);
    near(y1);
    near(x2);
    near(y2);
    if (sp->whole == 0) {
        gr_line(x1, y1, x2, y2, color);
    } else {
        int left = x1 < x2 ? x1 : x2;
        int top = y1 < y2 ? y1 : y2;
        int width = abs(x2 - x1) + 1;
        int height = abs(y2 - y1) + 1;
        if (sp->whole == 1) {
            gr_box(left, top, width, height, color);
        } else {
            gr_fill(left, top, width, height, color);
        }
    }
    last_x = x2;
    last_y = y2;
    return sp - 6;
}

union cell *do_circle(union cell *sp)
{
    int color = color_of(sp[-1].whole);
    int radius = sp[-2].whole;
    last_x = sp[-4].whole;
    last_y = sp[-3].whole;
    near(last_x);
    near(last_y);
    near(radius);
    if (radius < 0) {
        fail("The radius of a circle cannot be negative");
    }
    if (sp->whole) {
        gr_disc(last_x, last_y, radius, color);
    } else {
        gr_circle(last_x, last_y, radius, color);
    }
    return sp - 5;
}

union cell *do_point(union cell *sp)
{
    need_screen();
    if (!graphics) {
        fail("POINT needs SCREEN 1 or SCREEN 2 first");
    }
    sp--;
    sp->whole = gr_get(sp->whole, sp[1].whole);
    return sp;
}

/* --- PAINT ---
   A place that is still to be filled lies on a list. For each, the whole run to the left and right is filled; then one
   place for each run above and below it, that needs filling, goes on the list. */

#define PLACES 2000
static char list_x[PLACES];
static char list_y[PLACES];
static int waiting;
static struct rect edge;               /* nothing is filled outside of the VIEW */
static int fine;

/* SCREEN 1 has a tryte for each point, and p is the row. SCREEN 2 has three points in a tryte. */
#define AT(p, x, y) (fine ? gr_get(x, y) : (p)[x])
#define INSIDE(c) (border == NO_COLOR ? (c) == inside : (c) != border && (c) != color)

static void look_at_row(int x, int end, int y, int border, int inside, int color)
{
    int open = 0;
    char *p;
    if (y < edge.top || y >= edge.top + edge.height) {
        return;
    }
    p = fine ? NULL : gr_address(0, y);
    for (; x <= end; x++) {
        int c = AT(p, x, y);
        int fill = INSIDE(c);
        if (fill && !open && waiting < PLACES) {
            list_x[waiting] = x;
            list_y[waiting] = y;
            waiting++;
        }
        open = fill;
    }
}

/* x, y, colour, border. Without a border the area is all that has the colour of the first point. */
union cell *do_paint(union cell *sp)
{
    int color = color_of(sp[-1].whole);
    int border = sp->whole;
    int x = sp[-3].whole;
    int y = sp[-2].whole;
    int inside;
    int done = 0;
    int right_edge;
    view_edge(&edge);
    fine = graphics == 2;
    right_edge = edge.left + edge.width - 1;
    if (x < edge.left || x > right_edge || y < edge.top || y >= edge.top + edge.height) {
        return sp - 4;
    }
    inside = gr_get(x, y);
    if (border == NO_COLOR && inside == color) {
        return sp - 4;
    }
    waiting = 0;
    look_at_row(x, x, y, border, inside, color);
    while (waiting) {
        char *p;
        int left;
        int right;
        int c;
        waiting--;
        if (++done % 9 == 0) {         /* a large area takes a while: Ctrl+C shall be heard */
            poll();
        }
        x = list_x[waiting];
        y = list_y[waiting];
        p = fine ? NULL : gr_address(0, y);
        c = AT(p, x, y);
        if (!INSIDE(c)) {
            continue;                  /* somebody was here before */
        }
        for (left = x; left > edge.left; left--) {
            c = AT(p, left - 1, y);
            if (!INSIDE(c)) {
                break;
            }
        }
        for (right = x; right < right_edge; right++) {
            c = AT(p, right + 1, y);
            if (!INSIDE(c)) {
                break;
            }
        }
        gr_hline(left, y, right - left + 1, color);
        look_at_row(left, right, y - 1, border, inside, color);
        look_at_row(left, right, y + 1, border, inside, color);
    }
    return sp - 4;
}

/* --- GET and PUT ---
   A piece of the picture in an array of numbers: a word each for its width, its height and the SCREEN, then the points. */

#define HEAD 6                         /* trytes */

static char *picture_room(struct array *a, int *room)
{
    if (a == NULL) {
        fail("The array for the picture needs a DIM first");
    }
    *room = a->total * (a->type == REAL ? 4 : 2);
    return a->data;
}

/* x1, y1, x2, y2, array */
union cell *do_get_picture(union cell *sp)
{
    int x = sp[-4].whole < sp[-2].whole ? sp[-4].whole : sp[-2].whole;
    int y = sp[-3].whole < sp[-1].whole ? sp[-3].whole : sp[-1].whole;
    int width = abs(sp[-4].whole - sp[-2].whole) + 1;
    int height = abs(sp[-3].whole - sp[-1].whole) + 1;
    struct array *a = sp->array;
    int room;
    int needed;
    int *head;
    char *to;
    color_of(NO_COLOR);
    to = picture_room(a, &room);
    if (x < 0 || y < 0 || x + width > gr_width || y + height > gr_height) {
        fail("GET takes only what lies inside of the picture");
    }
    needed = HEAD + gr_size(width, height);
    if (needed > room) {
        failf("The array is too small for this picture. It needs %d elements", (needed + 1) / (a->type == REAL ? 4 : 2));
    }
    head = (int *)to;
    head[0] = width;
    head[1] = height;
    head[2] = graphics;
    gr_save(x, y, width, height, to + HEAD);
    return sp - 5;
}

/* PUT with a mode, trit by trit. XOR of numbers (a sum without carry) would need three times to bring the old picture back.
   So here it exchanges black with the colour of the piece: black shows the piece, the piece shows black, and all else
   stays. Black in the piece changes nothing, and the second time everything is as it was. */
static void mix(int x, int y, int c, int mode)
{
    int old;
    int result = 0;
    if (x < 0 || y < 0 || x >= gr_width || y >= gr_height) {
        return;
    }
    old = gr_get(x, y);
    switch (mode) {
    case PUT_PRESET:
        result = -c;
        break;
    case PUT_AND:
        result = old & c;
        break;
    case PUT_OR:
        result = old | c;
        break;
    default:
        if (c == black()) {
            return;
        }
        for (int i = graphics == 2 ? 2 : 8; i >= 0; i--) {
            int below = __trit(old, i);
            int above = __trit(c, i);
            result = 3 * result + (below < 0 ? above : below == above ? -1 : below);
        }
    }
    gr_pixel(x, y, result);
}

/* x, y, array, colour that is left out, NO_COLOR or a mode */
union cell *do_put_picture(union cell *sp)
{
    int x = sp[-3].whole;
    int y = sp[-2].whole;
    int hole = sp->whole;
    int room;
    char *from;
    int *head;
    int width;
    int height;
    color_of(NO_COLOR);
    near(x);
    near(y);
    from = picture_room(sp[-1].array, &room);
    head = (int *)from;
    if (room < HEAD || head[0] < 1 || head[0] > gr_width || head[1] < 1 || head[1] > gr_height || head[2] != graphics) {
        fail("There is no picture for this SCREEN in the array. GET puts one there");
    }
    width = head[0];
    height = head[1];
    if (HEAD + gr_size(width, height) > room) {
        fail("There is no picture for this SCREEN in the array. GET puts one there");
    }
    from += HEAD;
    if (hole == NO_COLOR) {
        gr_draw(x, y, width, height, from);
    } else {
        int size = gr_size(width, 1);
        for (int i = 0; i < height; i++, from += size) {
            for (int j = 0; j < width; j++) {
                int c = graphics == 2 ? from[j / 3] >> 3 * (j % 3) @ 0t111 : from[j];
                if (hole > NO_COLOR) {
                    mix(x + j, y + i, c, hole);
                } else if (c != hole) {
                    gr_pixel(x + j, y + i, c);
                }
            }
        }
    }
    last_x = x;
    last_y = y;
    return sp - 4;
}
