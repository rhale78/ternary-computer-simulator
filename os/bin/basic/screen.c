/* screen.c - PRINT, CLS, LOCATE, COLOR, SCREEN and FLIP.
   What is printed waits in a buffer and is shown at the end of the program, when it waits for something, and at least
   every 50 ms while it runs. */
#include "basic.h"
#include <conio.h>
#include <graph.h>

#define ZONE 14                        /* a comma in PRINT goes to the next multiple of this */

int column;
int channel;
int graphics;
void (*out_catch)(const char *text, int length);
void (*screen_wanted)(void);

static int file_columns[MOST_FILES + 1];
static int widths[MOST_FILES + 1];     /* WIDTH: characters in a line, 0: any number. Number 0 is the screen */
static char buffer[243];
static int used;
static int first_attribute;
static int foreground;
static int background;
static int cursor_hidden;              /* by LOCATE , , 0 */

void screen_begin(void)
{
    struct coninfo info;
    dos_coninfo(&info);
    column = info.col;
    background = (info.attr >> 3) - (info.attr >> 6) * 27;         /* trits 3 to 5 */
    foreground = info.attr - (info.attr >> 3) * 27;                /* trits 0 to 2 */
    first_attribute = ATTR(foreground, background);
}

void out_flush(void)
{
    if (used) {
        int count = used;
        used = 0;
        if (dos_write(1, buffer, count) == E_DISKFULL) {
            fail("The disk is full");
        }
    }
}

/* The column of the next character, on the screen or in the file */
static int *where(void)
{
    return channel ? &file_columns[channel] : &column;
}

static void out_plain(const char *text, int length);

/* Up to the end of the line as WIDTH has set it. */
static void out_in_width(const char *text, int length, int width)
{
    while (length > 0) {
        int part = 0;
        int room = width - *where();
        while (part < length && part < room && text[part] != '\n') {
            part++;
        }
        part += part < length && text[part] == '\n';
        if (part == 0) {
            out_plain("\n", 1);
        }
        out_plain(text, part);
        text += part;
        length -= part;
    }
}

void out(const char *text, int length)
{
    if (widths[channel] && !(graphics && !channel)) {
        out_in_width(text, length, widths[channel]);
    } else {
        out_plain(text, length);
    }
}

void width_forget(int file)
{
    widths[file] = 0;
    file_columns[file] = 0;
}

/* the file or 0, columns, rows. The screen has the size it has, but its lines can be made shorter. */
union cell *do_width(union cell *sp)
{
    int file = sp[-2].whole;
    int cols = sp[-1].whole;
    int rows = sp->whole;
    struct coninfo info;
    if (file) {
        file_number(file, 1);
        if (cols < 1 || cols > 19683) {
            fail("A line has 1 to 19683 characters");
        }
        widths[file] = cols;
        return sp - 3;
    }
    dos_coninfo(&info);
    if (cols != NO_COLOR && (cols < 1 || cols > info.cols) || rows != NO_COLOR && (rows < 1 || rows > info.rows)) {
        failf("The screen has %d rows and %d columns", info.rows, info.cols);
    }
    if (cols != NO_COLOR) {
        widths[0] = cols == info.cols ? 0 : cols;
    }
    return sp - 3;
}

static void out_plain(const char *text, int length)
{
    int *place = where();
    if (graphics && !channel) {
        picture_out(text, length);
        return;
    }
    if (out_catch && !channel) {       /* before the column moves: this may end the catching */
        out_catch(text, length);
    }
    for (int i = 0; i < length; i++) {
        *place = text[i] == '\n' ? 0 : *place + 1;
    }
    if (channel) {
        if (length) {
            file_write(channel, text, length);
        }
        return;
    }
    while (length > 0 && !out_catch) {
        int part = sizeof(buffer) - used;
        if (part > length) {
            part = length;
        }
        memcpy(buffer + used, text, part);
        used += part;
        text += part;
        length -= part;
        if (used == sizeof(buffer)) {
            out_flush();
        }
    }
}

void outs(const char *text)
{
    out(text, strlen(text));
}

void whole_text(int value, char *text)
{
    char digits[12];
    int count = 0;
    if (value < 0) {
        *text++ = '-';
        value = -value;
    }
    do {
        digits[count++] = '0' + value % 10;
        value /= 10;
    } while (value);
    while (count) {
        *text++ = digits[--count];
    }
    *text = 0;
}

/* Numbers have room for a sign before them and a space behind them. */
static void print_number(char *text)
{
    int length;
    text[0] = ' ';
    length = strlen(text);
    text[length++] = ' ';
    if (text[1] == '-') {
        out(text + 1, length - 1);
    } else {
        out(text, length);
    }
}

union cell *do_print_whole(union cell *sp)
{
    char text[20];
    whole_text(sp->whole, text + 1);
    print_number(text);
    return sp - 1;
}

union cell *do_print_real(union cell *sp)
{
    char text[40];
    real_format(&sp->real, text + 1);
    print_number(text);
    return sp - 1;
}

union cell *do_print_text(union cell *sp)
{
    if (sp->text) {
        out(sp->text->at, sp->text->length);
        text_drop(sp->text);
    }
    return sp - 1;
}

/* WRITE */
union cell *do_write_whole(union cell *sp)
{
    char text[20];
    whole_text(sp->whole, text);
    outs(text);
    return sp - 1;
}

union cell *do_write_real(union cell *sp)
{
    char text[40];
    real_format(&sp->real, text);
    outs(text);
    return sp - 1;
}

union cell *do_write_text(union cell *sp)
{
    out("\"", 1);
    do_print_text(sp);
    out("\"", 1);
    return sp - 1;
}

union cell *do_comma(union cell *sp)
{
    out(",", 1);
    return sp;
}

union cell *do_newline(union cell *sp)
{
    out("\n", 1);
    return sp;
}

static void spaces(int count)
{
    if (count > 19683) {
        fail("TAB and SPC go up to 19683");
    }
    while (count > 0) {
        int part = count > 27 ? 27 : count;
        out("                           ", part);
        count -= part;
    }
}

union cell *do_zone(union cell *sp)
{
    spaces(ZONE - *where() % ZONE);
    return sp;
}

union cell *do_tab(union cell *sp)
{
    int at = *where();
    if (sp->whole - 1 < at && at) {
        out("\n", 1);
        at = 0;
    }
    spaces(sp->whole - 1 - at);
    return sp - 1;
}

union cell *do_spaces(union cell *sp)
{
    spaces(sp->whole);
    return sp - 1;
}

/* --- the screen as a whole --- */

void need_screen(void)
{
    if (screen_wanted) {
        screen_wanted();
    }
}

void color_set(int front, int back)
{
    out_flush();
    foreground = front;
    background = back;
    dos_setcolor(ATTR(foreground, background));
}

union cell *do_cls(union cell *sp)
{
    need_screen();
    if (graphics) {
        view_clear();
        picture_locate(1, 1);
    } else {
        out_flush();
        dos_clear();
    }
    column = 0;
    return sp;
}

/* Another program was there: the cursor is somewhere else, and the colours are not ours any more. */
void screen_again(void)
{
    struct coninfo info;
    dos_setcolor(ATTR(foreground, background));
    dos_coninfo(&info);
    column = info.col;
}

/* LOCATE row, column, cursor: the first two begin with 1. Without a row or a column it stays as it is; 0 hides the cursor.
   What the old screens took behind that, the shape of the cursor, is only read. */
union cell *do_locate(union cell *sp)
{
    int row = sp[-4].whole;
    int col = sp[-3].whole;
    int shape = sp[-2].whole;
    struct coninfo info;
    need_screen();
    if (graphics) {
        picture_locate(row == NO_COLOR ? picture_row() : row, col == NO_COLOR ? column + 1 : col);
        return sp - 5;
    }
    out_flush();
    dos_coninfo(&info);
    if (shape != NO_COLOR) {
        dos_cursor(shape ? 0 : -1);
        cursor_hidden = shape == 0;
    }
    row = row == NO_COLOR ? info.row + 1 : row;
    col = col == NO_COLOR ? info.col + 1 : col;
    if (row < 1 || row > info.rows || col < 1 || col > info.cols) {
        failf("The screen has %d rows and %d columns", info.rows, info.cols);
    }
    dos_gotoxy(col - 1, row - 1);
    column = col - 1;
    return sp - 5;
}

union cell *do_color(union cell *sp)
{
    int front = sp[-2].whole == NO_COLOR && !graphics ? foreground : sp[-2].whole;
    int back = sp[-1].whole == NO_COLOR ? background : sp[-1].whole;
    need_screen();
    if (graphics) {
        if (front != NO_COLOR) {
            color_check(front);
            ink = front;
        }
        return sp - 3;
    }
    if (front < -13 || front > 13 || back < -13 || back > 13) {
        fail("Colours go from -13 (black) to 13 (white)");
    }
    color_set(front, back);
    return sp - 3;
}

union cell *do_screen(union cell *sp)
{
    int mode = sp->whole;
    need_screen();
    out_flush();
    if (mode == 1 || mode == 2) {
        if ((mode == 1 ? gr_open() : gr_openfine()) < 0) {
            fail("Another program is showing a picture");
        }
        graphics = mode;
        picture_begin();
    } else if (mode == 0) {
        if (graphics) {
            graphics = 0;
            gr_close();
        }
    } else {
        fail("There is SCREEN 0 for text, SCREEN 1 for many colours and SCREEN 2 for fine pictures");
    }
    return sp - 1;
}

/* The first time in a picture there is nothing to show: from then on drawing is unseen until the next FLIP. In SCREEN 2, and
   while another screen has a picture, there is only one, and FLIP waits for the next frame. */
union cell *do_flip(union cell *sp)
{
    color_of(NO_COLOR);                /* an error without a picture */
    out_flush();
    gr_show();
    gr_double(1);
    return sp;
}

/* At the end of a program, after an error too. */
void screen_text(void)
{
    channel = 0;
    out_flush();
    if (graphics) {
        graphics = 0;
        gr_close();
    }
    palette_back();                    /* behind gr_close: SCREEN 2 has colours of its own */
    screen_colours();
}

void screen_colours(void)
{
    if (cursor_hidden) {
        cursor_hidden = 0;
        dos_cursor(0);
    }
    if (ATTR(foreground, background) != first_attribute) {
        color_set(first_attribute - (first_attribute >> 3) * 27, first_attribute >> 3);
    }
}
