/* output.c - the screen of the program. It lies here while the windows are shown. */
#include "tb.h"
#include <graph.h>

static int cells[2000];
static struct coninfo cursor;          /* its place and the colours */
static char *picture;
static int has_output;
static int was_picture;                /* the SCREEN that the program had when it was seen last */
static int picture_mode;               /* and the one that `picture` is from */

static void keep_cells(void)
{
    memcpy(cells, con_cell(0, 0), sizeof(cells));
    has_output = 1;
}

static void keep_picture(void)
{
    if (picture == NULL || picture_mode != was_picture) {
        free(picture);
        picture = malloc(gr_size(gr_width, gr_height));
        picture_mode = was_picture;
    }
    gr_double(0);                      /* after FLIP: what is on the screen, not what is drawn unseen */
    if (picture) {
        gr_save(0, 0, gr_width, gr_height, picture);
    }
}

static void show_picture(void)
{
    if (was_picture == 2) {
        gr_openfine();
    } else {
        gr_open();
    }
    if (picture && picture_mode == was_picture) {
        gr_draw(0, 0, gr_width, gr_height, picture);
    }
}

static void wait_for_key(void)
{
    struct event e;
    covered++;                         /* our windows are not on the screen, so nobody may paint them */
    do {
        next_event(&e);
    } while (e.kind != E_KEY && e.kind != E_DOWN);
    covered--;
    while (event_waiting()) {
        con_key();
    }
}

void output_begin(int fresh)
{
    if (fresh || !has_output) {
        free(picture);
        picture = NULL;
        dos_setcolor(ATTR(GREY, BLACK));
        dos_clear();
        engine_screen();
    } else {
        memcpy(con_cell(0, 0), cells, sizeof(cells));
        dos_setcolor(cursor.attr);
        dos_gotoxy(cursor.col, cursor.row);
    }
    dos_cursor(CURSOR_LINE);
    was_picture = engine_graphics();
    if (was_picture) {
        show_picture();
        engine_picture_back();
    }
    engine_colours(1);                 /* the kernel takes the usual colours when the mode changes */
}

void output_end(const char *note)
{
    was_picture = engine_graphics();
    dos_consize(&cursor);
    if (was_picture) {
        keep_picture();
    } else {
        keep_cells();
    }
    if (note) {
        if (was_picture) {
            int y = gr_height - GR_CELLH;
            gr_noclip();
            gr_fill(0, y, gr_width, GR_CELLH, was_picture == 2 ? GR_PEN(-1, -1, 1) : GR_BLUE);
            gr_text(1, y, "Press any key to go back to TB", was_picture == 2 ? WHITE : GR_WHITE);
        } else {
            con_fill(0, con.rows - 1, con.cols, 1, ' ', attr[C_STATUS]);
            con_text(1, con.rows - 1, note, attr[C_STATUS]);
        }
        dos_cursor(CURSOR_HIDDEN);
        wait_for_key();
    }
    if (was_picture) {
        engine_colours(0);
        gr_close();
        keep_cells();
    }
    engine_colours(0);
    repaint();
}

void output_look(void)
{
    if (!has_output) {
        message("Output screen", "No program has run yet. Shift+F5 starts yours.", "&OK");
        return;
    }
    dos_cursor(CURSOR_HIDDEN);
    if (was_picture && picture) {
        show_picture();
        engine_colours(1);
        wait_for_key();
        engine_colours(0);
        gr_close();
    } else {
        memcpy(con_cell(0, 0), cells, sizeof(cells));
        engine_colours(1);
        wait_for_key();
    }
    engine_colours(0);
    repaint();
}
