/* engine.h - what the editor's side of TB may know about the interpreter. The two never see each other's header files:
   both have a `struct text`, a `view` and other names of their own. */
#ifndef ENGINE_H
#define ENGINE_H

#define LINE_MOST 242                  /* characters in a line of BASIC */

/* How a run came to rest */
enum { R_ENDED, R_STOPPED, R_PAUSED, R_ERROR, R_LEFT, R_CHAIN };
/* How far it is to go */
enum { GO, GO_STEP, GO_OVER, GO_TO };

/* The place of the last error or the last stop: a row of the text that engine_line() was given, from 1, and a column.
   0: it has no place. */
extern int engine_row;
extern int engine_column;
const char *engine_message(void);

/* The program is given line by line, then translated: 1, or 0 after an error */
void engine_begin(void);
int  engine_line(char *text);
int  engine_translate(void);

void engine_screen(void);              /* a new screen: BASIC looks where its cursor is */
void engine_start(void);               /* the first statement is the next one */
int  engine_go(int how, int row, const char *stops);       /* stops[row] is 1 where there is a breakpoint; NULL: none */
int  engine_can_go(void);
int  engine_next(int row);             /* the next statement will be the one in this row: 1, or 0 after an error */
void engine_close(void);               /* files, memory, picture */
int  engine_graphics(void);
void engine_picture_back(void);        /* TB has put the picture back: its VIEW counts again, */
void engine_colours(int own);          /* and its PALETTE, or the usual one */
const char *engine_chain_name(void);   /* after R_CHAIN: the program that comes next */
int  engine_start_common(void);        /* when it is translated: gives it the variables in COMMON; 0 after an error */
void engine_chain_lost(void);          /* or it did not come */
void engine_command_word(const char *word);                 /* one more for COMMAND$ */
void engine_no_graphics(void);         /* the picture is not on the screen any more, because the program has ended */

/* A line of its own. `print` gets what it prints; when it needs a whole screen, `screen` is called once, and from then on
   it prints there. */
int  engine_immediate(char *line, void (*print)(const char *, int), void (*screen)(void));
int  engine_watch(char *expression, char *value, int size);                /* 1, or 0 and the message */
const char *engine_routine(int depth); /* the SUB that runs, with depth 1 its caller ...; "" the main program, NULL: no more */
int  engine_call_row(int depth);       /* the row with the call, 0 for one from the immediate window */

/* Looking at one line alone. This gives up the translated program. */
void engine_check_begin(void);
int  engine_check_routine(char *header);                   /* "SUB Name (a, b)": its number, or 0 */
int  engine_check(char *line, int routine);
int  engine_tidy(const char *line, char *to);              /* 1 when `to`, 243 characters, differs from the line */

/* 0, or 1 for SUB and 2 for FUNCTION at the start of the line, with its name. -1 for END SUB and END FUNCTION */
int  engine_header(const char *line, char *name);
#define NAME_ROOM 32

#endif
