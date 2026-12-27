/* draw.c - DRAW, and what changes the places and colours of a picture: VIEW, WINDOW, PALETTE. */
#include "basic.h"
#include <graph.h>

/* --- VIEW and WINDOW ---
   A point of the program becomes a point of the screen: (x - from) * scale + the corner of the view. */

static struct rect view;
static int has_view;
static int origin;                     /* the coordinates begin at the corner of the view */
static int has_window;
static struct real from_x;
static struct real from_y;
static struct real scale_x;
static struct real scale_y;
static int angle;                      /* of DRAW: quarters of a turn, against the clock */
static struct real turn_x;             /* TA: cosine and sine of the angle, while `turned` */
static struct real turn_y;
static int turned;
static int size;                       /* of DRAW: in fourths */

/* What is asked before a line is translated on its own */
int points_mapped(void)
{
    return graphics && (has_view || has_window);
}

void view_begin(void)
{
    has_view = 0;
    has_window = 0;
    origin = 0;
    angle = 0;
    turned = 0;
    size = 4;
}

void view_edge(struct rect *r)
{
    if (has_view) {
        *r = view;
    } else {
        r->left = 0;
        r->top = 0;
        r->width = gr_width;
        r->height = gr_height;
    }
}

void view_clip(void)
{
    if (has_view) {
        gr_clip(view.left, view.top, view.width, view.height);
    } else {
        gr_noclip();
    }
}

/* What CLS clears */
void view_clear(void)
{
    if (has_view) {
        gr_fill(view.left, view.top, view.width, view.height, black());
    } else {
        gr_clear(black());
    }
}

static void to_middle(void)
{
    struct rect r;
    view_edge(&r);
    last_x = r.left + r.width / 2;
    last_y = r.top + r.height / 2;
}

/* x, y, how: 0 as they are, 1 from the last point on, 2 from the point before it in this statement on */
static void place_point(union cell *sp, int x, int y, int how)
{
    if (how == 2 && sp[-4].whole != NO_COLOR) {
        x += sp[-4].whole;
        y += sp[-3].whole;
    } else if (how) {
        x += last_x;
        y += last_y;
    }
    sp[-2].whole = x;
    sp[-1].whole = y;
}

union cell *do_step(union cell *sp)
{
    color_of(NO_COLOR);
    place_point(sp, sp[-2].whole, sp[-1].whole, sp->whole);
    return sp - 1;
}

union cell *do_point_map(union cell *sp)
{
    struct real x;
    struct real y;
    int how = sp->whole;
    int px;
    int py;
    color_of(NO_COLOR);
    x = sp[-2].real;
    y = sp[-1].real;
    if (has_window) {
        if (!how) {
            real_sub(&x, &from_x);
            real_sub(&y, &from_y);
        }
        real_mul(&x, &scale_x);
        real_mul(&y, &scale_y);
    }
    px = real_whole(&x);
    py = real_whole(&y);
    if (!how && has_view && (origin || has_window)) {
        px += view.left;
        py += view.top;
    }
    place_point(sp, px, py, how);
    return sp - 1;
}

/* The radius of a circle */
union cell *do_size_map(union cell *sp)
{
    if (has_window) {
        real_mul(&sp->real, &scale_x);
    }
    sp->whole = real_whole(&sp->real);
    return sp;
}

/* x1, y1, x2, y2, colour, border, 1 for VIEW SCREEN */
union cell *do_view(union cell *sp)
{
    int fill = sp[-2].whole;
    int border = sp[-1].whole;
    color_of(fill);
    color_of(border);
    view.left = sp[-6].whole < sp[-4].whole ? sp[-6].whole : sp[-4].whole;
    view.top = sp[-5].whole < sp[-3].whole ? sp[-5].whole : sp[-3].whole;
    view.width = abs(sp[-6].whole - sp[-4].whole) + 1;
    view.height = abs(sp[-5].whole - sp[-3].whole) + 1;
    if (view.left < 0 || view.top < 0 || view.left + view.width > gr_width || view.top + view.height > gr_height) {
        has_view = 0;
        fail("The VIEW must lie inside of the picture");
    }
    gr_noclip();
    if (border != NO_COLOR) {
        gr_box(view.left - 1, view.top - 1, view.width + 2, view.height + 2, border);
    }
    if (fill != NO_COLOR) {
        gr_fill(view.left, view.top, view.width, view.height, fill);
    }
    has_view = 1;
    origin = !sp->whole;
    has_window = 0;                    /* its scale was for another place */
    view_clip();
    to_middle();
    return sp - 7;
}

union cell *do_view_all(union cell *sp)
{
    color_of(NO_COLOR);
    has_view = 0;
    has_window = 0;
    view_clip();
    to_middle();
    return sp;
}

/* So many points for the way from a to b */
static void scale(struct real *to, int points, struct real *a, struct real *b)
{
    struct real way;
    way = *b;
    real_sub(&way, a);
    if (way.high == 0) {
        fail("A WINDOW needs two different corners");
    }
    real_from(to, points - 1);
    real_div(to, &way);
}

/* x1, y1, x2, y2, 1 for WINDOW SCREEN, where y goes down */
union cell *do_window(union cell *sp)
{
    struct rect r;
    struct real *x1 = &sp[-4].real;
    struct real *y1 = &sp[-3].real;
    struct real *x2 = &sp[-2].real;
    struct real *y2 = &sp[-1].real;
    struct real *other;
    color_of(NO_COLOR);
    if (real_compare(x1, x2) > 0) {
        other = x1;
        x1 = x2;
        x2 = other;
    }
    if ((real_compare(y1, y2) > 0) == (sp->whole != 0)) {
        other = y1;                    /* y1 belongs to the upper edge */
        y1 = y2;
        y2 = other;
    }
    view_edge(&r);
    scale(&scale_x, r.width, x1, x2);
    scale(&scale_y, r.height, y1, y2);
    from_x = *x1;
    from_y = *y1;
    has_window = 1;
    to_middle();
    return sp - 5;
}

union cell *do_window_none(union cell *sp)
{
    color_of(NO_COLOR);
    has_window = 0;
    return sp;
}

/* --- PALETTE --- */

#define PORT_PALDATA  43                /* the library only writes there */
#define PORT_PALINDEX 44

static char first_colours[27];         /* before the first PALETTE, */
static char own_colours[27];           /* and what the program has made of them */
static int has_palette;
static int shown;                      /* own_colours are on the screen; TB hides them behind its windows */

static void read_colours(char *to)
{
    for (int i = 0; i < 27; i++) {
        __out(PORT_PALINDEX, i - 13);
        to[i] = __in(PORT_PALDATA);
    }
}

static void set_colours(const char *from)
{
    for (int i = 0; i < 27; i++) {
        gr_palette(i - 13, from[i]);
    }
}

/* number, colour as RGB makes it */
union cell *do_palette(union cell *sp)
{
    need_screen();
    out_flush();
    if (graphics == 1) {
        fail("SCREEN 1 shows all colours at once. PALETTE is for SCREEN 0 and SCREEN 2");
    }
    if (sp[-1].whole < -13 || sp[-1].whole > 13) {
        fail("PALETTE changes the colours -13 to 13");
    }
    if (sp->whole < -9841 || sp->whole > 9841) {
        fail("The new colour goes from -9841 to 9841. RGB makes it");
    }
    if (!has_palette) {
        read_colours(first_colours);
        has_palette = 1;
    }
    shown = 1;
    gr_palette(sp[-1].whole, sp->whole);
    return sp - 2;
}

/* The program ends: everybody gets his colours back. */
void palette_back(void)
{
    if (has_palette) {
        set_colours(first_colours);
        has_palette = 0;
    }
}

union cell *do_palette_all(union cell *sp)
{
    need_screen();
    out_flush();
    palette_back();
    return sp;
}

/* TB shows its windows while the program waits, and later the program again. SCREEN 2 has colours of its own, which go when
   it is closed; so TB hides before that and once more behind it. */
void palette_hide(void)
{
    if (has_palette) {
        if (shown) {
            read_colours(own_colours);
        }
        shown = 0;
        set_colours(first_colours);
    }
}

void palette_show(void)
{
    if (has_palette && !shown) {
        shown = 1;
        set_colours(own_colours);
    }
}

/* --- DRAW --- */

static const char *way;

static void skip(void)
{
    while (*way == ' ' || *way == ';') {
        way++;
    }
}

/* The number that follows; without one it is `none` */
static int number(int none)
{
    int sign = 1;
    int n = 0;
    skip();
    if (*way == '+' || *way == '-') {
        sign = *way == '-' ? -1 : 1;
        way++;
    }
    if (!isdigit(*way)) {
        if (none == NO_COLOR) {
            fail("DRAW needs a number here");
        }
        return sign * none;
    }
    while (isdigit(*way)) {
        n = n < 100000 ? 10 * n + *way - '0' : n;
        way++;
    }
    return sign * n;
}

static void comma(void)
{
    skip();
    if (*way != ',') {
        fail("DRAW needs a comma and a second number here");
    }
    way++;
}

/* `length` steps of S fourths of a point */
static int stretched(int length)
{
    int n;
    near(length);
    n = length * size;
    return (abs(n) + 2) / 4 * (n < 0 ? -1 : 1);
}

/* TA 30: from here on everything is turned by 30 degrees against the clock. Quarters stay exact. */
static void turn(int degrees)
{
    struct real part;
    if (degrees < -360 || degrees > 360) {
        fail("Behind TA, DRAW needs an angle from -360 to 360 degrees");
    }
    degrees = (degrees + 360) % 360;
    turned = degrees % 90 != 0;
    angle = turned ? 0 : degrees / 90;
    real_from(&turn_x, degrees);
    real_parse(&part, "0.01745329251994");
    real_mul(&turn_x, &part);
    turn_y = turn_x;
    real_cos(&turn_x);
    real_sin(&turn_y);
}

/* a * cosine + b * sine */
static int turned_part(int a, int b)
{
    struct real x;
    struct real y;
    real_from(&x, a);
    real_from(&y, b);
    real_mul(&x, &turn_x);
    real_mul(&y, &turn_y);
    real_add(&x, &y);
    return real_whole(&x);
}

union cell *do_draw(union cell *sp)
{
    static const char ways[] = "URDLEFGH";
    static const int right[8] = { 0, 1, 0, -1, 1, 1, -1, -1 };
    static const int down[8] = { -1, 0, 1, 0, -1, 1, 1, -1 };
    int blank = 0;                     /* B: go there without a line */
    int back = 0;                      /* N: and return */
    int color = color_of(NO_COLOR);
    way = text_at(sp->text);
    for (skip(); *way; skip()) {
        int c = toupper(*way++);
        const char *found = strchr(ways, c);
        int x;
        int y;
        int fixed = 0;
        if (c == 'B') {
            blank = 1;
            continue;
        }
        if (c == 'N') {
            back = 1;
            continue;
        }
        if (c == 'C') {
            color = number(NO_COLOR);
            color_check(color);
            ink = color;
            continue;
        }
        if (c == 'S') {
            size = number(NO_COLOR);
            if (size < 1 || size > 255) {
                fail("Behind S, DRAW needs a number from 1 to 255. S4 is the normal size");
            }
            continue;
        }
        if (c == 'X') {                /* DRAW "X" + VARPTR$(a$): the text itself follows */
            continue;
        }
        if (c == 'T' && toupper(*way) == 'A') {
            way++;
            turn(number(NO_COLOR));
            continue;
        }
        if (c == 'A') {
            turned = 0;
            angle = number(NO_COLOR);
            if (angle < 0 || angle > 3) {
                fail("Behind A, DRAW needs a number from 0 to 3, in quarters of a turn");
            }
            continue;
        }
        if (c == 'P') {
            union cell place[5];
            place[1].whole = last_x;
            place[2].whole = last_y;
            place[3].whole = number(NO_COLOR);
            comma();
            place[4].whole = number(NO_COLOR);
            do_paint(place + 4);
            continue;
        }
        if (found) {
            int length = stretched(number(1));
            x = right[found - ways] * length;
            y = down[found - ways] * length;
        } else if (c == 'M') {
            skip();
            fixed = *way != '+' && *way != '-';            /* M10,20 is a point; M+10,20 goes on from here */
            x = number(NO_COLOR);
            comma();
            y = number(NO_COLOR);
            if (!fixed) {
                x = stretched(x);
                y = stretched(y);
            }
        } else {
            failf("DRAW does not know %c", c);
        }
        if (!fixed) {
            for (int i = 0; i < angle; i++) {
                int t = x;
                x = y;
                y = -t;
            }
            if (turned) {
                int t = x;
                x = turned_part(x, y);
                y = turned_part(y, -t);
            }
            x += last_x;
            y += last_y;
        }
        near(x);
        near(y);
        if (!blank) {
            gr_line(last_x, last_y, x, y, color);
        }
        if (!back) {
            last_x = x;
            last_y = y;
        }
        blank = 0;
        back = 0;
    }
    text_drop(sp->text);
    return sp - 1;
}
