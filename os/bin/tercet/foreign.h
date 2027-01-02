/* foreign.h - what cread.c finds in a file in C, for foreign.c. */
#ifndef FOREIGN_H
#define FOREIGN_H

#define MOST_WORD 32

enum { C_UNKNOWN = -1, C_INT = 1, C_CHAR, C_TRIT, C_FLOAT, C_VOID, C_STRUCTURE, C_FUNCTION };

/* A type, and the name that has it. */
struct ctype {
    struct ctype *next;                /* the next argument */
    int  base;
    int  stars;
    int  constant;
    int  is_static;
    int  count;                        /* of an array, 0: it is none, -1: [] */
    struct shape *shape;               /* C_STRUCTURE */
    struct ctype *result;              /* C_FUNCTION */
    struct ctype *params;
    char *said;                        /* as it is written, for messages */
    char name[MOST_WORD];
};

/* struct name { ... } */
struct shape {
    struct shape *next;
    char *from;                        /* between the braces; NULL: only its name is known */
    char *end;
    int  file;
    int  is_union;
    struct class *class;               /* once somebody has asked for it */
    int  size;                         /* in trytes; 0: not worked out */
    int  busy;
    char *why;                         /* what Tercet has nothing for */
    char name[MOST_WORD];
};
extern struct shape *shapes;

struct cfunction {
    struct cfunction *next;
    struct ctype type;
    int  at;
    int  written_out;                  /* or only announced */
    struct fun *made;                  /* the function of Tercet that C means */
};
extern struct cfunction *cfunctions;   /* in the order of the files */

struct cfile {
    struct cfile *next;
    int  file;                         /* its number in file_text, -1: nobody has read it yet */
    int  given;                        /* `use` names it, so TCT has to translate it */
    int  system;                       /* from C:\LIB: read only when something is missing */
    struct cfile *from;
    char path[1];
};
extern struct cfile *cfiles;
struct cfile *add_cfile(const char *name, struct cfile *from, int system);

char *skip_blanks(char *p, char *end);
char *read_base(char *p, char *end, struct ctype *t, int file);
char *read_name(char *p, char *end, struct ctype *t, int file);
void read_c(struct cfile *f);
void read_assembly(struct cfile *f);

#endif
