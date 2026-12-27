/* conio.h - the text screen for full-screen programs. Cells are written straight into the text page, which is
   far faster than printing. Columns and rows count from 0. */
#ifndef CONIO_H
#define CONIO_H

#include <sys.h>

#define CURSOR_HIDDEN -1
#define CURSOR_LINE   0
#define CURSOR_BLOCK  1

#define BOX_NONE   0
#define BOX_SINGLE 1
#define BOX_DOUBLE 2
#define BOX_ROUND  3
#define BOX_HEAVY  4

/* A window remembers what it covers and puts it back when it closes. */
struct window {
    int  col;
    int  row;
    int  width;
    int  height;
    int  attr;
    int *behind;                       /* the covered cells, one word each */
};

extern struct coninfo con;             /* filled by con_open(): cols, rows, page address, colours */

int  con_open(void);                   /* call this first */
void con_close(void);                  /* clears the screen and shows the cursor again */
int *con_cell(int col, int row);       /* address of a cell: character + 19683 * attribute */
void con_put(int col, int row, int c, int attr);
int  con_text(int col, int row, const char *text, int attr);              /* returns the next column */
void con_field(int col, int row, int width, const char *text, int attr);  /* cut or padded to the width */
int  con_printf(int col, int row, int attr, const char *format, ...);
void con_fill(int col, int row, int width, int height, int c, int attr);
void con_paint(int col, int row, int width, int height, int attr);        /* colours only */
void con_box(int col, int row, int width, int height, int kind, int attr);
void con_scroll(int col, int row, int width, int height, int lines);      /* positive moves the text up */

struct window *con_window(int col, int row, int width, int height, int kind, int attr, const char *title);
void con_endwindow(struct window *w);

void con_cursor(int col, int row, int shape);
int  con_key(void);                    /* waits; a key event, see KEY_CODE and KEY_CHAR in sys.h */
int  con_getch(void);                  /* waits; only the character, 0 for keys without one */
int  con_keyready(void);               /* 1 when con_key would not wait */
int  con_mouse(struct mouse *m);       /* 1 when something changed since the last call */
int  con_ask(int col, int row, int width, char *text, int size, int attr);   /* edit a line: 1 Enter, 0 Esc */

/* The names the old DOS compilers used. */
#define getch()       con_getch()
#define kbhit()       con_keyready()
#define clrscr()      dos_clear()
#define gotoxy(x, y)  dos_gotoxy((x), (y))
#define textattr(a)   dos_setcolor(a)
int dos_clear(void);
int dos_gotoxy(int col, int row);
int dos_setcolor(int attribute);

#endif
