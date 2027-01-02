/* tercet_debug.h - what a program made by TCT /D and the debugger in TIDE tell each other. The block lies in the memory of the
   program; TIDE finds it by the name __t_debug in the .SYM file. */
#ifndef TERCET_DEBUG_H
#define TERCET_DEBUG_H

#define DEBUG_NEVER 193710244             /* 3^18 / 2: no address is as large */

enum { DEBUG_RUNS, DEBUG_WAITS, DEBUG_BEGINS };    /* state: 1 at a line, 2 at the start, before anything was done */

enum { DEBUG_LINE, DEBUG_CHANGED, DEBUG_OVER };    /* why it has stopped */
#define DEBUG_NAME 40

struct t_debug {
    int   state;                       /* TIDE writes 0 last: the program goes on */
    int   limit;                       /* it stops at the next line of a function whose frame is not below this address */
    char *lines;                       /* for each line: 0 nothing to do there, -1 a statement, 1 a breakpoint */
    int   count;
    int   line;                        /* where it is */
    int   frame;                       /* and the address of its frame */
    int  *values;                       /* a struct t_text: where we are, and the variables, one in a line */
    int   why;
    int   made;                        /* DEBUG_CHANGED: the line that did it, which can be in a function that is over */
    char  wanted[DEBUG_NAME];          /* TIDE: stop when this variable changes. "" ends that, and nothing is 1 in the first place */
    int  *watches;                      /* line, state, how often: a tab between them, then the first line of the watch */
};
extern struct t_debug __t_debug;
#endif
