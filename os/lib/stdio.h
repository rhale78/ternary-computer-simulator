/* stdio.h - buffered files. */
#ifndef STDIO_H
#define STDIO_H

#include <stddef.h>
#include <stdarg.h>
#include <sys.h>

/* A tryte in a file may have any value from -9841 to 9841, and -1 is one of them.
   So the end of a file is marked by the first number that does not fit a tryte. */
#define EOF          (-9842)
#define BUFSIZ       729          /* one disk sector */
#define FILENAME_MAX 162

typedef struct FILE {
    int   handle;                 /* system handle, or -1 when the "file" is a string */
    char *buffer;                 /* NULL until first used */
    int   size;                   /* room in the buffer */
    int   pos;                    /* next tryte to take out or put in */
    int   end;                    /* trytes that were read into the buffer */
    char  writing;                /* 1 when the buffer holds output that is not written yet */
    char  bylines;                /* 1: flush after every line, 0: when full, -1: not known yet */
    char  eof;
    char  error;
    int   lost;                   /* strings: characters that did not fit; files: the lock between threads */
    struct FILE *next;            /* list of open files, so that exit() can flush them */
} FILE;

extern FILE __stdfiles[3];
#define stdin  (&__stdfiles[0])
#define stdout (&__stdfiles[1])
#define stderr (&__stdfiles[2])

FILE *fopen(const char *path, const char *mode);     /* r w a, with + for both; b and t are ignored */
FILE *fdopen(int handle, const char *mode);
int   fclose(FILE *f);
int   fflush(FILE *f);                               /* NULL flushes everything */
int   fread(void *to, int size, int count, FILE *f);
int   fwrite(const void *from, int size, int count, FILE *f);
int   fseek(FILE *f, int offset, int from);
int   ftell(FILE *f);
void  rewind(FILE *f);
int   feof(FILE *f);
int   ferror(FILE *f);
void  clearerr(FILE *f);
int   fileno(FILE *f);

int   getc(FILE *f);
int   fgetc(FILE *f);
int   ungetc(int c, FILE *f);
int   getchar(void);
char *fgets(char *line, int size, FILE *f);          /* keeps the \n */
char *gets_s(char *line, int size);                  /* a line from the keyboard, without the \n */

int   putc(int c, FILE *f);
int   fputc(int c, FILE *f);
int   putchar(int c);
int   puts(const char *s);
int   fputs(const char *s, FILE *f);

/* %d %i %u %s %c %x %X %o %b %p %%, and for ternary %t (trits, T01) and %z (base 27).
   Flags - + 0 and space, then width and .precision, either as * too. An l is ignored. */
int   printf(const char *format, ...);
int   fprintf(FILE *f, const char *format, ...);
int   sprintf(char *to, const char *format, ...);
int   snprintf(char *to, int size, const char *format, ...);
int   vprintf(const char *format, va_list args);
int   vfprintf(FILE *f, const char *format, va_list args);
int   vsprintf(char *to, const char *format, va_list args);
int   vsnprintf(char *to, int size, const char *format, va_list args);

/* %d %i (any literal) %x %t %z %s %c %n %%, a width, and * to skip a field. */
int   sscanf(const char *text, const char *format, ...);

int   remove(const char *path);
int   rename(const char *from, const char *to);
void  perror(const char *what);                      /* uses the last error of this library */
extern int errno;

#endif
