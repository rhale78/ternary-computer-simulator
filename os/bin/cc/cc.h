/* cc.h - shared by the files of CC.EXE, the Tern C compiler of TernDOS.

   text.c      memory, the table of names, and reading files line by line
   token.c     cutting lines into tokens
   prep.c      #define, #include, #if: gives the parser a stream of tokens
   type.c      types and how they are written
   build.c     expressions: checks types, works out constants, makes the tree
   parse.c     the grammar of expressions
   declare.c   declarations, structs, first values
   state.c     statements and function bodies
   registers.c which variables live in registers, and where the others are on the stack
   value.c     expressions to instructions
   flow.c      conditions, loops, switch
   write.c     the assembly text
   data.c      variables and strings
   notes.c     what the debugger is told about variables
   message.c   errors and warnings
   main.c      the command line, and starting ASM

   One function at a time becomes a tree, then instructions, and then its memory is used again for the next. */
#ifndef CC_H
#define CC_H

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <setjmp.h>
#include <ctype.h>
#include <errno.h>
#include <dos.h>

#define TRYTE_MAX 9841
#define WORD_MAX  193710244
#define NESTING   32

/* A place in the sources fits one word: the file number above ten trits of line number. */
#define FILE_OF(at)  ((at) >> 10)
#define LINE_OF(at)  ((at) - (((at) >> 10) << 10))

/* ---- text.c ---- */
struct name {                          /* one word, however often it appears */
    struct name *next;
    int  hash;
    struct macro *macro;
    struct sym *sym;                   /* what it means in the innermost scope */
    struct tag *tag;                   /* struct NAME */
    struct sym *label;                 /* for goto, in this function */
    char keyword;                      /* K_ or 0 */
    char labelled;                     /* the assembly has a label like this */
    char length;
    char text[1];
};

struct text {                          /* the characters of a "string" */
    int  length;
    char s[1];
};

void *get_memory(int size);            /* never NULL */
void *keep(int size);                  /* until the end of this source file */
void *take(int size);                  /* until the end of this function */
void forget_all(void);                 /* and everything from keep() */
void release(void);                    /* everything from take() */
struct mark {                          /* how far take() had come */
    struct piece *piece;
    char *room;
    int  size;
};
void take_mark(struct mark *m);
void take_back(struct mark *m);        /* everything from take() since the mark */
struct name *find_name(const char *text, int length, int hash);
struct name *name_of(const char *text);
void names_start(void);

struct input {                         /* an open source file */
    struct input *outer;
    char *buffer;
    char *data_end;
    char *lines_end;
    char *cursor;
    int  room;                         /* trytes in the buffer */
    int  handle;
    int  line;
    int  conditions;                   /* how many #if were open when it was included */
    char was_off;                      /* index checks were switched off in the file that includes it */
    char file;
};
extern struct input *input;
extern char *cursor;
extern int  line;                      /* being read, as a place: file and number */
int  open_input(const char *path);
void close_input(void);
int  next_line(void);
int  file_number(const char *path);
const char *file_name(int number);

/* ---- token.c ---- */
enum { T_END, T_NAME, T_NUMBER, T_REAL, T_CHARACTER, T_STRING, T_BAD };     /* T_REAL: 1.5, a float */
enum {                                 /* marks of more than one character; single ones are themselves */
    P_COMPARE = 128, P_ELLIPSIS, P_SELECT, P_ARROW, P_MORE, P_LESS, P_SHL, P_SHR, P_LE, P_GE, P_EQ, P_NE,
    P_ANDAND, P_OROR, P_PASTE,
    P_SHL_SET, P_SHR_SET, P_ADD_SET, P_SUB_SET, P_MUL_SET, P_DIV_SET, P_MOD_SET, P_AND_SET, P_OR_SET, P_XOR_SET,
    P_MASK_SET, P_LAST
};
#define F_SPACE 1                      /* there was space before it */
#define F_LINE  3                      /* it is the first of its line */
#define F_PLAIN 9                      /* a macro name that must not be expanded (again) */

struct token {
    char kind;
    char flags;
    int  at;
    int  value;                        /* number, for a float the word it is stored in, or struct name * */
    void *text;                        /* struct text *; for numbers how they were written when not in plain decimal */
};
extern int in_directive;               /* a token T_END stands at the end of the line */
void read_token(struct token *t);
void tokens_start(void);
char *spelling(struct token *t);       /* as written, for messages and # */

/* ---- prep.c ---- */
struct macro {
    struct token *body;
    int  length;
    struct name **parameters;
    char count;                        /* of parameters, or -1 for a macro without parentheses */
    char variadic;
    char busy;                         /* being expanded */
    char special;                      /* 1 __LINE__, 2 __FILE__ */
};
extern struct token tk;                /* the current token */
extern int previous;                   /* where the one before it was */
void advance(void);
struct token *peek(void);              /* the one after it */
void prep_start(void);
void define_option(char *text);        /* -D name=value */
void prep_file(const char *path);
extern char *include_folders[9];
extern int  want_checks;               /* CC /B */
extern int  checks_off;                /* #pragma bounds off, at the token tk */
extern int  function_off;              /* where a #pragma bounds off function waits for its function, or 0 */
extern int  places_off;                /* how many places of the program switch checks off */

/* ---- message.c ---- */
extern int errors;
extern jmp_buf *recover;
void error(int at, const char *format, ...);
void warn(int at, const char *format, ...);
void fail(const char *format, ...);    /* an error at the current token; gives up this statement */
void fatal(const char *format, ...);
void fatal_at(int at, const char *format, ...);
void give_up(void);                    /* ends CC and leaves no half-made files behind */
extern char *stack_limit;
void too_deep(void);
/* Functions that call themselves for every parenthesis or operator look at the stack first. */
#define CHECK_STACK() { char here; if (&here < stack_limit) { too_deep(); } }

/* ---- type.c ---- */
enum { Y_VOID, Y_CHAR, Y_TRIT, Y_INT, Y_FLOAT, Y_POINTER, Y_ARRAY, Y_STRUCT, Y_FUNCTION, Y_HOLE };

struct type {
    char kind;
    char is_volatile;
    char is_union;
    char complete;                     /* structs: the members are known */
    char variadic;
    char open;                         /* declared with () */
    int  size;                         /* structs */
    int  length;                       /* arrays, -1 when not known; functions: number of parameters */
    struct type *to;                   /* pointed to, element or result */
    struct type *pointer;              /* the pointer to this type, once somebody needed it */
    struct member *members;            /* structs; functions: the parameters */
    struct name *name;
};

struct member {
    struct member *next;
    struct name *name;                 /* NULL for unnamed ones */
    struct type *type;
    int  offset;
    int  at;
};

struct tag {
    struct tag *outer;
    struct tag *same_scope;
    struct name *name;
    struct type *type;                 /* type_int for an enum */
    int  depth;
};

extern struct type type_void, type_char, type_trit, type_int, type_float;
extern struct type *char_pointer, *int_pointer, *void_pointer;
#define IS_SCALAR(t)  ((t)->kind >= Y_CHAR && (t)->kind <= Y_POINTER)
#define IS_INTEGER(t) ((t)->kind >= Y_CHAR && (t)->kind <= Y_INT)
#define IS_FLOAT(t)   ((t)->kind == Y_FLOAT)
void types_start(void);
struct type *pointer_to(struct type *t);
struct type *array_of(struct type *element, int length);
struct type *new_type(int kind);
struct type *as_volatile(struct type *t);
int  size_of(struct type *t);
int  is_complete(struct type *t);
int  same_type(struct type *a, struct type *b);
char *show(struct type *t);            /* 'int *' */
char *show_declaration(struct type *t, const char *name);

/* ---- symbols ---- */
enum { S_GLOBAL, S_LOCAL, S_FUNCTION, S_TYPEDEF, S_CONSTANT, S_LABEL };

struct sym {
    struct sym *outer;                 /* what the name meant outside of this scope */
    struct sym *same_scope;
    struct name *name;
    struct type *type;
    char *label;                       /* in the assembly; NULL for a string */
    struct value *first;               /* globals: the first value */
    struct sym *next;                  /* in the list of globals, functions, strings or locals */
    int  at;
    int  value;                        /* constants; strings: number; locals: offset from FP; labels: number */
    int  weight;                       /* how much it is used, loops count more */
    int  from;                         /* locals: the part of the function where they exist */
    int  to;
    int  last;                         /* the line where its block ends */
    int  number;                       /* these are for notes.c: the number among the locals, or -1 */
    int  bit;
    char word;
    char stage;
    char shown;
    char kind;
    char depth;
    char is_static;
    char defined;
    char used;
    char taken;                        /* its address is taken, or 2: there was no register left; it stays in memory */
    char parameter;
    char home;                         /* register, or R_NONE */
};

struct value {                         /* part of a first value */
    struct value *next;
    int  offset;
    struct type *type;
    struct node *node;                 /* NULL for a plain number or text */
    struct text *text;                 /* the first value of an array of char */
    int  number;
};

/* ---- build.c ---- */
enum {
    N_NUMBER, N_ADDRESS, N_FRAME, N_VARIABLE, N_STRING, N_DEREF, N_FUNCTION,
    N_NARROW, N_CAST, N_NEG, N_NTI, N_PTI,
    N_ADD, N_SUB, N_MUL, N_MULH, N_DIV, N_MOD, N_AND, N_OR, N_XOR, N_MASK, N_CONSENSUS, N_DOT, N_SHL, N_SHR,
    N_COMPARE, N_EQ, N_NE, N_LT, N_LE, N_GT, N_GE,
    N_ANDAND, N_OROR, N_CHOOSE, N_SELECT, N_ASSIGN, N_UPDATE, N_COMMA, N_CALL, N_ARGUMENT,
    N_IN, N_OUT, N_SYSCALL, N_TRIT, N_SWAP, N_VA_START, N_CHECK
};

struct node {
    char op;
    char effect;                       /* does something besides giving a value */
    char calls;                        /* destroys the registers A to E */
    char need;                         /* free registers it wants besides the one for its result */
    char old;                          /* N_UPDATE: the value from before counts, x++. N_CHECK: one behind the end is allowed, too */
    char how;                          /* N_UPDATE: the operation, N_ADD ... */
    struct type *type;
    struct node *a;
    struct node *b;
    struct node *c;
    struct node *d;
    struct sym *sym;
    int  value;                        /* number, or offset for N_ADDRESS, N_FRAME and N_DEREF, or elements for N_CHECK */
    int  at;                           /* N_CHECK only */
    char open;                         /* an array at the end of a struct that stands for "as many as there is room for" */
    struct node *check;                /* an array element: the N_CHECK of its index, if it has one */
    struct wrong *wrong;               /* or what is wrong with its constant index */
};

void build_start(void);
struct node *new_node(int op, struct type *type, struct node *a, struct node *b);
struct node *number(int value, struct type *type);
struct node *string_node(struct text *text);
struct node *variable(struct sym *s);
struct node *decay(struct node *e);
struct node *retype(struct node *e, struct type *type);
struct node *cast(int at, struct type *type, struct node *e);
struct node *convert(int at, struct type *type, struct node *e, const char *what);
struct node *unary(int at, int mark, struct node *e);
struct node *address_of(int at, struct node *e);
struct node *dereference(int at, struct node *e);
struct node *element(int at, struct node *array, struct node *index);   /* array[index], with a check if it is wanted */
extern int  unchecked;                 /* inside of UNCHECKED() or of a function without checks */
extern struct wrong *wrong_indexes;    /* constant ones: only at the end of the statement it is sure that no & belongs to them */
void report_wrong(void);
struct node *member(int at, struct node *e, struct name *name, int through_pointer);
struct node *binary(int at, int op, struct node *a, struct node *b);
struct node *logical(int at, int op, struct node *a, struct node *b);
struct node *condition(int at, struct node *e);
struct node *sign_word(int at, struct node *e);        /* a whole number with the sign of e */
struct node *choose(int at, struct node *c, struct node *yes, struct node *no);
struct node *select(int at, struct node *s, struct node *neg, struct node *zero, struct node *pos);
struct node *assign(int at, struct node *place, struct node *value);
struct node *update(int at, int op, struct node *place, struct node *value, int old);
struct node *comma(struct node *a, struct node *b);
struct node *call(int at, struct node *function, struct node *arguments, int count);
struct node *builtin(int at, struct name *name, struct node *arguments, int count);
int  fold(int op, int a, int b);
char *mark_text(int mark);
extern struct sym *strings;
extern int  nodes;                     /* how many were made: tells how large a statement is */
extern int  function_calls;            /* this function calls others, so nothing can stay in A to E */
extern int  weight;                    /* of a use at this place: 1, more inside loops */

/* ---- the library: os/lib/float.c ----
   The T18 has no instructions for floats. Operators on them become calls of these functions, and for constants CC calls
   them itself. A float travels as the word it is stored in. */
int __fadd(int a, int b);
int __fsub(int a, int b);
int __fmul(int a, int b);
int __fdiv(int a, int b);
int __fneg(int a);
int __fcmp(int a, int b);
int __ffrom(int n);
int __fint(int a);
int __fread(const char *s, char **end);

/* ---- parse.c ---- */
#define AT_NAME(k) (tk.kind == T_NAME && ((struct name *)tk.value)->keyword == (k))
int  accept(int mark);
int  accept_word(int keyword);
void expect(int mark, const char *where);
struct node *parse_expression(void);
struct node *parse_assignment(void);
struct node *parse_conditional(void);
int  parse_constant(const char *what);
struct text *parse_string(void);
struct text_list {                       /* texts that stand next to each other */
    struct text_list *next;
    struct text *text;
};
struct text_list *parse_strings(void);
void operators_start(void);
extern char precedences[P_LAST];       /* by the kind of the token; 0 for everything that is no operator */
extern char operations[P_LAST];        /* N_ADD ... */
extern struct node *in_parentheses;    /* to tell if ((a = b)) from if (a = b) */
char *describe(void);                  /* the current token, for messages */

/* ---- declare.c ---- */
enum {
    K_AUTO = 1, K_BREAK, K_CASE, K_CHAR, K_CONST, K_CONTINUE, K_DEFAULT, K_DO, K_ELSE, K_ENUM, K_EXTERN, K_FOR, K_GOTO,
    K_IF, K_INT, K_LONG, K_REGISTER, K_RETURN, K_SHORT, K_SIGNED, K_SIZEOF, K_STATIC, K_STRUCT, K_SWITCH, K_TRIT,
    K_TYPEDEF, K_UNION, K_UNSIGNED, K_VOID, K_VOLATILE, K_WHILE, K_BRANCH, K_ASM, K_FLOAT, K_DOUBLE
};
extern int  depth;                     /* of scopes; 0 is outside of functions */
extern struct sym *function;           /* being read */
extern struct sym *globals, *locals;
extern int  moment;                    /* counts declarations and ends of scopes */
void open_scope(void);
void close_scope(int at);                /* "at": where it ends */
struct sym *declare(struct name *name, int kind, struct type *type, int at);
struct sym *hidden_variable(struct type *type);        /* a local variable of our own, until the end of the block */
struct sym *reversed(struct sym *list);
int  at_type(struct token *t);
struct type *parse_type_name(void);
void declare_start(void);
void parse_file(void);
void excuse_unfinished(void);          /* after a mistake: see declare.c */
void parse_local(void);                /* a declaration inside a function */
struct name *expect_name(const char *what);
char *parse_asm(void);

/* ---- state.c ---- */
enum {
    X_EXPRESSION, X_IF, X_LOOP, X_FOR, X_DO, X_SWITCH, X_BRANCH, X_CASE, X_LABEL, X_GOTO, X_BREAK, X_CONTINUE, X_RETURN,
    X_ASM, X_BLOCK, X_DECLARE
};

struct state {                         /* a statement */
    struct state *next;
    char op;
    int  at;
    int  end;                          /* line of the end */
    struct node *a;
    struct node *b;
    struct state *body;                /* then; neg */
    struct state *other;               /* else; zero; start of for */
    struct state *third;               /* pos; the cases of a switch are linked through this */
    struct sym *sym;
    int  value;                        /* loops: the moment they begin */
    char *text;
};
extern struct state **tail;            /* where the next statement is added */
struct state *add_state(int op, int at);
void parse_body(struct sym *f, struct member *parameters);
extern int has_assembly;
extern int jumps;                      /* number of the newest label */

/* ---- registers.c ---- */
enum { R_A, R_B, R_C, R_D, R_E, R_X = -1, R_Y = -2, R_FP = -3, R_SP = -4, R_NONE = 99 };
extern int  scratch;                   /* registers A.. that expressions may use: 5, or fewer when variables live there */
extern int  frame;                     /* trytes for local variables */
extern int  saves_x, saves_y;
extern int  has_frame;                 /* FP is set up */
void choose_registers(struct sym *f);

/* ---- value.c ----
   "to" is the register for the result. The registers A up to but not including "free" hold values that are still
   needed (only "to" itself may be overwritten); the ones from "free" on can be used for anything. */
void value_to(struct node *e, int to, int free);
int  value_in(struct node *e, int to, int free);       /* returns the register: a variable's own one if it has one */
void effect(struct node *e, int free);
void sign_of(struct node *e, int free);
void jump_if(struct node *e, int wanted, int label, int free);
void store_first(struct sym *s, struct value *v);
void clear(struct sym *s, int size);
void copy_to_local(struct sym *s, struct sym *image, int size);

/* ---- flow.c ---- */
void write_function(struct sym *f, struct state *body, struct sym *older);

void forget_ways_out(void);
void write_ways_out(void);             /* where failed index checks go */
extern char helped[];                  /* by file number: write_data has to write the helper for its checks */

/* ---- notes.c ---- */
extern int  want_notes;
extern int  notes_due;                 /* write_places has something to say */
extern char changing[9];               /* by register + 4: 1 while its variable gets a new value, 2 when part of that is in it */
void notes_start(void);
void notes_begin(struct sym *f, struct sym *end);
void notes_end(void);
void write_places(void);
void note_declared(struct sym *s);
int  start_change(struct sym *s);
void end_change(struct sym *s, int outer);
void register_changed(const char *op, int r);
void note_leaving(int r);
void note_jump(int label);
void note_label(int label, int reached);
void note_return(int began);
void note_assembly(void);
void note_global(struct type *t);
void note_structs(void);
#define SAY_PLACES() if (notes_due) { write_places(); }
#define CHANGED(op, r) if (changing[(r) + 4]) { register_changed(op, r); }

/* ---- write.c ---- */
extern int unreachable;                /* nothing gets here, so nothing is written until the next label */
void open_output(const char *path);
void close_output(int good);
void put(const char *text);
void put_character(int c);
void put_number(int n);
void put_symbol(struct sym *s, int offset);            /* @x+4 */
void op_plain(const char *op);
void op_one(const char *op, int r);
void op_two(const char *op, int to, int from);
void op_number(const char *op, int to, int from, int number);
void op_address(const char *op, int to, struct sym *s, int offset);
void op_memory(const char *op, int r, const char *before, int base, struct sym *s, int offset, const char *after);
void jump(const char *op, int label);
void jump_three(int less, int greater);
void ask_label(int label);
void forget_labels(void);
void place_label(int label);           /* only written when somebody jumps there */
void settle(void);                     /* writes a JMP that was held back */
void op_label(const char *op, int r, int label);
void op_through(const char *op, int r);
void put_offset(int offset);
void put_helper(int file);
void call_helper(int file);
void put_register(int r);
void begin_block(struct sym *s, const char *section);
void put_line(int at);

/* ---- main.c ---- */
extern int parts;                      /* so many files were begun */
void remove_parts(void);               /* the .$$$ files */

/* ---- data.c ---- */
void write_data(void);
void write_object(struct sym *s, struct value *first);
void forget_index(void);
int  library_has(const char *name);
extern int decorate;                   /* static names get the file name added */
extern char unit[40];
extern char library_folder[PATH_MAX];

#endif
