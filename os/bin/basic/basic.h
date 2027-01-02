/* basic.h - what the parts of the BASIC interpreter know of each other.

   The way of a program through the files:

       program.c   keeps the lines as text
       token.c     cuts a line into words, numbers and signs
       names.c     variables, arrays, labels, SUBs and FUNCTIONs
       record.c    TYPE: records are cut into single variables
       express.c   translates expressions,
       state.c     simple statements,
       inout.c     PRINT, INPUT and READ,
       block.c     IF, FOR, DO, SUB ...
       compile.c   and a whole program into code: a list of whole numbers
       run.c       a machine with a stack that carries the code out
       trouble.c   the numbers that ERR gives to the errors
       function.c  LEN, MID$, SIN and the others
       screen.c, using.c, input.c, files.c, picture.c   what the statements for in- and output do
       picture.c   SCREEN 1 and 2, draw.c: DRAW, VIEW, WINDOW, PALETTE
       serial.c    the serial port as a file
       classic.c   SHELL, MKDIR, ENVIRON, LSET ...
       events.c    ON TIMER, ON KEY, ON COM and ON PLAY
       music.c     PLAY, and the music behind a program that goes on
       chain.c     CHAIN and COMMON
       real.c, series.c, decimal.c                      numbers with a point
       fail.c      how an error leaves the place where it happens
       main.c      the prompt

   The program TB (os/bin/tb) uses all of these files but main.c. */
#ifndef BASIC_H
#define BASIC_H

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <setjmp.h>
#include <dos.h>
#include "real.h"

/* The three types are three trits, in this order, so that the type of a + b is simply the larger one. */
#define TEXT    -1
#define WHOLE   0
#define REAL    1
#define NOTHING 9                      /* a SUB has no result */

/* --- values (text.c, array.c) --- */

/* A text is shared, not copied: `uses` counts who refers to it. The empty text is NULL. */
struct text {
    int uses;
    int length;
    struct text *next;                 /* all texts hang on one chain, to get rid of them all at once */
    struct text *prev;
    char at[1];                        /* length characters and a 0 */
};

#define MOST_DIMS 4
struct array {
    int type;
    int dims;
    int total;
    int low[MOST_DIMS];
    int count[MOST_DIMS];
    struct array *next;
    struct array *prev;
    char *data;                        /* 2 trytes for each element, 4 when it is a real */
};

/* One place on the stack, or one variable. */
union cell {
    int whole;
    struct real real;
    struct text *text;
    struct array *array;
    char *place;
    struct {                           /* the format of PRINT USING and how far it is used up */
        struct text *text;
        int at;
    } format;
};

struct text *text_make(int length);
struct text *text_from(const char *from, int length);
struct text *text_join(struct text *a, struct text *b);           /* gives up a and b */
void text_drop(struct text *t);
int  text_compare(struct text *a, struct text *b);
int  text_length(struct text *t);
char *text_at(struct text *t);
struct array *array_new(int type, int dims, const int *bounds);   /* bounds: low, high, low, high ... */
void array_resize(struct array *a, int dims, const int *bounds, int keep_old);
void array_free(struct array *a);
char *array_place(struct array *a, int dims, union cell *index);
void store(char *place, int type, union cell *value);             /* gives up the old text */
void free_values(void);                                           /* every text and array there is */

extern jmp_buf way_out;
/* --- errors (fail.c) --- fail() is declared in real.h; none of these return. */
void failf(const char *format, ...);
const char *last_message(void);
void set_message(const char *text);     /* without an error */
int  attempt(void (*work)(void));      /* runs work and catches how it ends: 0, 1 after fail(), or how it left */
void leave(int how);                   /* ends the run: */
#define STOPPED 2                      /* Ctrl+C or STOP; CONT goes on */
#define ENDED   3                      /* END */
#define LEAVING 4                      /* SYSTEM: leave BASIC */
#define CHAINING 6                     /* CHAIN: go on with chain_name */
#define PAUSED  5                      /* a debugger wants to have a look, see at_statement */

/* --- the program as text (program.c) --- */
struct line {
    int  number;                       /* 0: the line has none */
    int  code;                         /* where its code begins */
    int  data;                         /* the first DATA item from here on */
    int  row;                          /* where it stands in its file, from 1: the numbers may order the lines anew */
    char *text;
};
extern struct line *lines;
extern int line_count;
extern int plain;                      /* the file had no line numbers; they are only lent */
extern char program_name[PATH_MAX];
extern int changed;                    /* since it was saved */

void program_clear(void);
void program_enter(int number, const char *text);                 /* empty text: remove the line */
void program_load(const char *name, int number_them);
void program_save(const char *name);
void program_list(int from, int to);
void program_delete(int from, int to);
void program_renumber(int first, int step);
int  program_find(int number);                                    /* index, or -1 */
int  line_number(char **p);                                       /* reads one and the space behind it */
void program_begin(void);                                         /* a new one, given line by line: */
void program_add(char *text, int row);                            /* the text may be changed here */
void program_end_of_text(int number_them);

/* --- tokens (token.c) --- */
enum { T_END, T_WHOLE, T_REAL, T_STRING, T_NAME, T_KEY, T_SIGN };

enum {
    K_AND = 1, K_APPEND, K_AS, K_BEEP, K_BRANCH, K_CALL, K_CASE, K_CHAIN, K_CHDIR, K_CIRCLE, K_CLEAR, K_CLOSE, K_CLS, K_COLOR, K_COMMON, K_CONST,
    K_CONT, K_DATA, K_DECLARE, K_DEFDBL, K_DEFINT, K_DEFLNG, K_DEFSNG, K_DEFSTR, K_DELETE, K_DIM, K_DO, K_DRAW, K_EDIT, K_ELSE, K_ELSEIF, K_END, K_ENDIF, K_ENVIRON, K_ERROR, K_EXIT, K_FILES, K_FLIP, K_FOR,
    K_FUNCTION, K_GET, K_GOSUB, K_GOTO, K_IF, K_INPUT, K_IS, K_KILL, K_LET, K_LINE, K_LIST, K_LOAD, K_LOCATE, K_LOOP, K_LSET,
    K_MKDIR, K_MOD, K_NAME, K_NEGATIVE, K_NEW, K_NEXT, K_NOT, K_ON, K_OPEN, K_OPTION, K_OR, K_OUT, K_OUTPUT, K_PAINT, K_PALETTE, K_PLAY, K_POKE, K_POSITIVE,
    K_PRINT, K_PSET, K_PUT, K_RANDOMIZE, K_READ, K_REDIM, K_REM, K_RENUM, K_RESET, K_RESTORE, K_RESUME, K_RETURN, K_RMDIR, K_RSET, K_RUN, K_SAVE, K_SCREEN,
    K_SELECT, K_SHARED, K_SHELL, K_SLEEP, K_SOUND, K_STATIC, K_STEP, K_STOP, K_SUB, K_SWAP, K_SYSTEM, K_THEN, K_TO, K_TROFF, K_TRON, K_TYPE,
    K_UNTIL, K_USING, K_VIEW, K_WEND, K_WHILE, K_WIDTH, K_WINDOW, K_WRITE, K_XOR, K_ZERO
};

/* signs of two characters */
#define S_LE 1000
#define S_GE 1001
#define S_NE 1002

#define NAME_MAX 32
struct token {
    int  kind;
    int  key;                          /* T_KEY: K_..., T_SIGN: the character */
    int  type;                         /* T_NAME: what the last character says */
    int  bare;                         /* it says nothing: see variable_name() */
    int  whole;
    struct real real;
    char *start;                       /* where it stands in the line */
    int  length;                       /* of a string */
    char name[NAME_MAX];               /* capitals */
};
extern struct token token;
extern char *source;                   /* the next character */
extern char *source_line;              /* the line, for messages */

void token_begin(char *line);          /* and reads the first token */
void next(void);
int  is_key(int key);
int  is_sign(int sign);
int  take_key(int key);                /* 1 and goes on when this is the next token */
int  take_sign(int sign);
void need_key(int key, const char *name);
void need_sign(int sign);
int  at_end(void);                     /* end of the statement: end of line, ':', or ELSE */
int  read_number(const char *text, union cell *value, int type);  /* for INPUT, READ, VAL: characters used or 0 */
int  constant_number(const char *name);                           /* of a CONST, from the text of the program; 0: none */
int  try_number(const char *text, union cell *value, int type);   /* the same, but 0 when the number is too large */

/* --- names (names.c) --- */
enum { N_VARIABLE, N_ARRAY, N_CONSTANT, N_TYPE, N_RECORD, N_RECORDS };
/* N_TYPE: from DIM X AS ..., with the character for X in `type`. N_RECORD: X is a whole record, N_RECORDS: an array of them;
   the variables X.A, X.B ... are what exists, see record.c */

struct name {
    char text[NAME_MAX];
    char kind;
    char type;
    char owner;                        /* number of the SUB, 0 in the main program */
    char shared;                       /* known in every SUB */
    char borrowed;                     /* belongs to somebody else: do not free it */
    char lasting;                      /* STATIC: a variable of a SUB that keeps its value */
    int  ref;                          /* address of a global cell, or - index in the frame of the SUB */
    int  fixed;                        /* STRING * 5: the 5. IS_TRIT, or 0. N_RECORD: which TYPE */
};

#define IS_TRIT -1
#define MOST_PARAMS 18                 /* a record counts with each of its fields */
struct routine {
    char name[NAME_MAX];
    char type;                         /* NOTHING for a SUB */
    char params;
    char lasting;                      /* SUB x STATIC: all its variables keep their values */
    char param_type[MOST_PARAMS];
    char param_array[MOST_PARAMS];
    char param_record[MOST_PARAMS];    /* the TYPE of a record whose first field this is, or 0 */
    int  code;
    int  line;                         /* first and last line, as an index */
    int  last;
};

extern struct name *names;
extern int name_count;
extern struct routine routines[];
extern int routine_count;              /* number 0 is not used */
extern int current_routine;            /* 0 in the main program */
extern int frame_cells;                /* cells the current SUB needs so far */
extern int in_formula;                 /* 1 while the formula of a DEF FN is translated */

void names_clear(void);
int  variable_name(char *name);        /* the token, with the character for its type; returns the type */
int  typed_name(char *name);            /* the same for a name without such a character, when the token is gone */
int  as_type(void);                    /* INTEGER, LONG ... behind AS: returns its character */
extern int as_fixed;                   /* and here is what goes into `fixed` */
extern int as_record;                  /* or the TYPE */
extern int lowest;                     /* OPTION BASE */
void declare(const char *name, int character, int shared);        /* DIM X AS ... */
int  parameter(char *name, int *is_array, int declaring);         /* X, X() or X AS ...; returns the type */
void default_types(void);              /* DEFINT A-Z */
void default_types_clear(void);
int  is_default_types(void);           /* is the token one of these words? */
void clear_variables(void);            /* CLEAR: all but the constants */
struct name *find_name(const char *text, int kind);               /* NULL when it is new */
struct name *use_name(const char *text, int type, int kind);      /* makes it if it is new */
extern int names_closed;                                          /* new names are mistakes: a watch must not make any */
struct name *new_name(const char *text, int type, int kind, int owner);
void make_lasting(struct name *n);
int  new_cells(int count);                                        /* nameless ones; returns the ref of the first */
void release_cells(int mark);                                     /* for the prompt */
int  cells_mark(void);
int  find_routine(const char *name);
void find_routines(void);                                         /* reads all SUB, FUNCTION and DEF FN lines */
int  is_formula(void);                                            /* does a DEF FN begin here? */
void routine_line(int line);                                      /* reads one of them */
void declare_statement(void);                                     /* DECLARE SUB: is there one like this? */
int  routine_at(int line);                                        /* the SUB this line belongs to, or 0 */
void label_here(const char *name);
enum { L_JUMP, L_DATA, L_MAIN };
void label_use(int purpose);           /* the token is a label or a line number. L_DATA: RESTORE wants a DATA item. L_MAIN:
                                          the line is in the main program, even when we are in a SUB */
void labels_clear(void);
void labels_resolve(void);

/* --- records (record.c) --- */
struct whole {                         /* a whole record in a statement */
    char base[NAME_MAX];
    char path[NAME_MAX];               /* HOME in P(3).HOME */
    int  record;
    char *index;                       /* arrays: where the bracket stands */
};
extern int record_count;               /* most programs have none, and lose no time then */
void records_clear(void);
void record_begin(void);               /* TYPE X */
int  field_line(void);                 /* X AS INTEGER, or 0 for END TYPE */
int  find_record(const char *name);
const char *record_name(int record);
char *behind_brackets(char *p);        /* skips blanks and "(...)" */
int  record_ahead(char *p);            /* does "AS X" or "(...) AS X" follow, X being a TYPE? */
int  record_fields(int record);        /* how many; some may be records themselves */
int  is_record_field(int record, int index);
int  record_size(int record);          /* in a file */
void record_types(int record, int is_array, struct routine *r);           /* adds them to the parameters */
void record_made(const char *base, int record, int shared, int kind);     /* the name stands for a record now */
struct name *record_field(const char *base, int record, int index, int shared, int kind);
int  record_here(struct whole *w);     /* 0: the token is no whole record */
struct name *whole_field(struct whole *w, int index);
void fetch_field(struct whole *w, int index);
void record_assignment(struct whole *to);
void record_swap(struct whole *a);
void no_record(const char *name, int kind, char *start);                /* complains when the name is a whole record */
struct name *field_of(const char *base, struct name *whole);

/* --- code (code.c) --- */
enum {
    O_END, O_PUSH, O_PUSHREAL, O_PUSHTEXT, O_GET, O_GETTEXT, O_PUT, O_PUTTEXT,
    O_TOREAL, O_TOREAL2, O_TOWHOLE, O_SIGN,
    O_ADD, O_SUB, O_MUL, O_DIV, O_MOD, O_NEG, O_AND, O_OR, O_XOR,
    O_ADDREAL, O_SUBREAL, O_MULREAL, O_DIVREAL, O_POWER, O_NEGREAL, O_JOIN,
    O_COMPARE, O_COMPAREREAL, O_COMPARETEXT,
    O_JUMP, O_JUMPBACK, O_UNLESS, O_WHEN, O_UNLESSCOMPARE, O_BRANCH,
    O_FOR, O_NEXT, O_FORREAL, O_NEXTREAL,
    O_GOSUB, O_RETURN, O_ONGOTO, O_ONGOSUB, O_CALL, O_ENTER, O_LEAVE, O_RESULT,
    O_DROPTEXT, O_DROPARRAY, O_DIM, O_ELEMENT, O_PUSHARRAY, O_ADDRESS,
    O_FETCH, O_FETCHREAL, O_FETCHTEXT, O_STORE, O_STOREREAL, O_STORETEXT,
    O_DO, O_TRACE, O_HERE, O_STOP, O_LEAVEBASIC, O_ONERROR, O_RESUME, O_ONLOCAL, O_EVENT
};

#define CODE_SIZE 39366
extern int code[CODE_SIZE];
extern int here;                       /* the next free place in code */
#define NO_COLOR 19683                 /* no colour was given */
enum { PUT_PRESET = NO_COLOR + 1, PUT_AND, PUT_OR, PUT_XOR };
extern int program_end;                /* code behind this belongs to a line typed at the prompt */
extern int compiled;                   /* the code belongs to the lines as they are now */

typedef union cell *(*action)(union cell *);   /* what O_DO calls: gets the top of the stack, returns the new one */

void emit(int word);
void emit_op(int op);
void emit1(int op, int a);
void emit_do(action what);
int  emit_jump(int op);                /* with an open target; returns its place */
void land(int place);                  /* the jump at this place goes here */
void chain(int op, int *list);         /* a jump to a place that is not known yet, one of several */
void land_all(int list);
void no_fold(void);                    /* somebody may jump here: leave the code before it alone */
extern int marking;                    /* the program has a RESUME, so it must be known where statements begin and end */
void marks_begin(int wanted);
void mark(void);                       /* here one begins or ends */
int  mark_around(int at, int behind);  /* the last mark up to this place, or the first one behind it */
void convert(int from, int to);        /* the value on top */
void negate(int type);
int  fold(int op);

/* --- translation (express.c, state.c, inout.c, block.c, compile.c) --- */
/* What a comparison answers for "less", "equal" and "greater", as three trits. True is 1 and false is -1, so that
   NOT, AND and OR, which work trit by trit, do the right thing. Turning the sign of the table around gives the
   opposite comparison. */
#define WHEN(less, equal, greater) ((less) + 3 * (equal) + 9 * (greater))

extern int compile_line;               /* index of the line, -1 for a line typed at the prompt */
extern int tracing;                    /* the code tells of every line it comes to */
extern int trace_on;                   /* and these messages are shown */
#define MAP_LATE -1                    /* `mapped`: translate the program once more */
extern int mapped;                     /* the program has a VIEW or WINDOW: points have to be moved */
extern int eventing;                   /* the program has an ON TIMER or its like: O_EVENT stands before each statement */
extern int warn_line;                  /* the first line with POKE or OUT, or -1 */
extern int stepping;                   /* the code tells of every statement, for a debugger */
#define WHERE_COLUMNS 243              /* what it tells: 243 * index of the line + column in its text */
void step_mark(void);                  /* here one begins: O_HERE */
extern int checking;                   /* one line is looked at alone: what its names are, and what stands around it, is not
                                          known, so only its own form can be wrong */
void expression_begin(void);
int  expression(void);                 /* returns the type */
void expression_of(int type);
void condition(void);                  /* leaves a whole number: the condition holds when it is above 0 */
int  comparison(void);                 /* WHEN(...) if the token is < = > <= >= <>, else 0 */
void compare(int left, int right, int when);      /* compares the two values on top */
struct name *variable_here(void);      /* pushes its address */
int  place(void);                      /* a variable or an element: pushes its address, returns the type */
int  index_values(void);               /* "(1, 2)": pushes them and returns their number */
void element(struct name *n, int dims);                    /* and makes an address out of them */
struct name *element_here(const char *bare, const char *name, int type);  /* both, also for people(3).age */
void fetch_value(struct name *n);            /* the value at an address, */
void get_value(struct name *n);              /* the value of a variable, */
void check_store(struct name *n);      /* and what has to happen before one gets a value */
void arguments(int number, int closed);
void statements(void);                 /* the rest of the line */
void statement(void);
int  is_word(const char *word);        /* the next name is this one */
void file_value(void);                /* "#1" */
void print_statement(void);
void write_statement(void);
void input_statement(int line);
void read_statement(void);
void data_statement(void);
int  block_statement(int key);         /* 0 when it is not one of these words */
int  inside_if(void);                  /* in a line with IF, where ELSE ends the statements */
void blocks_begin(void);
void blocks_end(void);                 /* complains about an open one */
void formula_statement(void);          /* DEF FN */
extern int skipping;                   /* inside of TYPE ... END TYPE */
void compile_program(void);
int  compile_direct(char *line);       /* returns where its code begins */
int  compile_value(char *text);        /* an expression alone: its code puts the value into value_taken, as a text */
extern struct text *value_taken;       /* NULL is the empty text; whoever has used it drops it */
void compile_check(char *line, int routine);
extern int direct_routine;             /* such a line can use the variables of this SUB, which must be the one that runs */
void data_clear(void);
extern int data_count;

/* --- running (run.c) --- */
#define STACK_CELLS 3645
struct machine {                       /* what CONT needs to go on */
    int *pc;
    union cell *sp;
    union cell *bp;                    /* the frame of the running SUB */
    int frames;
    int gosubs;
    int *handler;                      /* ON ERROR GOTO: where to go, or NULL */
    int *failed;                       /* the instruction with the error, until RESUME */
    int gosubs_then;
};
extern struct machine machine;
extern int *now;                       /* the instruction that is being carried out */
extern int can_continue;
extern int error_code;                 /* ERR and ERL */
extern int error_line;
void machine_reset(void);
void run(void);                        /* from machine.pc on, until leave() or fail() */
#define IN_ROUTINE 3                   /* O_RESUME: in a SUB, for ON LOCAL ERROR */
#define GO_ON -1                       /* a handler: ON ERROR RESUME NEXT */
int  line_of(int *pc);                 /* index of the line, or -1 */
extern int watching;                   /* at_statement() is asked before each statement; 1 stops with PAUSED */
extern int (*at_statement)(int where);
extern int *statement_now;             /* points behind the O_HERE that was carried out last */
int  running_routine(int depth);       /* the SUB that runs; with depth 1 the one that has called it ... or 0 */
int  calling_line(int depth);          /* index of the line with that call, -1 for one at the prompt */
void machine_settle(void);             /* after an error: takes what the statement had on the stack away */
union cell *do_error(union cell *sp);  /* ERROR n */
union cell *do_clear(union cell *sp);

/* --- numbers for errors (trouble.c) --- */
int  error_number(const char *message);
const char *error_message(int number); /* NULL: we have none for this number */
void random_seed(int seed);

/* --- functions (function.c, math.c) --- */
struct function {
    const char *name;
    const char *takes;                 /* w whole, r real, t text, n any number, ? before those that may be missing */
    int type;
    action real;
    action whole;                      /* n: for a whole number; NULL when there is nothing to do */
};
extern const struct function functions[];
extern const struct function math_functions[];
int  is_function(const char *name);
int  is_late(const char *name);
union cell *do_set_date(union cell *sp);
union cell *do_set_time(union cell *sp);
union cell *do_text_of_real(union cell *sp);          /* STR$ */
union cell *do_text_of_whole(union cell *sp);

/* --- output (screen.c, using.c) --- */
extern int column;                     /* of the screen, from 0 */
void screen_begin(void);               /* remembers the colours */
void color_set(int foreground, int background);
extern void (*out_catch)(const char *text, int length);          /* takes what would go to the text screen, or NULL */
extern void (*screen_wanted)(void);    /* called before a statement works with the whole screen or waits for a key */
void need_screen(void);
extern int channel;                    /* PRINT # writes into the file with this number, 0: the screen */
extern int graphics;                   /* 0, or the number of the SCREEN */
void out(const char *text, int length);
void outs(const char *text);
void out_flush(void);
void screen_text(void);                /* back from graphics, plain colours */
void screen_colours(void);             /* those there were at the start */
union cell *do_print_whole(union cell *sp);
union cell *do_print_real(union cell *sp);
union cell *do_print_text(union cell *sp);
union cell *do_newline(union cell *sp);
union cell *do_zone(union cell *sp);
union cell *do_width(union cell *sp);
void width_forget(int file);           /* a new file has lines of any length */
union cell *do_tab(union cell *sp);
union cell *do_spaces(union cell *sp);
union cell *do_cls(union cell *sp);
union cell *do_flip(union cell *sp);
void screen_again(void);               /* another program was there */
union cell *do_write_whole(union cell *sp);
union cell *do_write_real(union cell *sp);
union cell *do_write_text(union cell *sp);
union cell *do_comma(union cell *sp);
union cell *do_locate(union cell *sp);
union cell *do_color(union cell *sp);
union cell *do_screen(union cell *sp);
union cell *do_using(union cell *sp);
union cell *do_using_real(union cell *sp);
union cell *do_using_text(union cell *sp);
union cell *do_using_end(union cell *sp);
void whole_text(int value, char *text);

/* --- input (input.c) --- */
void poll(void);                       /* shows what was printed and looks for Ctrl+C */
int  read_key(int wait);               /* a key event, 0 when there is none */
int  read_line(char *line, int size, int history);                /* 0 at the end of the input */
void pause_ms(int milliseconds);
extern int at_prompt;
void hear(void);                       /* notes a Ctrl+C now; the next poll() obeys it */
#define PORT_MODS 29                   /* which of Shift, Ctrl and Alt are held down */
void keys_forget(void);

/* --- events (events.c) --- */
enum { EVENT_TIMER, EVENT_PLAY, EVENT_COM, EVENT_KEY };       /* and behind it one for each key */
extern int events_on;
void events_reset(void);
int  event_key(int key);               /* 1: it belongs to an event */
int  event_keys(void);                 /* are there any of these? */
int  event_waits(void);                /* for SLEEP */
int *event_due(void);
void events_returned(void);
union cell *do_on_event(union cell *sp);
union cell *do_event_state(union cell *sp);
union cell *do_own_key(union cell *sp);

/* --- classic.c --- */
extern char command_words[243];
union cell *do_directory(union cell *sp);
union cell *do_name(union cell *sp);
union cell *do_shell(union cell *sp);
union cell *do_shell_value(union cell *sp);
union cell *do_environ(union cell *sp);
union cell *do_environ_value(union cell *sp);
union cell *do_environ_number(union cell *sp);
union cell *do_command_words(union cell *sp);
union cell *do_free(union cell *sp);
union cell *do_free_text(union cell *sp);
union cell *do_text_place(union cell *sp);
union cell *do_justify(union cell *sp);
union cell *do_set_middle(union cell *sp);
union cell *do_input(union cell *sp);
union cell *do_line_input(union cell *sp);
union cell *do_read(union cell *sp);
union cell *do_restore(union cell *sp);
union cell *do_exchange(union cell *sp);   /* SWAP */
union cell *do_poke(union cell *sp);
union cell *do_out(union cell *sp);
union cell *do_tron(union cell *sp);
union cell *do_troff(union cell *sp);
union cell *do_randomize(union cell *sp);
union cell *do_randomize_any(union cell *sp);
union cell *do_chr(union cell *sp);
union cell *do_swap(union cell *sp);   /* exchanges the two values on top */
union cell *do_sleep(union cell *sp);
union cell *do_milliseconds(union cell *sp);               /* seconds as a real -> whole */
union cell *do_wait_key(union cell *sp);
union cell *do_beep(union cell *sp);
union cell *do_sound(union cell *sp);
void data_add(const char *text, int length, int quoted);

/* --- files (files.c) --- */
int  files_close(void);                /* -1 when something could not be written */
#define MOST_FILES 9
FILE *file_number(int number, int writing);
union cell *do_open(union cell *sp);
union cell *do_open_old(union cell *sp);                   /* OPEN "I", #1, "NAME" */
union cell *do_freefile(union cell *sp);
extern int files_stay;                 /* CHAIN: the other program finds them open */
union cell *do_close(union cell *sp);
union cell *do_close_all(union cell *sp);
union cell *do_channel(union cell *sp);
union cell *do_channel_end(union cell *sp);
union cell *do_file_input(union cell *sp);
union cell *do_file_line(union cell *sp);
union cell *do_kill(union cell *sp);
union cell *do_eof(union cell *sp);
union cell *do_lof(union cell *sp);
union cell *do_loc(union cell *sp);
union cell *do_place(union cell *sp);                      /* SEEK as a function */
union cell *do_seek(union cell *sp);
union cell *do_record(union cell *sp); /* GET and PUT: file, record or NO_RECORD, 1 for PUT */
union cell *do_record_get(union cell *sp);                 /* address, type, fixed */
union cell *do_record_put(union cell *sp);                 /* value, type, fixed */
union cell *do_record_end(union cell *sp);
#define NO_RECORD 0
FILE *open_file(int number);           /* whatever it is open for */
union cell *do_input_text(union cell *sp);                 /* INPUT$ */
void file_write(int number, const char *text, int length);
void show_files(const char *pattern);
void show_page(const char *path);      /* a file, screen by screen */

/* --- the serial port (serial.c) --- */
int  is_port(const char *name);        /* COM1 or COM1:... */
void port_open(const char *name);
void port_close(void);
int  port_get(int in_text);            /* waits; in_text: every kind of line end is a '\n' */
void port_unget(void);
int  port_waiting(void);
int  port_room(void);
void port_put(const char *text, int length);
void port_send(void);                  /* what port_put() has collected, if any */

/* --- pictures (picture.c) --- */
extern int ink;
extern int last_x;                     /* where the last statement ended */
extern int last_y;
struct rect {
    int left;
    int top;
    int width;
    int height;
};
int  black(void);                      /* in the SCREEN that is open */
int  color_of(int given);              /* fails when there is no picture; NO_COLOR gives the ink */
void color_check(int color);
void near(int n);                      /* fails for places that are too far away */
/* draw.c */
void view_begin(void);
void view_edge(struct rect *r);
void view_clip(void);
void view_clear(void);
int  points_mapped(void);
void palette_hide(void);
void palette_show(void);
void picture_begin(void);
void palette_back(void);
union cell *do_palette(union cell *sp);
union cell *do_palette_all(union cell *sp);
union cell *do_point_map(union cell *sp);                  /* x, y as reals, 1 for STEP: gives whole numbers */
union cell *do_size_map(union cell *sp);
union cell *do_step(union cell *sp);
union cell *do_view(union cell *sp);
union cell *do_view_all(union cell *sp);
union cell *do_window(union cell *sp);
union cell *do_window_none(union cell *sp);
union cell *do_draw(union cell *sp);
union cell *do_get_picture(union cell *sp);
union cell *do_put_picture(union cell *sp);

/* --- PLAY (music.c), CHAIN (chain.c) --- */
void beep(int hertz, int time, int side, int steps);       /* 0 hertz: silence. In input.c */
void tone(int hertz, int time, int rest, int side, int steps);     /* a note: behind the program after PLAY "MB". steps: its envelope */
int  music_count(void);                /* notes that are still to come */
int  music_behind(void);               /* is it so? */
void music_quiet(void);                /* forgets all notes */
void music_stop(void);                 /* the same, and the usual octave, length ... */
union cell *do_play_count(union cell *sp);                 /* PLAY(0) */
union cell *do_play(union cell *sp);
extern char chain_name[PATH_MAX];
extern int chain_line;                 /* where the other program begins, or 0 */
int  chain_start(void);                /* its line as an index, or -1 */
union cell *do_chain(union cell *sp);
void commons_clear(void);
void common_add(struct name *n);
void commons_keep(void);               /* before the other program is translated */
void commons_give(void);               /* and behind that */
/* --- */
void picture_out(const char *text, int length);      /* at `column`, and moves it */
void picture_locate(int row, int col);
int  picture_row(void);
union cell *do_pset(union cell *sp);
union cell *do_line(union cell *sp);
union cell *do_circle(union cell *sp);
union cell *do_paint(union cell *sp);
union cell *do_point(union cell *sp);

#endif
