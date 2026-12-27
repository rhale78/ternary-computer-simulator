/* sheet.h - SHEET, a table that calculates. */
#ifndef SHEET_H
#define SHEET_H

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <tools.h>

#define ROWS 2187
#define COLS 81                            /* A to Z, AA to CC */
#define LONGEST 486                        /* characters in a cell */
#define NARROWEST 2
#define WIDEST 60
#define USUAL_WIDTH 10

/* number.c - decimal numbers with six places after the point, up to 75,047,317,648. They are whole numbers of two words,
   a million times as large, so that 0.1 + 0.2 is 0.3 here, and a sum of money is right to the last cent. */
#define PLACES 6
int   number_read(const char *s, int *n);  /* returns the characters it took, 0: none, -1: too large */
void  number_text(const int *n, int places, char *to);     /* places -1: as many as it needs. to: 27 trytes */
void  number_set(int *n, int value);
int   number_mul(int *r, const int *a, const int *b);      /* 0, or 1 when it does not fit */
int   number_div(int *r, const int *a, const int *b);

/* What a cell shows */
enum { EMPTY, NUMBER, TEXT, ERROR };
enum { NO_ERROR, IS_CIRCLE, IS_DIVISION, IS_TEXT, IS_REFERENCE, IS_LARGE, IS_WRONG };

struct value {
    char type;
    char error;
    int  n[2];
    const char *text;                      /* a part of the text of some cell, without a 0 at its end */
    int  length;
};

struct cell {
    struct value value;
    char state;                            /* for the order of calculation */
    char formula;                          /* 1: the text begins with = */
    char text[1];                          /* as it was typed; the cell is as long as it needs */
};

struct ref { int row; int col; char fixed_row; char fixed_col; };

/* cells.c */
extern char widths[COLS];
extern int  last_row, last_col;            /* the last ones that have a cell, -1 at first */
struct cell *cell_at(int row, int col);    /* NULL for an empty one */
int   cell_set(int row, int col, const char *text);        /* "" empties it. 0 or E_NOMEM */
void  cells_clear(void);
int   ref_read(const char **s, struct ref *r);             /* A1, $B$2 ... Moves *s behind it when there is one */
void  cell_name(int row, int col, char *to);
/* Gives the references in a formula another place. Returns 0, or -1 when the text gets too long for `to` */
#define MOST_TEXT 729
int   refs_move(const char *text, char *to, int rows, int cols);           /* as in a copy: those with $ stay */
int   row_insert(int row);                 /* 0, E_NOMEM, or E_INVALID when the last row is in use */
int   row_delete(int row);

/* calc.c */
void  calculate(void);
extern int circles;                        /* cells that need themselves, and one of them */
extern int circle_row, circle_col;
void  formula_value(const char *text, struct value *v);
int   formula_check(const char *text);     /* the place of a mistake, or -1 */
const char *error_name(int error);

/* file.c */
int   text_make(char **text, int *length);                 /* the whole table as text; free() it */
int   text_take(char *text);               /* 0, or the number of the line that is wrong; E_NOMEM */
int   file_load(const char *path);         /* 0, a line number or an error. The table is empty when it did not work */
int   file_save(const char *path);
int   is_csv(const char *path);

#endif
