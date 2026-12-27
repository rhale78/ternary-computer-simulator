/* desk.h - what the parts of DESK know about each other.

   main.c      start, the event loop, which key does what
   event.c     waiting for keys, the mouse and news from the windows
   window.c    the windows: opening, closing, moving, what their programs do
   mouse.c     clicks on titles, borders and the bar; moving and sizing
   paint.c     brings the screen up to date, and only the part that changed
   bar.c       the first and the last row
   menu.c      menus
   dialog.c    questions, the command line, About
   program.c   finding and starting programs
   blit.asm    the inner loops of painting */
#ifndef DESK_H
#define DESK_H

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>
#include <conio.h>

#define COLS 80
#define ROWS 25
#define MOST 9                         /* windows; the kernel has no more */
#define FIRST_WINDOW 3                 /* the console number of place 0 */

/* The colours are the ones of EDIT, so that both feel like one system. */
#define A_BAR        ATTR(BLACK, GREY)
#define A_BAR_KEY    ATTR(DARKRED, GREY)
#define A_BAR_ON     ATTR(WHITE, BLACK)
#define A_BAR_ON_KEY ATTR(YELLOW, BLACK)
#define A_BAR_DIM    ATTR(OLIVE, GREY)
#define A_HINT       ATTR(WHITE, DARKCYAN)
#define A_HINT_KEY   ATTR(YELLOW, DARKCYAN)
#define A_ACTIVE     ATTR(WHITE, DARKCYAN)
#define A_IDLE       ATTR(BLACK, GREY)
#define A_BORDER     ATTR(CYAN, BLACK)
#define A_BORDER_OFF ATTR(GREY, BLACK)
#define A_FIELD      ATTR(WHITE, DARKBLUE)
#define A_DESKTOP    ATTR(DARKBLUE, BLACK)
#define A_DESKTOP_ON ATTR(BLUE, BLACK)
#define A_SHADOW     ATTR(GREY, BLACK)

/* --- window.c --- */

enum { S_NORMAL, S_LARGE, S_WHOLE };   /* with a border; below the bar; the whole screen */

struct win {
    int  number;                       /* of its console, 0 for an unused place */
    int  state;
    int  hidden;
    int  col;                          /* where its text is on the screen, and how much of it */
    int  row;
    int  cols;
    int  rows;
    int  left;                         /* the same with the border; right and bottom are outside */
    int  top;
    int  right;
    int  bottom;
    int  normal[4];                    /* col, row, cols and rows while it is large */
    int *page;
    int  cursor_col;
    int  cursor_row;
    int  shape;
    char label[40];                    /* what it was opened for */
    char title[60];
    int  head[COLS + 2];               /* the finished cells of the title row */
    int  foot[COLS + 2];               /* the lower border */
    int  side;                         /* one cell of the borders beside the text */
    int  child;                        /* the program that we started, 0 when somebody else did */
    int  front;                        /* pid of the program in the foreground, 0 when none is left */
    char name[18];
    int  programs;
    int  waiting;
    int  fullscreen;
    int  ended;                        /* it still shows what its program has printed */
    int  code;
    int  paints;                       /* its program writes into the page by itself */
    int  quiet;                        /* so many looks in a row found nothing new */
};

extern struct win windows[MOST];
extern struct win *order[MOST];        /* the visible ones; the last one is on top */
extern int shown;

struct win *active(void);              /* the window on top that has the keys, or NULL */
struct win *window_new(const char *label, int cols, int rows, int state);
void window_adopt(int number);
void window_place(struct win *w, int col, int row, int cols, int rows);
void window_settle(struct win *w);     /* tells the program its new size */
void window_state(struct win *w, int state);
void window_raise(struct win *w);      /* shows it on top and gives it the keys */
void window_hide(struct win *w);
void window_next(int step);
void window_close(struct win *w);      /* asks when something would get lost */
void window_drop(struct win *w);       /* does not ask */
void window_frame(struct win *w);      /* makes head and foot again */
void windows_look(int everything);     /* asks the kernel what is new */
void windows_arrange(void);
int  window_busy(struct win *w);       /* a program runs there, and not only a shell that waits */
void give_focus(void);

/* --- paint.c --- */

/* A menu or a dialog: a picture of its own, in the coordinates of the screen. */
struct popup { int left; int top; int right; int bottom; int *page; };

extern int scenery[ROWS * COLS];       /* everything behind the windows: bar, desktop, hints */
extern int popups;
extern int changed_cells;

void scenery_start(void);
void damage(int left, int top, int right, int bottom);  /* this part must be painted again */
void damage_window(struct win *w);     /* with its shadow */
void paint(void);                      /* paints all damaged parts */
int  paint_text(struct win *w);        /* the whole text of a window now; returns how many cells were new */
void paint_cursor(void);
void cursor_lost(void);                /* it must be placed again */
struct popup *popup_open(int width, int height, int col, int row);     /* con_text and the others now draw there */
void popup_changed(void);
void popup_close(void);
int  blit(int *to, int *from, int cells);
void blit_dark(int *to, int *from, int cells, int attr);

/* --- event.c --- */

enum { E_KEY = 1, E_DOWN, E_DRAG, E_UP, E_DOUBLE, E_WHEEL };

struct event {
    int kind;
    int key;                           /* as the kernel gives it */
    int code;
    int ch;
    int shift;
    int ctrl;
    int alt;
    int col;                           /* mouse */
    int row;
    int wheel;
};

void next_event(struct event *e);      /* waits; the windows go on meanwhile */

/* --- bar.c --- */

extern char hint[COLS + 1];            /* replaces the list of keys in the last row; "" for the list */

void bar_paint(int menu);              /* menu: the open one, or -1 */
int  bar_menu_at(int col);             /* 0 programs, 1 window, -1 nothing */
int  bar_menu_col(int menu);
struct win *bar_window_at(int col);
int  bar_clock(void);                  /* paints it; returns the milliseconds until it changes */
void hint_paint(void);
int  hint_key_at(int col);

/* --- menu.c --- */

enum {
    M_NONE, M_TERMINAL, M_EDITOR, M_FILES, M_TOOLS, M_SAMPLES, M_RUN, M_ABOUT, M_LEAVE,
    M_NEXT, M_MOVE, M_SIZE, M_HIDE, M_LARGE, M_WHOLE, M_ARRANGE, M_CLOSE,
    M_PROGRAM                          /* and above: a line of the list of programs */
};

int  menu_run(int menu);               /* the chosen command, or M_NONE */
void do_command(int command);
extern int leaving;

/* --- dialog.c --- */

int  message(const char *title, const char *text, const char *buttons, int first);      /* "&Yes|&No"; -1 for Esc */
int  put_label(int col, int row, const char *text, int attr, int key_attr);
int  label_key(const char *text);
int  label_width(const char *text);
void run_dialog(void);
void about(void);

/* --- program.c --- */

struct program { char name[18]; char folder; };         /* folder: index in program_folders */

extern struct program programs[];
extern int program_count;

void list_programs(int folder);        /* 0 C:\BIN, 1 C:\SAMPLES */
struct win *start_terminal(void);
void start_program(int index);
void start_command(const char *line);
void start_named(const char *name, int state);

/* --- mouse.c --- */

void mouse(struct event *e);
void move_by_keys(struct win *w, int sizing);

#endif
