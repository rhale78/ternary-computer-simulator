/* tercet_picture.c - `graphics` ... `end graphics` and screen.line() ...: the whole screen, by way of graph.h. */
#include <tercet.h>
#include <dos.h>
#include <graph.h>

static int open;
static int fine;
static int most;                           /* the colours go from -most to most */

int t_picture_begin(int kind, int line)
{
    int result;
    if (open) {
        t_kind = T_OWN;
        t_failc("there is a picture already", line);
    }
    result = kind == 1 ? gr_openfine() : gr_open();
    if (result < 0) {
        t_kind = T_OWN;
        t_error_code = result;
        t_failc("another program shows a picture now", line);
    }
    open = 1;
    __t_picture = 1;
    fine = kind == 1;
    most = fine ? 13 : 9841;
    if (kind == 2) {
        gr_double(1);
    }
    return 0;
}

int t_picture_end(void)
{
    open = 0;
    __t_picture = 0;
    gr_close();
    return 0;
}

int t_picture_size(int part)
{
    return !open ? 0 : part ? gr_height : gr_width;
}

static void look(int line)
{
    if (!open) {
        t_kind = T_OWN;
        t_failc("there is no picture; 'graphics' opens one", line);
    }
}

static void look_at(int colour, int line)
{
    look(line);
    if (colour < -most || colour > most) {
        t_failn(fine ? "%d is no colour here: they go from -13 to 13" : "%d is no colour here: they go from -9841 to 9841", colour, 0, line);
    }
}

static void look_at_parts(int red, int green, int blue, int line)
{
    if (red < -13 || red > 13 || green < -13 || green > 13 || blue < -13 || blue > 13) {
        t_failc("the parts of a colour go from -13 to 13", line);
    }
}

int t_picture_clear(int colour, int line)
{
    if (colour == T_NOTHING_WORD) {
        colour = -most;
    }
    look_at(colour, line);
    gr_clear(colour);
    return 0;
}

int t_picture_pixel(int x, int y, int colour, int line)
{
    look_at(colour, line);
    gr_pixel(x, y, colour);
    return 0;
}

int t_picture_at(int x, int y, int line)
{
    look(line);
    return gr_get(x, y);
}

int t_picture_line(int x1, int y1, int x2, int y2, int colour, int line)
{
    look_at(colour, line);
    gr_line(x1, y1, x2, y2, colour);
    return 0;
}

int t_picture_box(int x, int y, int width, int height, int colour, int line)
{
    look_at(colour, line);
    gr_box(x, y, width, height, colour);
    return 0;
}

int t_picture_fill(int x, int y, int width, int height, int colour, int line)
{
    look_at(colour, line);
    gr_fill(x, y, width, height, colour);
    return 0;
}

int t_picture_circle(int x, int y, int radius, int colour, int line)
{
    look_at(colour, line);
    gr_circle(x, y, radius, colour);
    return 0;
}

int t_picture_disc(int x, int y, int radius, int colour, int line)
{
    look_at(colour, line);
    gr_disc(x, y, radius, colour);
    return 0;
}

int t_picture_draw(int x, int y, int text, int colour, int line)
{
    look_at(colour, line);
    gr_text(x, y, ((struct t_text *)text)->at, colour);
    return 0;
}

/* A small picture written as a text: + - and 0 are points of three colours, a new line begins with the next row, and
   everything else leaves what is there. So do - and 0 without a colour. */
int t_picture_art(int x, int y, int text, int plus, int minus, int zero, int line)
{
    const char *next = ((struct t_text *)text)->at;
    int column = x;
    look_at(plus, line);
    if (minus != T_NOTHING_WORD) {
        look_at(minus, line);
    }
    if (zero != T_NOTHING_WORD) {
        look_at(zero, line);
    }
    for (; *next; next++, column++) {
        int colour = *next == '+' ? plus : *next == '-' ? minus : *next == '0' ? zero : T_NOTHING_WORD;
        if (colour != T_NOTHING_WORD) {
            gr_pixel(column, y, colour);
        }
        if (*next == '\n') {
            column = x - 1;
            y++;
        }
    }
    return 0;
}

static int third(int part)
{
    return part < -4 ? -1 : part > 4;
}

/* The number of a colour, or in fine graphics that of the nearest one. */
int t_picture_rgb(int red, int green, int blue, int line)
{
    look(line);
    look_at_parts(red, green, blue, line);
    return fine ? GR_PEN(third(red), third(green), third(blue)) : GR_RGB(red, green, blue);
}

int t_picture_palette(int colour, int red, int green, int blue, int line)
{
    look_at(colour, line);
    look_at_parts(red, green, blue, line);
    if (!fine) {
        t_kind = T_OWN;
        t_failc("only 'graphics fine' has a palette", line);
    }
    gr_palette(colour, GR_RGB(red, green, blue));
    return 0;
}

int t_picture_show(int line)
{
    look(line);
    gr_show();
    return 0;
}
