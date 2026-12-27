/* pack.h - PACK, the archiver. The format is described in docs/os/pack-format.md. */
#ifndef PACK_PROGRAM_H
#define PACK_PROGRAM_H

#include <stdio.h>
#include <tools.h>

#define BLOCK     39366                    /* most trytes that are packed together, 2 * 3^9 */
#define LEAST     3                        /* the shortest repetition */
#define LONGEST   730                      /* the longest one */
#define FARTHEST  19682                    /* how far back it may be, 3^9 - 1 */

/* The three alphabets. MAIN: a tryte from -121 to 121 (0 to 242); the upper four trits of any other tryte (243 to 323),
   whose lower five come from LOW; the length of a repetition (324 to 355), whose distance comes from FAR. */
#define MAIN_UPPER   243
#define MAIN_LENGTH  324
#define MAIN_SYMBOLS 356
#define LOW_SYMBOLS  243
#define FAR_SYMBOLS  50
#define MOST_SYMBOLS MAIN_SYMBOLS

#define DEEPEST 8                          /* trits in the longest code */

extern const int powers[10];               /* 3^0 to 3^9 */

/* tree.c - codes with three branches at every fork */
int  tree_lengths(const int *counts, int symbols, char *lengths);        /* 0 or E_NOMEM */
void tree_codes(const char *lengths, int symbols, int *codes);           /* from 0, digits 0 to 2 */

/* sum.c - the check sum: what is left of a division of polynomials whose coefficients are trits */
#define SUM_START 1
int  sum_add(int sum, const char *data, int length);

/* squeeze.c, expand.c */
int  squeeze(const char *from, int length, char *to);    /* the packed length; 0 when it is not shorter; or E_NOMEM */
int  expand(const char *from, int packed, char *to, int length);         /* 1, or 0 when this is no packed block */

/* archive.c */
struct member {
    int  kind;                             /* 'F' file, 'D' directory, 'E' end */
    char name[PATH_MAX];
    int  attr;
    int  date;
    int  time;
    int  count;                            /* of members, for the end */
};
#define E_SPOILED -90                      /* no error of the system: the archive is not what PACK wrote */
#define E_LOST    -91

int  archive_check(FILE *f);               /* its first trytes; 1 when it is one */
void archive_begin(FILE *f);
void archive_end(FILE *f, int count);
int  member_read(FILE *f, struct member *m);             /* 0 or an error */
void member_write(FILE *f, const struct member *m);
int  content_write(FILE *f, FILE *from, int *size, int *packed);
/* Reads the content of a member. to: where it goes, or NULL. unpack 0: only skips it and adds up the sizes.
   E_SPOILED: the content is wrong, but the next member can be read. E_LOST: nobody knows where that one begins. */
int  content_read(FILE *f, FILE *to, int unpack, int *size, int *packed);
int  content_copy(FILE *f, FILE *to);      /* as it is, into another archive */

#endif
