/* diag.h - what the parts of DIAG know about each other.

   main.c      the command line, the list of the tests, and what a test reports
   cpu.c       the processor: every instruction, every register, traps, pipeline and caches
   map.c       ... special registers, mapped pages, and an exchange that nobody can interrupt
   vectors.asm the right results, made by vectors/make.mjs
   step.asm    runs one single instruction between two pictures of all registers
   memory.c    RAM, ROM and video memory; sweep.asm has its inner loops
   video.c     the video chip and the pictures
   board.c     the chips around: interrupts, timer, counters, pins, block mover, disk ...
   chips.c     ... second interrupt chip, setting the clock, its alarm, orders of the disk, everything at once
   talk.c      ... clock, keyboard and mouse, sound, serial port, network, and what only a person can tell

   A TEST OF A NEW CHIP needs three lines and a function: a prototype at the end of this file, a line in the table of
   main.c (group, quick or not, name, what it does), and the function itself, for which chips.c is the place. It says
   note() when all is well, fail() with what was expected and what came, and skip() when the chip is not there. The lists
   of DIAG /L and of the window come from the table.

   DIAG is a trusted program: it uses ports, writes to all of the memory and has traps of its own. Whatever a test
   changes, it puts back before others run again, and it keeps interrupts off for no more than a few milliseconds. */
#ifndef DIAG_H
#define DIAG_H

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>

#define MAX_WORD 193710244                 /* + in every trit */
#define RAM_END  797161                    /* RAM reaches from -RAM_END to RAM_END */
#define PAGE     729

#define PORT_PENDING 9
#define PORT_ENABLE  10
#define PORT_CURRENT 11
#define PORT_COUNT   18
#define PORT_RELOAD  19
#define PORT_RUNS    20

#define PORT_SIZE    53
#define PORT_COMMAND 54
#define PORT_SECTOR  55
#define PORT_ADDRESS 56
#define PORT_SECTORS 57
#define PORT_STATUS  58
#define DISK_LINE    2

#define MOVER        -9                    /* CONTROL, STATUS; then SOURCE, DESTINATION, COUNT, ROWS */
#define MOVER_VALUE  -10
#define MOVER_FOUND  -13
#define COPY_UP      1
#define COPY_DOWN    -1
#define FILL         4
#define SEARCH       13
#define SEARCH_OTHER -5
#define COMPARE      -8
#define TELL         27                    /* added to an order: interrupt line 10 when it is done */
#define PORT_PENDING2 126                  /* U24: the lines 9 to 17 */
#define PORT_ENABLE2 127
#define PORT_CURRENT2 128
#define PORT_MILLIS  72
#define CLOCK_LINE   9
#define MOVER_LINE   10

/* main.c */
void fail(const char *format, ...);        /* an error; the text of the first one is shown */
void note(const char *format, ...);        /* what to say when there was none */
void skip(const char *format, ...);        /* the test cannot be done here, and why */
void progress(int part, int whole);
extern int quick;                          /* a short run: less memory, fewer sectors, no sound */
extern int person;                         /* somebody may be asked */
int  errors(void);                         /* of this test */

/* step.asm. Registers in the order of their numbers in an instruction, -4 to 4. */
enum { SP, FP, Y, X, A, B, C, D, E, REGISTERS };
#define FLAG_S      1
#define FLAG_C      3
#define FLAG_I      9
#define FLAG_KERNEL -27                    /* the mode; 0 is ours, 27 that of an ordinary program */
#define FELL        0                      /* step_path: the next instruction, one of the two targets, or a trap */
#define WENT_LEFT  -1
#define WENT_RIGHT  1
#define TRAPPED     2

extern int  step_in[REGISTERS];
extern int  step_out[REGISTERS];
extern int  step_flags;                    /* before, with the mode */
extern int  step_after;                    /* and after */
extern int  step_path;
extern int  step_epc;                      /* before; after a trap what the processor has put there */
extern int  step_efl;
extern int  step_cause;
extern int  step_vectors;                  /* the table of vectors while the step runs: ours */
extern int  step_guard;                    /* an entry for the page guard, or 0 */
extern int  *step_pages;                   /* or several with frames: entry, frame, entry, frame ... 0; or NULL */
extern int  step_features;                 /* added to CFG for the time of the step */
extern char step_code[];                   /* room for one instruction */
extern char step_left[];
extern char step_right[];
extern char step_trap[];
extern char step_end[];
void step_run(void);

/* sweep.asm */
extern int  sweep_bad;                     /* the first bad address */
extern char sweep_first[];
extern char sweep_end[];
int  sweep(int address, int words, int features);
int  sweep_mark(int *at, int words, int mask);     /* every word gets its own address, times the mask trit by trit */
int  sweep_check(int *at, int words, int mask);
int  sweep_march(int *at, int words, int old, int new, int step);  /* every word must be old and becomes new; step 2 or -2 */
int  read_cycles(void);
int  read_features(void);
int  read_vectors(void);
void write_features(int features);
void interrupts_off(void);
void interrupts_on(void);

/* cpu.c, for the tests of interrupts. The interrupts are off, and only this line is enabled. */
int  own_interrupt(int line);              /* 1: the processor has taken this one, through a vector of ours */
int  own_halt(int line);                   /* the same, and HLT had to wait for it */

int  is_free_set(int page);                /* the page guard has room for this page during a step */

/* board.c */
int  takes(int line, int halt);            /* 1: the processor takes an interrupt of this line. Interrupts are off */
int  transfer(int command, int sector, int address, int count);    /* the raw disk; returns STATUS. After alone() */
void alone(void);                          /* interrupts off, and the disk and the block mover at rest */
int  mover(int control, int from, int to, int count, int rows, int from_step, int to_step, int value);
int  same_block(int a, int b, int count);  /* the block mover compares; -1 when they are equal, else a place near */

/* the tests */
void test_arithmetic(void);
void test_logic(void);
void test_products(void);
void test_jumps(void);
void test_loads(void);
void test_traps(void);
void test_features(void);
void test_special(void);
void test_map(void);
void test_threads(void);
void test_ram(void);
void test_addresses(void);
void test_march(void);
void test_upper(void);
void test_rom(void);
void test_vram(void);
void test_video(void);
void test_pictures(void);
void test_flip(void);
void test_interrupts(void);
void test_second(void);
void test_counters(void);
void test_pins(void);
void test_wires(void);
void test_mover(void);
void test_disk(void);
void test_orders(void);
void test_together(void);
void test_host(void);
void test_clock(void);
void test_alarm(void);
void test_secret(void);
void test_input(void);
void test_keys(void);
void test_sound(void);
void test_tone(void);
void test_serial(void);
void test_network(void);
void test_copies(void);
void test_math(void);
void test_binary(void);

#endif
