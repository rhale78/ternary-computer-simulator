/* shell.h - shared by the files of COMMAND.EXE.

   main.c     start-up and the prompt
   line.c     typing a line: editing, history, Tab completion
   run.c      from a line to running programs: redirection, pipes, background
   batch.c    batch files, %variables%, IF, FOR, GOTO, CALL
   files.c    COPY DEL REN TYPE MD RD CD
   dir.c      DIR
   misc.c     the small commands */
#ifndef SHELL_H
#define SHELL_H

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>

#define LINE_SIZE 486
#define MAX_ITEMS 54

/* Arguments of a built-in command, taken apart. DIR C:\LIB /S/P gives one item and the switches S and P. */
struct args {
    int  count;
    char *item[MAX_ITEMS];
    char switches[27];                     /* capital letters, "" when there are none */
    char text[LINE_SIZE];                  /* the items point into this copy */
};

struct builtin {
    char *name;
    void (*run)(char *tail);
};

/* main.c */
extern int last_code;                      /* what IF ERRORLEVEL looks at */
extern int echo_on;
extern int leaving;                        /* EXIT was typed */
extern int interactive;                    /* 0 for COMMAND /C: then Ctrl+C ends this shell like any program */
extern int shown_there;                    /* COMMAND /T: read_line() does not repeat what comes through a pipe */
extern int broken;                         /* Ctrl+C since the last prompt: 1 seen, 2 dealt with. FOR loops end */
void complain(const char *format, ...);    /* error message; sets last_code to 1 */
void explain(const char *what, int error); /* "what: reason" for a system call error */
int  ask_yes(const char *format, ...);     /* a (Y/N) question; ECHO Y | can answer it */
int  ask_keyboard(const char *question);   /* the same, but only a person can answer */
void show_prompt(void);
int  pause_for_key(void);                  /* 0 when the key was Ctrl+C */
char *grouped(int number);                 /* "1,234,567"; valid for the next few calls */

/* line.c */
int  read_line(char *line, int size);      /* 0 at the end of the input */

int  is_ctrl_c(int key);
int  interrupted(void);                    /* was Ctrl+C pressed while the shell itself is busy? */

/* run.c */
extern struct builtin builtins[];
void run_line(char *line);                 /* one command line after expansion */
struct builtin *find_builtin(const char *text, int *length);
void split_args(struct args *a, const char *tail);
int  has_switch(struct args *a, int letter);
int  check_switches(struct args *a, const char *known, const char *command);    /* 0 and a message for others */
void report_jobs(void);                    /* tells about background programs that have ended */
char *skip_blanks(const char *s);
char *next_word(char *s, char *word, int size);     /* copies a word, returns what follows it */

/* batch.c */
struct batch;
extern struct batch *batch;                /* the batch file that is running, or NULL */
void run_batch(const char *path, char *tail, int called);
void expand(const char *from, char *to, int size);  /* %1 and %NAME% */
void stop_batches(void);                   /* Ctrl+C: asks, then ends them */
char *list_names(const char *pattern, int folders, int *error);   /* strings, one after the other, then "" */
char *inside_parentheses(char *text, char **behind);     /* "(DIR) ELSE ..." -> "DIR"; NULL without a ) */
void do_goto(char *tail);
void do_call(char *tail);
void do_shift(char *tail);
void do_if(char *tail);
void do_for(char *tail);
void do_exit(char *tail);

/* files.c, dir.c, misc.c */
void do_copy(char *tail);
void do_del(char *tail);
void do_ren(char *tail);
void do_type(char *tail);
void do_md(char *tail);
void do_rd(char *tail);
void do_cd(char *tail);
void do_dir(char *tail);
void no_drive(int letter);
void do_cls(char *tail);
void do_date(char *tail);
void do_time(char *tail);
void do_echo(char *tail);
void do_help(char *tail);
void do_kill(char *tail);
void do_path(char *tail);
void do_pause(char *tail);
void do_prompt(char *tail);
void do_rem(char *tail);
void do_set(char *tail);
void do_ver(char *tail);
void do_vol(char *tail);

#endif
