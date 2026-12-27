/* gui.h - programs with windows. In WIN they are windows of the desktop; on a text screen the library draws the same
   windows itself with characters. The program is the same and need not know. How it works: docs/spec/11-guest-windows.md

   Places and sizes are cells. In WIN a cell is 6 x 14 pixels. A window of up to 78 x 22 cells fits on both.
   All functions return 0 or a number, or a negative error of sys.h.

       gui_start();
       int w = gui_window("Hello", 30, 5);
       gui_control(w, 1, GUI_BUTTON, 10, 3, 10, 1, "&OK");
       while (gui_wait(&e, -1) > 0 && e.kind != GUI_CLICK && e.kind != GUI_CLOSE) { }
       gui_end();                                                                                                     */
#ifndef GUI_H
#define GUI_H

#include <sys.h>

enum { GUI_TEXT = 1, GUI_WIN };        /* what gui_start() returns */
enum { GUI_LABEL, GUI_BUTTON, GUI_CHECK, GUI_CHOICE, GUI_FIELD, GUI_LIST, GUI_CANVAS, GUI_BAR };
enum { GUI_CLICK, GUI_CHANGE, GUI_TAKEN, GUI_KEY, GUI_MOUSE, GUI_MENU, GUI_SIZE, GUI_CLOSE };

#define GUI_MOST_WINDOWS  5            /* open at the same time, with those of gui_message() */
#define GUI_MOST_CONTROLS 60           /* in a window */
#define GUI_MOST_TEXT     81           /* letters in a field */
#define GUI_MOST_ITEMS    30000        /* letters in a list */
#define GUI_MOST_ROWS     2000
#define GUI_GROWS         243          /* add it to `cols` of gui_window(): the user may change the size, see GUI_SIZE */
#define GUI_CELL_WIDTH    6            /* pixels of a canvas in one cell, also on a text screen */
#define GUI_CELL_HEIGHT   14

/* What has happened                a, b, text
   GUI_CLICK   a button
   GUI_CHANGE  something was chosen  a: 1 or 0 of a check box or choice, the row of a list. text: what a field contains now
   GUI_TAKEN   Enter or a double click in a list; a: the row
   GUI_KEY     a key that no control wanted; a: as from dos_readkey(). id: the control that has the keys
   GUI_MOUSE   on a canvas; a, b: the place. text[0]: buttons that are down, left 1, right 3. text[1]: rows of the wheel
   GUI_MENU    a: the line in the text of gui_menu(), the first one is 0
   GUI_SIZE    a, b: the new cols and rows. Give the controls their new places with gui_control()
   GUI_CLOSE   the user wants to close the window. It is still there: the program decides                             */
struct gui_event { int kind; int window; int id; int a; int b; char text[82]; };

int  gui_start(void);                                                    /* GUI_WIN or GUI_TEXT: where it runs */
int  gui_window(const char *title, int cols, int rows);                  /* -> window */
int  gui_title(int window, const char *title);
int  gui_close(int window);
/* id: a number from -9841 to 9841. The same id again puts the control elsewhere; cols 0 takes it away. An & in the text of
   a label, button, check box or choice marks its key; that of a label is for the control behind it. Choices that are made one
   after the other belong together. Lines of a label with several rows are separated by \n. */
int  gui_control(int window, int id, int kind, int x, int y, int cols, int rows, const char *text);
int  gui_text(int window, int id, const char *text);       /* label, button, field ... */
int  gui_value(int window, int id, int value);             /* check, choice, list row (-1 none), bar (0 to 100) */
int  gui_items(int window, int id, const char *lines);     /* list: rows, \n between them, \t between columns */
int  gui_enable(int window, int id, int on);
int  gui_focus(int window, int id);                        /* gives it the keys; a field is selected then */
int  gui_menu(int window, const char *lines);              /* "File\n Open\tCtrl+O\n -\n Save\n": GUI_MENU gives the number of the line */
int  gui_message(const char *title, const char *text, const char *buttons);     /* "&Yes|&No" -> 0, 1 ...; Esc: the last */
int  gui_wait(struct gui_event *e, int milliseconds);      /* 1 there is one, 0 the time is over; -1 waits for ever */
int  gui_wake(void);                  /* from another thread: gui_wait() returns 0 at once, or the next one does */
void gui_end(void);

/* On a GUI_CANVAS. Colours are those of sys.h. x and y are pixels, 6 x 14 of them in a cell, from -9841 to 9841; what lies
   outside is cut off. On a text screen the canvas is coarse, but has the same places. A new canvas is white. */
int  gui_clear(int window, int id, int color);
int  gui_line(int window, int id, int x1, int y1, int x2, int y2, int color);
int  gui_fill(int window, int id, int x, int y, int width, int height, int color);
int  gui_circle(int window, int id, int x, int y, int radius, int color);        /* a negative radius: filled */
int  gui_draw(int window, int id, int x, int y, const char *text, int color);   /* each letter is 6 wide and 10 high.
   color may be with + STYLE_BOLD and + STYLE_UNDERLINE */
/* `count` pixels of one row at once, three in a tryte with the left one in the lowest trits, as in a file of Paint (.PIC).
   At most 1440. It is fastest when x is a multiple of three. */
int  gui_dots(int window, int id, int x, int y, int count, const char *dots);
int  gui_canvas_size(int window, int id, int *width, int *height);

/* Made of the functions above (guiask.c, guifile.c) */
int  gui_ask(const char *title, const char *text, char *answer, int size);       /* a line of text: 1 OK, 0 Esc */
/* path: PATH_MAX (dos.h) trytes, with a proposal or "". pattern: "*.CSV" or two, "*.PIC;*.BMP". saving: 1 the file may be a new one. 1 OK, 0 Esc */
int  gui_file(const char *title, char *path, const char *pattern, int saving);
int  gui_copy(const char *text);       /* into the clipboard, for Ctrl+V in a field; in WIN all programs share it */
/* A file as text with a 0 at the end, for free(). NULL when it cannot be read or is longer than `most`; the user knows then.
   length may be NULL. */
char *gui_load(const char *title, const char *path, int most, int *length);
int  gui_save(const char *title, const char *path, const char *data, int length);    /* 1, or 0 when the user was told why not */
void gui_help(const char *name);       /* shows C:\HELP\name.TXT in a window */

#endif
