/* edit.h - what the parts of EDIT know about each other.

   main.c      start, the event loop, which key does what
   command.c   the commands behind the menus
   common.c    those of them that TB has, too
   menu.c      the menu bar
   dialog.c    dialogs made of fields, lists, check boxes and buttons
   screen.c    events, colours, saving and restoring parts of the screen
   text.c      the text of a file
   document.c  a file: loading, saving, changes, undo
   view.c      a window that shows a file, and repaints only what changed
   syntax.c    colours for C, BASIC, assembly and batch files
   edit.c      moving, selecting and typing
   search.c    find and change
   files.c     the dialogs for opening and saving
   options.c   tab width, colours and the file that remembers them
   menus.c     the menus and other things that are not the same in TB (os/bin/tb), which shares most of these files
   build.c     compiling, running and the list of errors
   help.c      the help pages */
#ifndef EDIT_H
#define EDIT_H

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>
#include <conio.h>
#include "text.h"

#define LONGEST   1000                 /* characters in a line */
#define TEXT_COLS (con.cols - 2)       /* columns of text in a window: 1 .. 78 on a whole screen */
#define MAX_ROWS  25

/* --- screen.c --- */

/* What a colour is for. The first ones are also what syntax.c gives to each character. */
enum {
    C_TEXT, C_KEYWORD, C_TYPE, C_NUMBER, C_STRING, C_COMMENT, C_DIRECTIVE, C_SELECTED, C_MATCH, C_ERROR, C_STOP, C_RUNNING,
    C_FRAME, C_TITLE, C_ACTIVE, C_SCROLL,
    C_MENU, C_MENU_KEY, C_MENU_ON, C_MENU_ON_KEY, C_MENU_OFF, C_MENU_ON_OFF,
    C_STATUS, C_STATUS_KEY, C_DIALOG, C_DIALOG_KEY, C_FIELD, C_BUTTON, C_BUTTON_ON, C_SHADOW, C_COUNT
};

enum { E_KEY = 1, E_DOWN, E_DRAG, E_UP, E_DOUBLE, E_WHEEL, E_ALT, E_SIZE };

struct event {
    int kind;
    int code;                          /* keys: see sys.h */
    int ch;                            /* the character, 0 for keys without one */
    int shift;
    int ctrl;
    int alt;
    int col;                           /* mouse */
    int row;
    int wheel;                         /* positive is down */
};

extern int attr[C_COUNT];
extern const char *scheme_names[];
extern int screen_lost;                /* a covered part could not be kept, so everything must be painted again */

extern int covered;                    /* number of boxes on top of the windows */

void set_scheme(int scheme);
extern int seen_cols;                  /* the size of the window. con.cols and con.rows are never below 40 and 12 */
extern int seen_rows;
int  follow_size(void);                /* 1 when the window has another size now */
void next_event(struct event *e);      /* waits, and lets idle_work() use the time */
int  event_waiting(void);
int  cover(int col, int row, int width, int height);    /* remembers a part of the screen */
void uncover(void);                    /* and puts the last one back */
void draw_box(int col, int row, int width, int height, const char *title, int kind);
void open_box(int width, int height, const char *title, int *col, int *row);     /* a dialog in the middle */
int  put_label(int col, int row, const char *text, int colour, int key_colour);  /* & marks the key; returns the end */
int  label_key(const char *text);      /* the letter behind the &, in upper case, or 0 */
int  label_width(const char *text);

/* --- dialog.c --- */

enum { D_TEXT, D_FIELD, D_CHECK, D_RADIO, D_LIST, D_BUTTON };

struct control {
    int  kind;
    int  col;                          /* inside the dialog */
    int  row;
    int  width;                        /* of the field or list; 0 for the others */
    int  height;                       /* lists */
    const char *label;                 /* fields: to the left; lists: above */
    char *text;                        /* fields: what is edited */
    int  size;
    int  value;                        /* check and radio: 0 or 1; lists: the chosen line, -1 for none */
    int  count;                        /* lists: number of lines */
    char *(*item)(int index);
    int  at;                           /* fields: cursor; lists: first visible line */
    int  first;                        /* fields: first visible character */
    int  fresh;                        /* fields: typing replaces everything */
};

struct dialog {
    const char *title;
    int  width;
    int  height;
    struct control *controls;
    int  count;
    int  focus;
    int  (*pressed)(struct dialog *d, int index);       /* before a button closes the dialog; 1 keeps it open */
    void (*moved)(struct dialog *d, int index);         /* another line of a list was chosen */
    int  col;                          /* filled in by dialog_run: where column 0 and row 0 are on the screen */
    int  row;
    int  box[4];                       /* what the screen shows of it: column, row, width, height */
    int  small;                        /* the window has no room for all of it. Then col and row move */
};

int  dialog_run(struct dialog *d);     /* index of the button, or -1 for Esc */
void dialog_paint(struct dialog *d, int index);
int  message(const char *title, const char *text, const char *buttons);   /* "&Yes|&No"; the button, or -1 */
int  complain(const char *what, int error);             /* shows a system error; returns 0 */

/* --- document.c --- */

enum { LANG_NONE, LANG_C, LANG_ASM, LANG_BAT, LANG_BAS, LANG_TCT };

struct change;

struct doc {
    struct text *text;
    char path[PATH_MAX];               /* "" for a new file */
    int  language;
    int  crlf;                         /* lines end with CR LF on the disk */
    int  readonly;
    int  marked;                       /* line with an error, or -1 */
    struct change *undo;               /* the newest change comes first */
    struct change *oldest;
    struct change *redo;
    int  undo_size;                    /* memory used by the undo list */
    int  group;                        /* changes with the same number are undone together */
    int  typed;                        /* where the next typed character would continue the last change, or -1 */
    int  position;                     /* changes made since the start ... */
    int  saved;                        /* ... and how many there were when the file was saved */
};

extern struct doc *docs[2];

struct doc *doc_new(void);
void doc_free(struct doc *d);
int  doc_modified(struct doc *d);
char *doc_name(struct doc *d);         /* without the folder */
void doc_set_path(struct doc *d, const char *path);     /* also chooses the language */
int  doc_load(struct doc *d, const char *path);         /* 1, or 0 after a message */
int  doc_save(struct doc *d, const char *path);         /* 1, or 0 after a message */
void doc_begin(struct doc *d);         /* the changes from here on are undone together */
int  doc_change(struct doc *d, int offset, int remove, const char *s, int insert);  /* 0: refused */
int  doc_too_long(struct doc *d, int offset, int remove, const char *s, int insert);  /* 1: a line would be */
int  doc_undo(struct doc *d);          /* the new place for the cursor, or -1 */
int  doc_redo(struct doc *d);
void doc_forget(struct doc *d);        /* throws the undo list away */
void full_path(const char *name, char *path);

/* --- view.c --- */

struct view {
    struct doc *doc;
    int  row;                          /* of the title */
    int  rows;                         /* of text; 0 when the window is not on the screen */
    int  top;                          /* first line and first column that are visible */
    int  left;
    int  cursor;
    int  anchor;                       /* other end of the selection, or -1 */
    int  goal;                         /* column that up and down try to keep, or -1 */
    int  line;                         /* the cursor again; view_place() works these out */
    int  start;                        /* offset where its line begins */
    int  column;                       /* on the screen, tabs counted */
    /* what the screen shows now */
    int  shown_top;
    int  shown_left;
    int  from;                         /* selection, -1 for none */
    int  to;
    int  match[2];                     /* offsets of a pair of brackets, or -1 */
    int  thumbs;                       /* scroll bars */
    int  title;                        /* 1: paint the title */
    char dirty[MAX_ROWS];              /* rows to paint */
    char state[MAX_ROWS];              /* syntax state in front of the row, -1 when not known */
};

extern struct view views[2];
extern struct view *view;              /* the active one */
extern char line_text[LONGEST + 2];    /* the line read by fetch_line() */

int  fetch_line(struct doc *d, int offset);             /* reads one line into line_text, returns its length */
void view_show(struct view *v, struct doc *d);
void layout(void);                     /* shares the rows out again; everything will be painted */
void move_border(int row);             /* between the two windows */
int  moved_offset(int p, int offset, int remove, int insert);              /* where a place is after a change */
void repaint(void);                    /* marks everything */
void repaint_lines(struct doc *d, int from, int to);
void refresh(void);                    /* brings the screen up to date */
void text_changed(struct doc *d, int offset, int remove, int insert, int line, int lines_out, int lines_in);
void view_place(struct view *v);
void view_center(struct view *v);      /* brings the cursor to the middle when it is not visible */
int  selection(struct view *v, int *from, int *to);     /* 0 when nothing is selected */
int  column_to_offset(struct view *v, int start, int column);
void view_title(struct view *v, char *text, int size);  /* what stands in the frame */
int  line_colour(struct doc *d, int line);              /* of a whole line, such as one with an error, or -1 */
const char *const *status_hints(void);                  /* keys and what they do, for the last row; ends with NULL */
void status(const char *text);         /* a message in the last row, until the next key */
void paint_status(void);
int  idle_work(void);                  /* a small piece of work; 0 when there is nothing to do */

/* --- syntax.c --- */

#define STATE_COMMENT 3                /* inside a C comment. 0 is the normal state */
void syntax_start(void);
int  syntax_language(const char *path);
int  syntax_line(int language, int state, const char *s, int count, char *colours);   /* returns the state behind it */
int  syntax_scan(int state, const char *s, int count);
int  syntax_word(int c);               /* does the character belong to a word? */

/* --- edit.c --- */

extern int overwrite;
extern char *clip;
extern int clip_size;

void go_to(int offset, int select);
void go_line(int line);
int  edit_key(struct event *e);        /* 0 when the key means nothing */
int  edit_pending(void);               /* 1 after Ctrl+K, Ctrl+Q and Ctrl+P: the next key belongs to it */
int  delete_selection(void);
int  copy_selection(void);
int  insert_text(const char *s, int count);             /* replaces the selection */
void edit_paste(void);
void word_at(int offset, int *from, int *to);
int  matching_bracket(struct doc *d, int offset, int limit);
void mouse_edit(struct event *e, struct view *v);
void marks_moved(struct doc *d, int offset, int remove, int insert);
void marks_forget(struct doc *d);

/* --- search.c --- */

extern char find_text[81];
void find_dialog(void);
void change_dialog(void);
void find_again(int backwards);
void goto_dialog(void);

/* --- files.c --- */

extern const char *file_pattern;       /* what the dialogs list at first */
int  open_dialog(char *path, const char *title);        /* 1 when a name was chosen */
int  save_dialog(char *path, const char *title);
int  confirm_overwrite(const char *path);
int  name_ok(const char *path);        /* can a new file have this name? 0 after a message */

/* --- build.c --- */

struct problem { int line; char *file; char *text; };
extern int problem_count;
extern int problem_at;
extern int panel_focus;                /* the keys go to the list of errors */
extern char program_arguments[162];

/* The prompt of BASIC starts EDIT with /B and waits. It takes 330,000 of the 800,000 trytes, so there is no room for a
   second BASIC. F5 and F7 on its program end EDIT, and the exit code tells the prompt what to do. */
#define BASIC_CHECKS 80
#define BASIC_RUNS   81
extern char waiting_program[PATH_MAX];     /* the program of the prompt, or "" */
extern int exit_code;

int  panel_height(void);
void panel_paint(void);
int  panel_event(struct event *e);
void problems_moved(struct doc *d, int line, int delta);
void next_problem(int step);
void clear_problems(void);
int  compile(void);                    /* 1 when there is a program to run */
void run_program(int always_compile);
void output_screen(void);

/* --- help.c --- */

extern const char help_file[];
void help(const char *page);
int  help_lookup(const char *word, char *page);         /* the page that a link with this text leads to; 0: none */
void help_word(void);

/* --- menu.c and command.c --- */

enum {
    M_NONE, M_NEW, M_OPEN, M_SAVE, M_SAVE_AS, M_PRINT, M_EXIT,
    M_UNDO, M_REDO, M_CUT, M_COPY, M_PASTE, M_CLEAR, M_SELECT_ALL,
    M_FIND, M_REPEAT, M_CHANGE, M_GOTO, M_NEXT_ERROR, M_BRACKET,
    M_SPLIT, M_SECOND, M_OUTPUT, M_NEXT_WINDOW, M_GROW, M_SHRINK,
    M_COMPILE, M_RUN, M_BUILD_RUN, M_ARGUMENTS,
    M_OPTIONS, M_TAB, M_INDENT, M_COLOURS, M_SCHEME,
    M_HELP, M_HELP_KEYS, M_HELP_C, M_HELP_ASM, M_HELP_CALLS, M_HELP_WORD, M_ABOUT
};

struct options {
    int tab;
    int indent;
    int colours;
    int scheme;
    int check;                         /* TB: looks for mistakes when the cursor leaves a line */
    int tidy;                          /* TB: and writes the words of BASIC in capitals */
};
extern struct options options;
extern const char editor_name[];          /* build.c is a part of TIDE, too */
extern const char options_file[];
void load_options(void);
void save_options(void);
void tab_dialog(void);
void scheme_dialog(void);
void options_dialog(void);

struct item { const char *text; const char *keys; int command; const char *hint; };
struct menu { const char *title; const struct item *items; int count; int width; };
extern const struct menu menus[];
extern const int menu_count;

void menu_bar(int open);               /* paints it; open is a menu, or -1 */
int  menu_run(int open, int by_mouse); /* the chosen command, or 0 */
int  menu_at(int col);                 /* which menu title is there, or -1 */
int  menu_for_key(int letter);
int  command_enabled(int command);
int  command_checked(int command);
void do_command(int command);
int  keep_changes(struct doc *d);      /* asks before a file is given up; 0: do not go on */
int  open_file(struct view *v, const char *path);       /* 1 when it is there now */
int  save_doc(struct doc *d, int ask_name);             /* 1 when it is on the disk */
int  used_elsewhere(struct doc *d, const char *path);   /* 1 after a message: a window with another text stands for it */
extern int leaving;

/* --- common.c --- */

int  text_command(int command);        /* 0 when it is none of those that work on the text of the active window */
int  text_command_enabled(int command);
int  text_command_checked(int command);
void print_dialog(struct doc *d);

#endif
