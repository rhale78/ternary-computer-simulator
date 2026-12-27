/* win.h - what the parts of WIN know about each other. How it all works together: docs/os/win.md

   The window system, from the glass to the program:
     art.asm      letters, icons and mouse pointers, made from the drawings in art/
     loops.asm    the inner loops of drawing
     screen.c     drawing inside the part that is being painted, the mouse pointer, the colours
     event.c      waiting for keys, the mouse, the time and news from the terminals
     window.c     the pile of windows: which part of the screen shows what, frames, moving and sizing
     control.c    buttons, check boxes, lists, fields and scroll bars
     menu.c       the menu bar and the menus that open from it
     dialog.c     questions; choose.c the box in which a file is chosen; clip.c the clipboard
     desktop.c    what is behind the windows, with the icons of those that were made small
     main.c       start, end, and which window gets an event

   The programs, each in a file of its own:
     manager.c    icons in groups, from which everything is started
     files.c      the file manager, with work.c for copying and deleting
     notes.c      the note editor       calc.c       the calculator
     paint.c      the paint program     clock.c      the clock
     guest.c      windows of other programs, see gui.h; canvas.c keeps the pictures that they draw
     terminal.c   text programs         system.c     memory and processes      settings.c   colours
     diag.c       tests the hardware */
#ifndef WIN_H
#define WIN_H

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>
#include <graph.h>

#define VERSION "1.0"

/* The colours are those of text and fine graphics. Six that text programs do not use have been mixed anew for WIN. */
#define C_FACE   -8                    /* windows and buttons */
#define C_SHADE  -6                    /* the dark edge of something raised */
#define C_TITLE  -2                    /* the window that has the keys, and what is chosen */
#define C_DESK   2                     /* the desktop */
#define C_IDLE   6                     /* titles of the other windows */
#define C_SOFT   10                    /* between white and the face: tracks of scroll bars */
#define C_INK    BLACK
#define C_LIGHT  WHITE

/* --- screen.c ------------------------------------------------------------------------------------------------- */

struct rect { int left; int top; int right; int bottom; };     /* right and bottom are just outside */

int  cut(struct rect *r, const struct rect *by);         /* leaves the common part; 0 when there is none */
int  inside(const struct rect *r, int x, int y);
void set_rect(struct rect *r, int x, int y, int width, int height);

struct picture { int strips; int height; const int *colours; const int *masks; };
struct font { struct gr_font letters; const char *first; const char *second; const char *others; };

extern const struct picture win_icons[];
extern const struct picture win_small[];
extern const struct font win_plain;
extern const struct font win_bold;

enum { I_PROGRAMS, I_FILES, I_NOTES, I_CALC, I_PAINT, I_CLOCK, I_TERMINAL, I_SYSTEM, I_COLOURS, I_DIAG, I_PROGRAM,
       I_SAMPLE, I_QUESTION, I_NOTICE, I_WARNING, I_PROBLEM, I_CALENDAR, I_CARDS, I_CHARMAP, I_CHART, I_LOGIC, I_MUSIC,
       I_TASKS, I_VIEW, I_WEB };
enum { S_FOLDER, S_TEXT, S_PROGRAM, S_DATA, S_PICTURE, S_UP,
       S_BRUSH };                     /* and the other tools of the paint program */
enum { P_ARROW, P_BEAM, P_BUSY, P_CROSS, P_ACROSS, P_DOWN, P_CORNER };

#define STRIP       72                 /* a part of this height can be drawn out of sight */
#define ICON_WIDTH  36                 /* a drawing of 32 pixels with some room beside it */
#define ICON_HEIGHT 32
#define LINE        12                 /* height of a line of text */
#define CELL_WIDTH  6                  /* a letter of the terminal and of notes */
#define CELL_HEIGHT 10

int  screen_start(void);               /* negative: there is no picture */
void screen_stop(void);
void screen_colours(void);             /* mixes the six colours as `settings` says */

/* Between open and shut everything is drawn in one part of the screen, and nothing outside of it can change. A small
   part is drawn where nobody sees it and shown when it is ready, so nothing flickers. */
void screen_open(const struct rect *part);
void screen_shut(void);
int  screen_limit(const struct rect *area);    /* draw only inside; 0,0 is its corner now. 0: nothing of it is visible */
int  is_visible(int x, int y, int width, int height);    /* does this rectangle touch the part that is painted? */
void d_limit(int x, int y, int width, int height);       /* inside the present area; d_free() ends it */
void d_free(void);

/* Drawing. x and y count from the corner of the area. */
void d_fill(int x, int y, int width, int height, int color);
void d_box(int x, int y, int width, int height, int color);
void d_line(int x1, int y1, int x2, int y2, int color);
void d_raised(int x, int y, int width, int height);      /* a plate that stands out ... */
void d_sunken(int x, int y, int width, int height, int color);  /* ... and a field that lies deeper, one pixel each */
void d_button(int x, int y, int width, int height, int down);
int  d_text(int x, int y, const char *text, int color);  /* returns the next x */
int  d_bold(int x, int y, const char *text, int color);
int  d_label(int x, int y, const char *text, int color); /* & marks the letter of the key: it gets a line below */
void d_text_in(int x, int y, int width, const char *text, int color);      /* ends with ... when it is too long */
void d_picture(int x, int y, const struct picture *p);   /* x is rounded down to a multiple of 3 */
void d_cells(int x, int y, const int *cells, int count); /* characters with attributes, as on a text screen */
const int *cell_mask(int c);           /* such a letter: ten words, 13 in each of six pixels that belong to it */
int  win_run(const char *from, int value, int count);     /* so many trytes from here on are `value` */
void d_rows(const struct rect *r, const char *rows, int count);  /* rows as wide as the screen, again and again */
void d_bitmap(int x, int y, int width, int height, const char *from);      /* what gr_save has taken */
int  text_width(const char *text);
int  bold_width(const char *text);
int  text_fit(const char *text, int x);        /* the number of the letter gap nearest to x */
int  label_width(const char *text);
int  label_key(const char *text);      /* the letter behind &, as a capital, or 0 */

void pointer_move(int x, int y);
void pointer_shape(int shape);
void pointer_hide(void);
void pointer_show(void);
void outline(const struct rect *r, int step);  /* 1 draws a frame by turning every trit one state on, -1 takes it back */

/* --- window.c ------------------------------------------------------------------------------------------------- */

/* What a window is told. Its function gets one of these, and two numbers. */
enum {
    W_PAINT,                           /* draw everything that is_visible() */
    W_SIZE,                            /* it has a new size */
    W_KEY,                             /* a: the key, as KEY_CODE() and the others want it. Returns 1 when it was used */
    W_DOWN, W_DOUBLE, W_DRAG, W_UP,    /* the left button. a, b: place. Whoever saw it go down gets all until it is up */
    W_RIGHT,                           /* the right button went down */
    W_WHEEL,                           /* a: rows */
    W_MOVE,                            /* the pointer goes over it. Returns its shape */
    W_COMMAND,                         /* a: number of a menu entry or a control, b: what happened to a list */
    W_STATE,                           /* a: number of a menu entry. Returns -1 not now, 0, or 1 with a tick */
    W_TIMER,
    W_FOCUS,                           /* a: 1 it has the keys now, 0 not any more */
    W_CLOSE,                           /* it shall close. Returns 1 to stay open */
    W_GONE                             /* it is closed: give back the memory */
};

struct window;
typedef int (*window_function)(struct window *w, int what, int a, int b);

struct entry { const char *text; const char *keys; int key; int id; };     /* text "-" is a line, NULL the end */
struct menu { const char *name; const struct entry *entries; };            /* name NULL is the end */
#define KEYS(code, mods) ((code) + 243 * (mods))         /* for the field `key`; the same as KEY_HIGH() of an event */

enum { NORMAL, LARGE, SMALL };         /* SMALL: an icon on the desktop */
#define F_SIZE    1                    /* flags: its size can change */
#define F_DIALOG  3                    /* no buttons but the cross; the windows below have to wait */
#define F_POPUP   9                    /* no frame at all: a menu */

#define MOST_WINDOWS 24
#define BORDER 3
#define TITLE  18
#define BAR    17                      /* height of a menu bar */

struct window {
    int used;
    window_function run;
    void *data;
    char title[60];
    int icon;
    int flags;
    int state;
    int was_large;                     /* before it became an icon */
    struct rect frame;                 /* on the screen; left and right are multiples of 3, so moving is fast */
    struct rect inner;                 /* the area of the program */
    struct rect normal;                /* the frame while it is large */
    int paper;                         /* the colour of the area; GR_NONE: the program paints all of it */
    int width;                         /* of the area */
    int height;
    int least_width;
    int least_height;
    int most_width;                    /* 0: as large as the screen */
    int most_height;
    const struct menu *menus;
    int open_menu;                     /* the one that is open + 1 */
    struct control *controls;
    int count;
    int focus;                         /* the control that has the keys, or -1 */
    int timer;                         /* dos_millis() at which it wants W_TIMER, 0 for never */
    int place;                         /* of its icon on the desktop */
    int result;                        /* of a dialog */
    int over;                          /* a dialog has its answer */
};

extern struct window *order[MOST_WINDOWS];     /* the visible ones; the last is on top */
extern int shown;
extern struct window windows[MOST_WINDOWS];

struct window *window_open(const char *title, int icon, int flags, int width, int height, window_function run, void *data);
int  window_close(struct window *w);   /* asks the program; 1 when it is closed */
void window_drop(struct window *w);    /* does not ask */
void window_title(struct window *w, const char *title);
void window_menus(struct window *w, const struct menu *menus);
void window_controls(struct window *w, struct control *controls, int count);
void window_place(struct window *w, int x, int y, int width, int height);  /* the frame */
void window_center(struct window *w);
void window_state(struct window *w, int state);
void window_raise(struct window *w);
void window_next(int step);
void window_drag(struct window *w, int edges);           /* edges 0: move it */
void window_by_keys(struct window *w, int sizing);
struct window *active(void);
struct window *window_at(int x, int y);
int  send(struct window *w, int what, int a, int b);
void windows_arrange(int beside);      /* 1 side by side, 0 one behind the other */
int  window_press(struct window *w, int part);  /* a button of the title: 1 when the mouse went up over it */

/* The parts of a window, as part_at() tells them. An edge is a sum, for the corners. */
#define EDGE_RIGHT  1
#define EDGE_BOTTOM 3
#define EDGE_LEFT   9
#define EDGE_TOP    27
enum { IN_AREA = 100, IN_TITLE, IN_BAR, IN_FRAME, IN_SMALL, IN_LARGE, IN_CLOSE, IN_BOX };
int  part_at(struct window *w, int x, int y);
struct window *dialog_on_top(void);    /* the others have to wait for it; or NULL */
int  windows_held(void);               /* a menu is open or the mouse holds a frame: no window may come or go now */

/* Nothing is drawn at once. What has changed is noted, and when there is nothing else to do paint() draws it. */
void damage(const struct rect *r);     /* on the screen */
void window_changed(struct window *w); /* all of its area */
void window_part(struct window *w, int x, int y, int width, int height);
void window_scroll(struct window *w, int x, int y, int width, int height, int by);     /* up by so many pixels */
void window_frame(struct window *w);
void paint(void);

/* --- event.c -------------------------------------------------------------------------------------------------- */

enum { E_KEY = 1, E_MOVE, E_DOWN, E_DOUBLE, E_RIGHT, E_UP, E_WHEEL };
struct event { int kind; int key; int x; int y; int wheel; };

extern int mouse_x;
extern int mouse_y;
extern int mouse_down;                 /* the left button */
extern int mods;                       /* MOD_ keys at the last event with a key or button */
extern int leaving;                    /* WIN comes to an end */
extern int repeating;                  /* set at W_DOWN: W_DRAG comes again and again, also when the mouse lies still */

void next_event(struct event *e);      /* waits; timers, terminals and painting go on meanwhile */

/* --- desktop.c, main.c ---------------------------------------------------------------------------------------- */

#define PATTERNS 6
void desktop_make(void);               /* after a change of the pattern */
void desktop_paint(const struct rect *r);
void desktop_mouse(struct event *e);
void desktop_icon(struct window *w);   /* it has come or gone */
void dispatch(struct event *e);        /* gives it to the window that it is for */
void leave(void);

/* --- control.c ------------------------------------------------------------------------------------------------ */

enum { C_LABEL, C_BUTTON, C_CHECK, C_CHOICE, C_FIELD, C_LIST, C_GROUP, C_SCROLL,
       C_OWN };                        /* the window draws it and gets its mouse and keys; it only takes part in the focus */

struct control {
    int kind;
    int id;                            /* what W_COMMAND says */
    int x; int y; int width; int height;
    char *text;                        /* a field: its buffer */
    int value;                         /* check and choice: 1 on. List: the chosen row, -1 none. Scroll bar: the place.
                                          Field: 1 the window is told EDITED after each key */
    int count;                         /* list: rows. Scroll bar: the last place. Field: size of the buffer */
    int off;                           /* it cannot be used now */
    int top;                           /* list: the first visible row. Field: the first visible pixel */
    int caret;                         /* field: before this character */
    int anchor;                        /* the selection is between caret and anchor */
    int page;                          /* scroll bar: how far a click beside the thumb goes */
    const int *tabs;                   /* list: places of the columns; negative: the text ends there */
    const char *(*row)(struct window *w, int number, int *picture);   /* list: the text of a row, \t between columns */
};

#define CHOSEN 1                       /* b of W_COMMAND of a list: another row ... */
#define TAKEN  2                       /* ... or Enter or a double click */
#define EDITED 3

extern struct control *asked_list;     /* while its row() runs: a window may have several lists with one function */

void controls_paint(struct window *w);
int  controls_mouse(struct window *w, int what, int x, int y);     /* 1 when it was for a control */
int  controls_key(struct window *w, int key);
struct control *control_of(struct window *w, int id);
void control_changed(struct window *w, struct control *c);
void control_focus(struct window *w, int id);
void focus_at(struct window *w, int number);              /* the same by its place in the array */
void controls_count(struct window *w, int count);        /* controls have come, gone or been switched off: the focus stays when it can */
void controls_forget(struct window *w);        /* no button is held on one of them any more */
void field_set(struct window *w, struct control *c, const char *text);     /* all of it selected */
void list_show(struct window *w, struct control *c, int row);      /* chooses it and scrolls to it */

/* A scroll bar that a program draws in its own area */
struct scroll { int x; int y; int length; int down; int place; int last; int page; };
#define SCROLL_WIDTH 15
void scroll_paint(const struct scroll *s);
int  scroll_mouse(const struct scroll *s, int what, int x, int y, int step);       /* the new place, or -1: not for it */

/* --- menu.c, dialog.c, choose.c, clip.c ------------------------------------------------------------------------- */

void menu_bar_paint(struct window *w);
int  menu_at(struct window *w, int x);         /* of the bar; x in the window; -1 none */
void menu_run(struct window *w, int number, int by_key);
int  menu_key(struct window *w, int key);      /* 1 when it was the key of an entry or opened a menu */
void menu_of_window(struct window *w);         /* the one behind the box at the left end of the title */

int  message(int icon, const char *title, const char *text, const char *buttons);     /* "&Yes|&No"; the last for Esc */
int  ask_text(const char *title, const char *text, char *answer, int size);           /* 1 OK, 0 Esc */
void problem(const char *what, int error);
int  dialog_run(struct window *w);     /* until w->over; returns w->result and closes it */
void dialog_end(struct window *w, int result);
void about(void);

int  choose_file(const char *title, char *path, const char *pattern, int saving);     /* path: PATH_MAX trytes */

int  clip_set(const char *text, int length);           /* 0 when there is no memory */
extern char *clip_text;
extern int clip_length;

/* --- the programs ----------------------------------------------------------------------------------------------- */

void manager_open(void);
void files_open(const char *folder);
void notes_open(const char *path);     /* NULL for an empty page */
void calc_open(void);
void paint_open(const char *path);
void clock_open(void);
void system_open(void);
void settings_open(void);
void diag_open(void);
int  diag_console(void);               /* the console in which a test runs unseen, or 0: it is no terminal */
void open_path(const char *path);      /* by its kind: a folder, a program, a text, a picture */
int  is_text(const char *path);        /* 1 yes, 0 no, or an error */
void files_again(const char *made);     /* all windows of Files read their folder again. made: a new file to choose, or NULL */
void files_progress(void);             /* they show how far jobs.c is */

/* terminal.c */
int  terminal_open(const char *title, const char *path, char **argv, int cols, int rows);
void terminal_shell(void);
void terminal_command(const char *line);
void terminal_program(const char *path);
int  terminal_named(char **argv);      /* a program by its name, with arguments; 0: there is none */
void terminals_look(int everything);
void terminals_focus(void);
int  terminals_busy(void);             /* how many programs run in them that are not just a waiting shell */

/* canvas.c */
struct canvas { int width; int height; int row; char *pixels; };       /* row: trytes from one row to the next */
int  canvas_make(struct canvas *c, int width, int height);     /* white; 0: no memory. width is a multiple of 3 */
void canvas_fill(struct canvas *c, int x, int y, int width, int height, int color);
void canvas_line(struct canvas *c, int x1, int y1, int x2, int y2, int color);
void canvas_circle(struct canvas *c, int x, int y, int radius, int color);     /* filled when the radius is negative */
void canvas_dots(struct canvas *c, int x, int y, int count, const char *dots);     /* three pixels in each tryte */
void canvas_text(struct canvas *c, int x, int y, const char *text, int color);

/* guest.c */
int  program_icon(const char *name);   /* manager.c: of a program with windows */
int  guest_program(const char *path);  /* 1: it was built with gui.h and brings its own windows */
int  guest_start(const char *path, char **argv);
int  guest_adopt(int console, int terminal);   /* 1: this new console is a guest in that terminal */
int  guest_has(int console);
int  guest_not_ready(struct window *w);  /* keys have to wait */
int  guests_look(void);                /* returns the milliseconds until the next look */
int  guests_busy(void);                /* how many run without a terminal */
struct window *guest_instead(struct window *w);        /* the question of the same program that must be answered first */

/* work.c */
struct item { char name[17]; char folder; char read_only; int size; int date; int time; };
int  folder_read(const char *folder, const char *pattern, struct item **items);    /* how many, or an error; from malloc */
void number_text(char *to, int number);        /* with commas */
int  copy_file(const char *from, const char *to);              /* these three only for jobs.c */
int  copy_tree(const char *from, const char *to);
int  join_path(char *path, const char *folder, const char *name);
int  delete_tree(const char *path);
int  lies_inside(const char *to, const char *from);
int  save_file(const char *path, const char *from, int length);    /* all of it, or the old file stays as it was */
int  load_file(const char *path, char **to, int most);             /* its length, or an error; *to is from malloc */

/* jobs.c: work that takes long */
enum { J_COPY, J_MOVE, J_DELETE };
struct job { int what; int folder; int size; char from[PATH_MAX]; char to[PATH_MAX]; };
int  job_add(int what, int folder, int size, const char *from, const char *to);    /* 0: too much is waiting already */
int  job_makes(const char *path);      /* there will be a file of this name */
int  job_text(char *to, int size);     /* what is going on; 0: nothing */
int  job_goes_on(int trytes, int files);       /* for work.c: so much more is done. 0: stop */
int  jobs_busy(void);
int  jobs_look(void);                  /* returns the milliseconds until the next look */
void jobs_stop(void);
void jobs_end(void);

/* settings.c */
struct settings { int desk; int title; int pattern; int bell; };
extern struct settings settings;
void settings_load(void);

#endif
