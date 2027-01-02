/* tide.h - what the parts of TIDE know of each other.

   edit.c, menu.c, windows.c   the editor: the files of os/bin/edit
   view.c       the windows of EDIT with marks and hints
   types.c      what stands in front of a point?
   complete.c   the list at the cursor, and the arguments of a call
   outline.c    the parts of the program
   build.c      the compiler, as in EDIT, and the tests of the program
   insert.c     whole blocks, and the first program
   main.c       start, the event loop, the keys
   menus.c      the menus and what stands in the frames
   command.c    the commands behind the menus
   scan.c       the program that is written: its blocks and names
   words.c      the words of Tercet: C:\HELP\TIDE.HLP is the one table of them, for people and for us */
#ifndef TIDE_H
#define TIDE_H

#include "../edit/edit.h"

/* A switch of TB that TIDE uses for something else: the list comes by itself behind a point. */
#define after_point tidy

/* Commands that EDIT does not have */
enum {
    M_HELP_INDEX = 100, M_HELP_TIDE, M_HELP_MISTAKES, M_FIRST, M_OUTLINE, M_TESTS,
       M_GO, M_STEP, M_OVER, M_TO_CURSOR, M_END, M_BREAK, M_NO_BREAKS, M_WATCHES, M_CHANGES, M_COMPLETE, M_CHECK_LINES, M_AFTER_POINT,
    M_BLOCK = 130                      /* and those behind it: one for each block of insert.c */
};

/* --- scan.c --- */

/* Blocks, in the order of block_names[]. B_LINE holds the names that live in one line only. */
enum {
    B_IF, B_WHILE, B_FOR, B_MATCH, B_FUN, B_FN, B_CLASS, B_ROLE, B_NEW, B_PROP, B_TRY, B_TABLE, B_PACKED, B_WINDOW, B_ON, B_EVERY,
    B_AFTER, B_CHOICE, B_DEFER, B_WHEN, B_ONCE, B_TOGETHER, B_GRAPHICS, B_AT, B_TEST, B_LINE
};
struct scope {
    int kind;
    int line;                          /* the first and the last one, from 0; last is -1 while it is open */
    int last;
    int parent;                        /* or -1 */
    int brackets;                      /* open around it */
    int owner;                         /* the symbol of a function or class, or -1 */
    int arms;                          /* match: its arms are statements. table: its columns were read. B_LINE: what it is + 1, or 0 */
};
extern struct scope *blocks;
extern int block_count;
const char *block_name(int kind);
int  is_class(int kind);              /* a block with members */

/* From S_FIELD on they can be used above the line where they stand. */
enum { S_LET, S_VAR, S_LIVE, S_PARAM, S_ITEM, S_EVENT, S_WATCH, S_FIELD, S_PROP, S_METHOD, S_CONTROL, S_FUN, S_CLASS, S_CASE, S_TABLE };
struct symbol {
    int kind;
    int name;
    int line;
    int column;
    int block;                         /* in which it is known, or -1: everywhere */
};
extern struct symbol *symbols;
extern int symbol_count;

/* What a light look finds. `other` is a block or a name. */
enum { X_OPEN_TEXT, X_NO_END, X_WRONG_END, X_END_TOO_MANY, X_UNKNOWN };
#define MOST_MISTAKES 30
struct problem_here { int line; int column; int what; int other; };
extern struct problem_here *mistakes;
extern int mistake_count;
extern int outside_file;

#define MOST_PIECES 243
struct piece { int kind; int at; int length; int name; };
extern struct piece pieces[];          /* of the line that was cut last */
extern int piece_count;
extern int open_text;
int  cut(const char *s);
int  skip_text(const char *s, int i);

void names_start(void);
int  name_find(const char *s, int count);                  /* its number, or -1 */
int  name_number(const char *s, int count);                /* makes one when there is none; -1 without memory */
const char *name_text(int name);
void name_known(int name);             /* it belongs to the language */
void names_fixed(void);
int  is_declared(int name);
int  near_name(int name);              /* one that looks alike, or -1 */

void scan_forget(void);
void scan_rest(void);
void scan_changed(struct doc *d, int line);
int  scan_some(struct doc *d, int lines);                  /* 1: nothing is left to do */
int  scan_all(struct doc *d, int patient);                 /* 0: a key came, or there is no memory */
int  scan_ready(struct doc *d);
int  block_at(int line);               /* the innermost one, or -1 */
int  visible(struct symbol *s, int line, int block);
struct symbol *meaning(int name, int line);
int  unknown_use(int i, int *name, int *line, int *column);

/* --- words.c --- */

/* A line of a help page in front of its example: "l.add(x)      puts x at the end". */
struct word {
    char *form;
    char *meaning;
    char *page;
    int  name;
    int  of;                           /* what stands in front of the point: t, l, m, w, x or clock, file ...; or -1 */
    int  event;                        /* 1: a kind of event behind `on` */
};
extern struct word *words;
extern int word_count;
int  words_some(void);                 /* reads a few pages of the file. 1: everything is there, or there is no file */
int  words_load(void);                 /* all at once; 0 when there is no file. Then the editor does without */
void words_rest(void);                 /* gives the memory back for a while */
struct word *word_for(int name);       /* the entry of a word of the language that stands alone, or NULL */

char *lesson(int *length);             /* the page "lesson" */
const char *mistake_page(const char *message);             /* the help page about a message of the compiler, or NULL */

/* --- types.c --- */

#define TYPE_SIZE 62
#define TEXT_SIZE 243                  /* longer lines are looked at up to here */
int  class_named(const char *name);    /* the block of a class, choice, window, packed or table; or -1 */
int  parents_of(int b, int *to, int most);
struct symbol *member_named(int b, int name, int deep);
void symbol_type(struct symbol *s, char *type, int deep);
void type_before(struct doc *d, int line, const char *text, int from, char *type);
void type_of_symbol(struct doc *d, struct symbol *s, char *type);

/* --- complete.c --- */

void copy_line(struct doc *d, int line, char *to);         /* up to TEXT_SIZE - 1 characters */
void symbol_form(struct doc *d, struct symbol *s, char *to, int size);
int  complete(struct event *e, int asked);                 /* 1: `e` came meanwhile and is not dealt with yet */
int  call_hint(char *form, int size, char *meaning, int room, int *from, int *to);

/* --- view.c --- */

void key_seen(void);
void program_forget(void);
int  know_program(int patient);        /* 0: a key came first */
int  next_mark(int step);
const char *mark_page(void);           /* the help page about the mark at the cursor, or NULL */

/* --- outline.c --- */

void outline(void);
int  test_line(const char *name);

/* --- debug.c --- */
enum { DEBUG_OFF, DEBUG_RUNNING, DEBUG_STOPPED };
extern int debug_state;

int  has_break(struct doc *d, int line);
int  is_here(struct doc *d, int line);                     /* the program is stopped there */
void toggle_break(int line);
void toggle_change(void);              /* stop when the variable at the cursor changes */
void drop_breaks(struct doc *d);       /* NULL: all */
void breaks_moved(struct doc *d, int line, int lines_out, int lines_in);
int  wants_debugger(struct doc *d);
void debug_go(int command);            /* M_GO, M_STEP, M_OVER, M_TO_CURSOR */
int  debug_look(void);                 /* for idle_work: 1 when something has happened */
void stop_debugging(const char *why);
void show_program(void);
void show_watches(void);

/* --- build.c --- */

struct doc *debug_translate(void);
int  start_in_window(char *path, int window);
void keep_output(int *page);
void show_output(struct doc *d, int code);
void find_failure(int code);
void run_ordinary(int command);
int  text_lines(int *text, char **to, int most);
void list_values(int *text);

void run_tests(void);
int  problem_good(void);               /* the chosen message says that a test was good */
const char *problem_here(void);        /* the chosen message, when the list has the keys or the cursor is in its line; or NULL */

/* --- insert.c --- */

void insert_block(int which);          /* the commands M_BLOCK on */
void first_program(void);

/* --- main.c --- */

extern struct event kept_event;        /* kind 0: none */

/* --- windows.c: the commands of EDIT --- */

void edit_command(int command);
int  edit_enabled(int command);
int  edit_checked(int command);

#endif
