/* tb.h - what the parts of TB know of each other.

   basic.c, token.c, state.c   the interpreter: the files of os/bin/basic
   edit.c, menu.c              the editor: the files of os/bin/edit
   engine.c     runs the interpreter for the others, which know only engine.h
   tidy.c       capitals and spaces
   main.c       start, the event loop, the keys
   menus.c      the menus and what stands in the frames
   command.c    the commands behind the menus
   pieces.c     the program: a text for the main program and one for each SUB and FUNCTION
   check.c      looks at a line when the cursor leaves it
   session.c    running, stopping, breakpoints, watches
   immediate.c  the lower window
   output.c     the screen of the program */
#ifndef TB_H
#define TB_H

#include "../edit/edit.h"
#include "engine.h"

/* Commands that EDIT does not have */
enum {
    M_NEW_SUB = 100, M_NEW_FUNCTION, M_LIST, M_NEXT_PIECE, M_START, M_CONTINUE, M_CHECK, M_STEP, M_OVER, M_TO_CURSOR,
    M_BREAKPOINT, M_NO_BREAKPOINTS, M_NEXT_STATEMENT, M_ADD_WATCH, M_DELETE_WATCH, M_CALLS, M_CHECK_LINES, M_TIDY,
    M_HELP_INDEX, M_HELP_TB
};

#define PROGRAM   (&views[0])          /* the window with the program */
#define IMMEDIATE (&views[1])

/* --- pieces.c --- */

struct piece {
    struct doc *doc;
    int cursor;                        /* where the cursor was when it was shown last */
    int top;
    int gap;                           /* made here: an empty line goes in front of it */
    int row;                           /* of its first line in the whole program, from 1; see pieces_join() */
    int then;                          /* doc->position when the program was translated, or -1 */
};
#define MOST_PIECES 100
extern struct piece pieces[];          /* the first is the main program */
extern int piece_count;
extern int shown;                      /* the one in the window */
extern char program_path[PATH_MAX];

int  keep_program(void);               /* asks before the program is given up; 0: do not go on */
int  pieces_open(const char *path);    /* 1 when it is there now; "" for a new program */
int  pieces_modified(void);
int  pieces_save(const char *path);
struct doc *pieces_join(void);         /* the whole program as one text, or NULL without memory */
void pieces_settle(void);              /* a SUB that was pasted into another text gets its own */
int  piece_header(int piece, char *name);                  /* its line that begins with SUB, or -1 */
void piece_show(int piece);
int  piece_with(struct doc *d);        /* or -1 */
int  piece_named(const char *name);    /* or -1 */
int  piece_new(const char *header);    /* its number, or -1 after a message */
void piece_delete(int piece);
int  piece_at(int row, int *line);     /* where a row of the whole program is */
void pieces_dialog(void);

/* --- main.c --- */

void handle(struct event *e);

/* --- check.c --- */

void look_after(struct event *e);      /* handles the event, then looks at the lines that it left */
void look_at_cursor(void);             /* before the program runs */
void forget_check(void);               /* what was changed was changed by undo */
int  check_shown(void);                /* the message of a line with a mistake, when the cursor is on it */

/* --- session.c --- */

extern int paused;                     /* a program has stopped and can go on */
int  session_current(void);            /* the program is still the one that was translated */
void session_forget(void);             /* the translated program is gone */
void session_changed(struct doc *d, int before);           /* a text has changed; its position before that */
int  session_translate(int aloud);     /* 1, or 0 after a message */
void session_start(int how);
void session_go(int how);              /* starts the program when none is paused */
void session_show(void);               /* where it has stopped */
void next_statement(void);
void toggle_breakpoint(void);
void clear_breakpoints(void);
int  has_breakpoint(struct doc *d, int line);
int  is_running_line(struct doc *d, int line);
void breakpoints_forget(struct doc *d);
void breakpoints_away(void);           /* before the text is cut into pieces anew: as rows of the whole program */
void breakpoints_back(void);
void watch_dialog(void);
void unwatch_dialog(void);
void watches_update(void);
extern int watch_count;
void calls_box(void);

/* --- immediate.c --- */

int  immediate_open(void);
void immediate_enter(void);            /* carries the line at the cursor out */

/* --- output.c --- */

void output_begin(int fresh);          /* the program gets the screen */
void output_end(const char *note);     /* and we have it again. A note waits for a key */
void output_look(void);                /* F4 */

#endif
