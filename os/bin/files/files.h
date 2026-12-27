/* files.h - what the parts of FILES know about each other.

   main.c      start, the event loop, which key does what
   list.c      reading a folder and showing it
   work.c      copying, moving, renaming, deleting, new folders
   open.c      starting programs and the editor, in a window of DESK or on the whole screen
   view.c      looking at a text
   dialog.c    questions and names */
#ifndef FILES_H
#define FILES_H

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>
#include <conio.h>

/* The colours are the ones of EDIT and DESK. */
#define A_HEAD       ATTR(BLACK, GREY)
#define A_HINT       ATTR(WHITE, DARKCYAN)
#define A_HINT_KEY   ATTR(YELLOW, DARKCYAN)
#define A_TEXT       ATTR(GREY, BLACK)
#define A_FOLDER     ATTR(WHITE, BLACK)
#define A_PROGRAM    ATTR(CYAN, BLACK)
#define A_COLUMN     ATTR(CYAN, BLACK)
#define A_CHOSEN     ATTR(WHITE, DARKBLUE)
#define A_BOX        ATTR(BLACK, GREY)
#define A_BOX_KEY    ATTR(DARKRED, GREY)
#define A_BUTTON     ATTR(WHITE, BLACK)
#define A_BUTTON_KEY ATTR(YELLOW, BLACK)
#define A_FIELD      ATTR(WHITE, DARKBLUE)

struct item {
    char name[17];
    char folder;                       /* 1 for a folder */
    int  size;
    int  date;                         /* YYYYMMDD */
    int  time;                         /* HHMMSS */
};

extern struct item *items;
extern int item_count;
extern int chosen;
extern char here[PATH_MAX];            /* the folder on the screen */
extern int ending;

/* --- list.c --- */
int  list_read(const char *select);    /* reads the folder `here`; negative error; select: a name, or NULL */
void list_paint(void);
void list_choose(int index);
int  list_rows(void);
int  list_at(int row);                 /* the item in this row of the screen, or -1 */
void list_scroll(int lines);
void hint_paint(const char *text);     /* the last row; & marks a key */

/* --- main.c --- */
enum { E_KEY = 1, E_CLICK, E_DOUBLE, E_WHEEL, E_RESIZE };
struct event { int kind; int code; int ch; int ctrl; int alt; int shift; int col; int row; int wheel; };
void next_event(struct event *e);
void paint_all(void);

/* --- dialog.c --- */
int  ask(const char *title, const char *text, const char *buttons, int first);     /* number of the button, -1 for Esc */
int  ask_name(const char *title, const char *text, char *name, int size);          /* 1 Enter, 0 Esc */
void problem(const char *what, int error);
void busy(const char *text);           /* a line at the bottom while something takes time */

/* --- work.c --- */
void copy_or_move(int moving);
void rename_item(void);
void delete_item(void);
void new_folder(void);
void item_path(char *path, const struct item *it);

/* --- open.c --- */
void open_item(void);
void edit_item(void);
void forget_children(void);            /* takes ended programs of ours out of the table of processes */

/* --- view.c --- */
void view_file(const char *path);

#endif
