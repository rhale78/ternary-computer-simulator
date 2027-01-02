/* internal.h - shared by the files of the library itself. Programs should not need it. */
#ifndef INTERNAL_H
#define INTERNAL_H

#define __ENV_MARK 27                  /* a string with only ESC separates arguments from the environment */

extern char **__environ;
extern void (*__flush_files)(void);
extern int errno;

/* System call 75 for a program under TernDOS, see FIND_... in sys.h; less than 0 when there is nobody to ask (crt0.asm). */
int __blockfind(const void *at, int count, int what, int how);

/* Set by the first thread_start(), so a program without threads has nothing of them in it and pays only for looking.
   Each lock is one word, 0 while it is free; whoever has it must not take it again. */
extern int (*__lock)(int *word);       /* NULL: the way out, which only one thread may go */
extern int (*__unlock)(int *word);
void __enter(int *word);               /* they call these two, if they are set */
void __leave(int *word);

/* Writes the digits of value backwards, ending just before end. Returns the first digit.
   Base 3 and 27 are balanced and need no sign; for other bases the caller handles the sign. */
char *__digits(char *end, int value, int base, int capitals);
/* Reads digits as strtol does. */
int __digit_value(int c, int base);

/* Floats as the words they are stored in; see float.c. The compiler calls the ones that stand for an operator. */
int __fpack(int m, int e);
int __fadd(int a, int b);
int __fsub(int a, int b);
int __fmul(int a, int b);
int __fdiv(int a, int b);
int __fadd_soft(int a, int b);     /* the same without the math chip, see mathchip.asm */
int __fsub_soft(int a, int b);
int __fmul_soft(int a, int b);
int __fdiv_soft(int a, int b);
int __fneg(int a);
int __fcmp(int a, int b);
int __ffrom(int n);
int __fint(int a);
int __fread(const char *s, char **end);
int __grow(int *a, int count, int by, int carry);
/* Whole numbers of count pieces from 0 to 6560, the lowest first (fltread.c). __grow takes factors up to 29524. */
int __big_compare(const int *a, const int *b, int count);
void __big_subtract(int *a, const int *b, int count);
int __big_nearest(int *top, int *bottom, int count, int *e);    /* the mantissa of the float nearest to top / bottom */
/* What printf calls for %f, or NULL in a program that never passes a float to it; see __fpass in fltshow.c.
   The text has at most 30 characters and one for every place behind the point. */
extern int (*__show_float)(int value, char *to, int kind, int precision);

/* binary.h: bits as trits, one each, for the logic of binary machines. The tables are empty before __bits_ready(). */
#ifdef __SHARED__                      /* in a shared library they are constants, once for all programs: see LibraryTables.cs */
#define TABLE const char
#else
#define TABLE char
#endif
extern TABLE __coded[256];             /* a byte as 8 trits of 0 or 1 */
extern TABLE __plain[3281];            /* and back */
void __bits_ready(void);
int __u16_code(int half);              /* the same for 16 bits */
int __u16_decode(int coded);
#define __SHA_SUMS 1800                /* the largest sum of bytes is 7 * 255 and a carry */
extern TABLE __sha_sums[6561];         /* for the SHA sums, see binsha.asm. Empty before __sha_tables() */
extern TABLE __sha_code[__SHA_SUMS];
extern TABLE __sha_low[__SHA_SUMS];
extern TABLE __sha_carry[__SHA_SUMS];
void __sha_tables(void);
/* With the binary coprocessor, see binchip.asm: 1, 0 when something is no byte, or less than 0 when there is nobody to ask. */
int __checksum(int *sum, const char *bytes, int count);

/* bounds.c and heap.c: programs built with CC /B or with heap.h */
void _start(void);                     /* where the program begins, in crt0.asm */
void __tell(const char *text);         /* to handle 2, without printf */
void __tell_number(int n);
void __stop_with(void (*tell)(void));  /* cleans up, tells and ends the program */
void *__heap_malloc(int size);
void *__heap_calloc(int count, int size);
void *__heap_realloc(void *block, int size);
void __heap_free(void *block);
void __heap_exit(int code);

/* inet.h */
int __inet_reason(int error);          /* what ICMP says, as an INET_ error */
int __dns_answer(const char *d, int count, const char *q, int asked, char *ip);

#endif
