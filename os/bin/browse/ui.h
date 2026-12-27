/* ui.h - BROWSE in text mode: what main.c, menus.c and show.c know of each other. Dialogs, menus and events are those of EDIT. */
#ifndef UI_H
#define UI_H

#include "../edit/edit.h"
#include "page.h"

/* --- show.c --- */
extern int first_row;                  /* of the page on the screen */
extern int rows;                       /* and how many */
void show_all(void);                   /* everything, when another page is there or the size has changed */
void show_page(void);                  /* only what is on the page now */
void show_scroll(int line);            /* another line comes to the top */
void show_choice(int spot);            /* another spot has the keys; it is brought into view */
void show_status(void);
void show_field(void);                 /* the field that has the keys, with the cursor */
int  spot_at(int col, int row);        /* what is there on the screen, or -1 */
extern int marked_line;                      /* what was found: line, column and length; length 0: nothing */
extern int marked_col;
extern int marked_length;

/* --- main.c --- the field that is being written */
extern int field_at;                   /* cursor */
extern int field_first;                /* the first letter in view */
int  is_field(int spot);
void choose(int spot);                 /* this one has the keys now */
void changed(int another);             /* visit... has returned: 1 when there is another page */
extern int leaving;

/* --- menus.c --- */
enum {
    B_ADDRESS = 200, B_FILE, B_AGAIN, B_SAVE, B_SAVE_TARGET, B_EXIT, B_BACK, B_ON, B_HOME, B_MARKS, B_MARK, B_FIND, B_NEXT, B_BEFORE,
    B_SOURCE, B_HELP, B_ABOUT
};
void command(int what);

#endif
