/* stdlib.h - memory, numbers, sorting, the environment and the end of a program. */
#ifndef STDLIB_H
#define STDLIB_H

#include <stddef.h>

#define EXIT_SUCCESS 0
#define EXIT_FAILURE 1
#define RAND_MAX     193710244

void *malloc(int size);
void *calloc(int count, int size);
void *realloc(void *block, int size);
void  free(void *block);

/* Numbers. Base 0 accepts every Tern literal: 42, -42, 0t1T0, 0z01M, 0x1F.
   Base 3 and base 27 are balanced: digits T01 (or -0+) and M..Z 0..9 A..D. */
int   atoi(const char *s);
int   strtol(const char *s, char **end, int base);
float atof(const char *s);
float strtod(const char *s, char **end);   /* the nearest float; too large: the largest one, and errno is E_INVALID */
char *itoa(int value, char *text, int base);
int   abs(int value);

int   rand(void);                 /* 0 .. RAND_MAX */
void  srand(int seed);

void  qsort(void *base, int count, int size, int (*compare)(const void *, const void *));
void *bsearch(const void *key, const void *base, int count, int size, int (*compare)(const void *, const void *));

void  exit(int code);
void  _exit(int code);            /* at once: no atexit functions, no flushing */
void  abort(void);
int   atexit(void (*function)(void));

/* Environment: "NAME=value" strings that a program hands on to the programs it starts. */
char *getenv(const char *name);
int   setenv(const char *name, const char *value);   /* value NULL or "" removes it */
char *envstring(int index);                          /* "NAME=value", or NULL at the end */

int   system(const char *command);                   /* runs a line through COMMAND.EXE */

#endif
