/* asm.h - shared by the files of ASM.EXE, the assembler of TernDOS.

   source.c    reading files in large pieces, and cutting lines into tokens
   names.c     the table of names: instructions, registers and symbols
   parse.c     lines, labels, directives and .func blocks
   operand.c   instructions and their operands
   express.c   constant expressions
   macro.c     .macro
   library.c   functions of LIBC.ASM, fetched one by one
   shared.c    names of shared libraries, for /SHARED
   layout.c    which blocks stay, how long each jump is, where everything goes
   output.c    NAME.EXE and NAME.SYM
   listing.c   the listing of -l
   message.c   errors
   main.c      the command line

   How it works: instructions are encoded at once into one buffer per section, as if every jump were short and every
   block stayed. Whatever cannot be known yet - labels, jumps, .align - is noted in a list of fixes. When all sources
   are read, layout.c finds what is used, fetches missing functions from the library and decides which jumps must grow.
   Then the buffers are written out block by block with the fixes filled in. Nothing is ever read twice. */
#ifndef ASM_H
#define ASM_H

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <setjmp.h>
#include <ctype.h>
#include <dos.h>

#define TRYTE_MAX 9841
#define WORD_MAX  193710244
#define NESTING   32
#define SIZE_LIMIT 4782969              /* all of the upper RAM */

/* sections */
#define TEXT 0
#define DATA 1
#define BSS  2

/* tokens; everything else is the character itself */
#define T_END    1
#define T_NAME   2
#define T_NUMBER 3
#define T_STRING 4

/* instruction forms, as in the top trit of the first tryte */
#define FORM_R -1
#define FORM_I 0
#define FORM_L 1

/* what a word means besides being a symbol */
enum { W_PLAIN, W_REGISTER, W_INSTRUCTION, W_DIRECTIVE, W_MACRO };

struct name {
    struct name *next;                 /* with the same place in the table */
    int  hash;
    struct sym *sym;                   /* the symbol, or NULL. For .names only valid while scope is the current one */
    int  scope;
    int  meaning;                      /* register field, index into the instructions, directive or macro */
    char kind;                         /* W_ */
    char form;                         /* the suffix .I or .L, or FORM_R for none */
    char length;
    char text[1];                      /* as long as needed */
};

enum { S_UNDEFINED, S_LABEL, S_CONSTANT, S_EXPRESSION, S_IMPORT };    /* S_IMPORT: in a shared library, see shared.c */

struct sym {
    struct name *name;
    struct sym *next;                  /* the labels of a section in order; or the symbols of a scope */
    int  value;                        /* offset in the section's buffer, or in the library, or the constant */
    struct node *expression;           /* a constant that depends on labels or on later constants */
    int  block;
    int  line;                         /* of the definition, or of the first use while there is none */
    char file;
    char kind;                         /* S_ */
    char section;                      /* S_IMPORT: 2 * library, and one more for a variable */
    char seen;                         /* already followed by layout.c */
    char local;                        /* a .name, or the nameless mark behind a $ */
    char busy;                         /* being worked out: catches constants defined by themselves */
    char real;                         /* a constant with a point: its value is a float */
};

/* A constant expression that has to wait for the layout. */
enum { N_NUMBER, N_SYMBOL, N_ADD, N_SUBTRACT, N_MULTIPLY, N_DIVIDE, N_REMAINDER, N_NEGATE, N_LOW, N_HIGH };

struct node {
    char op;
    int  number;                       /* or the symbol */
    struct node *left;
    struct node *right;
};

/* What the expression reader returns: a number, symbol + number, or a node. */
enum { V_NUMBER, V_SYMBOL, V_NODE };

struct value {
    int  number;
    int  ref;                          /* struct sym * or struct node * */
    char kind;
};

/* A place in a buffer to fill in later. */
enum {
    K_JUMP,                            /* a relative jump in form I that may grow */
    K_GROWN,                           /* the same after growing: one tryte more in the file than in the buffer */
    K_SHORT,                           /* .I was written */
    K_LONG,                            /* .L was written */
    K_BRANCH,                          /* first target of BR3 */
    K_BRANCH2,
    K_WORD,                            /* a word that may be an address */
    K_TRYTE,
    K_IMMEDIATE,                       /* the constant of a form I instruction */
    K_SPACE,                           /* one tryte in the buffer, .number trytes in the file */
    K_ALIGN
};

/* Targets: a symbol, an offset in one of the buffers (0..2), a node or a plain number. */
#define TO_SYMBOL 3
#define TO_NODE   4
#define TO_NUMBER 5

struct fix {
    int  at;                           /* offset in the buffer: of the instruction for jumps, else of the place itself */
    int  target;
    int  add;
    char to;
    char kind;
};

/* From this offset on, the code comes from this line. */
struct spot {
    int  at;
    int  line;
    char file;
};

/* A .func block, or a run of code outside of any. */
struct block {
    struct name *name;                 /* NULL outside of .func */
    int  from[3];                      /* its part of each buffer */
    int  to[3];
    int  fix_from[3];
    int  fix_to[3];
    int  line;
    char file;
    char kept;
};

/* What stands in the data from this offset on: .groups groups, all of them .repeat times. */
struct mark {
    int  at;
    int  block;
    int  repeat;
    int  first;                        /* in the list of groups */
    int  groups;
};

struct group {
    int  kind;                         /* index in data_kinds[] */
    int  count;
};

/* What a compiler tells the debugger with .note. */
struct note {
    int  at;
    int  block;
    char *text;
    int  length;
};

struct list {                          /* an array that grows */
    char *items;
    int  count;
    int  room;
    int  size;                         /* of one item */
};

/* --- message.c --- */
extern int errors;
extern jmp_buf *recover;               /* where fail() goes on */
void fail(const char *format, ...);                                /* error in the current line; does not return */
void error_at(int file, int line, const char *format, ...);
void warn_at(int file, int line, const char *format, ...);
void fatal(const char *format, ...);                               /* ends the program */
int  distance(const char *a, const char *b);                       /* how many typing mistakes apart */
int  nearest_limit(const char *word);

/* --- source.c --- */
extern int token;
extern char *token_start;
extern struct name *token_name;
extern int token_number;
extern int token_real;                 /* the number has a point or an exponent, and token_number is a float */
extern struct list *wide_text;         /* when set, strings are added to it as int, so that any character fits */
extern int string_length;
extern char *string_text;
extern char *cursor;                   /* behind the token */
extern int  line;                      /* line being read, and its file */
extern int  file;
extern int  at_line;                   /* the line that errors and debug information speak of */
extern int  at_file;
extern int  overridden;                /* .line has set at_line */
extern struct macro *in_macro;         /* being expanded */
extern struct list files;              /* char * */
void *get_memory(int size);            /* never NULL */
void *keep(int size);                  /* small pieces that are never freed */
void *add_item(struct list *list);
void list_start(struct list *list, int size, int room);
int  file_number(const char *path);
const char *file_name(int number);
void advance(void);
int  accept(int mark);
int  followed_by(int c);
char *token_text(void);                /* for messages */
int  read_file(const char *path);      /* parses a file; 0 when it cannot be opened */
void read_text(char *text, int length, int number, int first_line);
char *rest_of_line(int *length);
int  next_line(void);
void start_reading(void);

/* --- names.c --- */
struct instruction {
    char *text;
    char op;
    char shape;
    char rs;
    char forms;                        /* 1: form I exists, 2: form L exists, 3: both */
};
extern struct instruction instructions[];
extern struct name **names;            /* the table; index -1093..1093 */
#define NAME_MASK  0t1111111
#define NAME_HALF  1093
void names_start(void);
struct name *find_name(const char *text, int length, int hash);
struct name *name_of(const char *text);
int  same_text(const char *a, const char *b, int length);          /* length > 0 */

/* --- parse.c --- */
extern int  section;
extern char *out;                      /* next free tryte in the buffer of the section */
extern char *out_end;                  /* grow before going past this */
extern char *buffers[3];
extern int  bss_size;
extern int  block;                     /* index of the open block, or -1 */
extern int  statement;                 /* offset of the current statement: the value of $ */
extern int  has_gaps;                  /* .space or .align in .text: distances may grow a lot */
extern struct list blocks;
extern struct list fixes[3];
extern struct list spots[3];
extern struct list marks[3];           /* the types of the data */
extern struct list groups;
extern struct list notes[3];
extern const char *data_kinds[];
extern int  scope_pinned;              /* an expression keeps pointing at a symbol of the scope */
extern int  includes_failed;
extern struct sym *being_defined;
extern struct sym *labels[3];          /* the global labels of each section, in order */
void parse_start(void);
void parse_lines(void);
void source_start(void);
void source_end(void);
void save_section(void);
int  here(void);
int  section_size(int number);
void make_room(int count);
void note_spot(void);
void add_fix(int kind, int at, struct value *v);
void need_block(void);
struct sym *symbol_of(struct name *name);
struct sym *new_symbol(int is_local);
void end_scope(void);
void expect_end(void);

/* --- operand.c --- */
void parse_instruction(struct name *name);
void check_short(int op, int value);

/* --- express.c --- */
extern int space;                      /* an address just worked out counts in this program: 0, or in a library: 1 + sym.section */
extern int is_real;                    /* the expression just read is a float */
void parse_expression(struct value *v);
void parse_offset(struct value *v);
struct node *make_node(struct value *v);
int  compute(int op, int left, int right);
int  evaluate(struct node *node, int *bases);        /* after the layout */
int  symbol_value(struct sym *s, int *bases);

/* --- macro.c --- */
struct macro {
    struct name *name;
    int  parameters;
    char *parameter[9];
    char *body;
    int  length;
    int  labels;
    char *label[18];                   /* local labels defined in the body */
};
void define_macro(void);
void use_macro(struct name *name);

/* --- library.c --- */
extern char library_path[PATH_MAX];
int  library_open(void);
int  library_fetch(struct name *name); /* parses the block that defines a name; 0 when there is none */
char *load_index(const char *path, int *size);
char *find_line(char *index, int size, struct name *name);         /* what stands behind the name, or NULL */

/* --- shared.c --- */
extern int sharing;
extern int shared_count;
extern int shared_variables;
void shared_open(void);
int  shared_find(struct sym *s);
void shared_check(void);                                           /* does the program replace something of the C library? */
void shared_place(int from, int address, int is_call);
void shared_settle(void);
void shared_write(void (*put)(const char *from, int count));

/* --- layout.c --- */
extern int text_end;
extern int data_end;
extern int bss_end;
void find_used(void);
int  lay_out(void);
extern int stack_size;                 /* what .equ __stack asks for */
extern int trusted;                    /* and .equ __trusted */
extern int has_windows;                /* and .equ __windows */
extern int checked;                    /* and .equ __checked */
int  final_address(int section, int offset);
extern int fixing;
extern int fixing_section;
void find_spot(void);
int  fix_value(struct fix *fix, int *bases);

/* --- output.c --- */
int  write_program(const char *path, int entry, int stack);
void write_symbols(const char *path);
void keep_output(void);                /* now the two files take the place of older ones */
void drop_output(void);                /* or they do not */

/* --- listing.c --- */
void write_listing(const char *path, const char *program, char **sources, int count);

/* --- main.c --- */
extern int listing;

#endif
