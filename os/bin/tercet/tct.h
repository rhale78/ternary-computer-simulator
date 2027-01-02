/* tct.h - what the parts of the Tercet compiler know of each other.

   The way of a program through the files:

       source.c    reads the files
       token.c     cuts the text into words, numbers and signs
       parse.c     statements, classes ...
       express.c   and expressions become a tree
       type.c      types: the same type is not always the same address, so compare them with same()
       names.c     variables, functions and classes, and who can see them
       check.c     gives every expression its type, and says what is wrong
       call.c      calls, also of what is built in
       class.c     classes, roles, packed records and tables
       generic.c   class Stack of T
       pointer.c   pointer to T, and @x
       foreign.c   use "FAST.C": functions and structs of C, and C that calls Tercet
       cread.c     finds them in the file
       flow.c      statements
       write.c     puts the C text together: out()
       value.c     expressions as C
       work.c      statements as C
       system.c    pin[3], clock.second, file("A.TXT").size ...
       event.c     on data(o) as Type: objects tell what happens to them
       watch.c     on, when, once and live: what they depend on, and what an assignment has to tell them
       shape.c     classes and the descriptions of types as C
       main.c      the command line, and CC.EXE at the end

   A function without types for its arguments is checked once for each set of types, on the same tree. So what the check
   writes into the tree is only valid until the next check, and such a function is checked again before it is written. */
#ifndef TCT_H
#define TCT_H

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <setjmp.h>
#include <dos.h>

/* A place in the source is one word: the file in the high tryte, the line in the low one. */
#define AT(file, line) ((line) + 19683 * (file))
#define LINE_OF(at)    ((at) @ 9841)
#define FILE_OF(at)    ((at) >> 9)

/* --- main.c, message.c --- */
extern int errors;
extern int testing;                    /* TCT /T: the test blocks run, and what the program itself does is left out */
extern jmp_buf *recover;               /* where fail() goes */
extern char *stack_limit;

void *get(int size);                   /* memory that is never given back, all 0 */
char *copy_text(const char *from, int length);
void error(int at, const char *format, ...);     /* %s %d as usual, %n struct name, %t struct type */
void warning(int at, const char *format, ...);
void note_call(const char *text);      /* what error() adds: which call of a function without types it is about */
void fail(const char *format, ...);    /* an error at the present token, and the statement is given up */
void fatal(const char *format, ...);
void look_at_stack(void);              /* fails when there is too little left */
void message_text(char *to, int size, const char *format, va_list args);

/* --- source.c --- */
#define MOST_FILES 81
extern char *file_text[MOST_FILES];
extern char *file_name[MOST_FILES];    /* as it was given, for messages */
extern int file_count;
int  read_source(const char *path, const char *shown);     /* its number, or -1 */

/* --- names --- */
struct sym;
struct name {
    struct name *next;
    struct sym *sym;                   /* what it means here, the innermost first */
    int  key;                          /* K_ of a word that is part of the language, or 0 */
    int  declared;                     /* a function of the library whose prototype is written */
    int  inner_at;                     /* a variable of this name in a function: where, and in which one. For messages */
    struct name *inner_fun;
    int  inner_set;                    /* a function or reaction changes a variable of this name */
    int  pointed;                      /* @name stands somewhere: what is known of it can be wrong at any time */
    struct sym *foreign;               /* a function of a header, used when the name means nothing else */
    int  built;                        /* see call.c: 0 nobody asked yet, -1 not built in */
    int  length;
    char text[1];
};
struct name *name_of(const char *text);
struct name *name_from(const char *text, int length);

/* --- token.c --- */
enum {
    K_END, K_NEWLINE, K_BROKEN, K_NAME, K_INT, K_REAL, K_DECIMAL, K_TEXT, K_PATTERN,
    /* words that cannot be names */
    K_LET, K_VAR, K_LIVE, K_FUN, K_CLASS, K_ROLE, K_NEW, K_PROP, K_HIDDEN, K_SELF, K_SUPER, K_IF, K_ELIF, K_MAYBE, K_ELSE,
    K_MATCH, K_WHILE, K_FOR, K_IN, K_IS, K_WITH, K_BREAK, K_CONTINUE, K_RETURN, K_YIELD, K_TRY, K_CATCH, K_ALWAYS, K_FAIL, K_ASSERT,
    K_SAY, K_WRITE, K_ASK, K_AND, K_OR, K_NOT, K_YES, K_NO, K_NOTHING, K_USE, K_FN, K_THEN, K_ENDING, K_DO, K_WHERE,
    /* signs */
    K_LEFT, K_RIGHT, K_OPEN, K_CLOSE, K_BRACE, K_UNBRACE, K_COMMA, K_DOT, K_COLON, K_ARROW, K_QUESTION, K_SAFE, K_PIPE,
    K_SET, K_ADD_SET, K_SUB_SET, K_MUL_SET, K_DIV_SET, K_IDIV_SET, K_MOD_SET,
    /* operators with two sides, up to K_POWER; the order of these is used in tables */
    K_ELSEWISE, K_EQ, K_NE, K_LT, K_LE, K_GT, K_GE, K_COMPARE, K_RANGE, K_MIN, K_MAX, K_SUM, K_MASK,
    K_SHL, K_SHR, K_ROL, K_PLUS, K_MINUS, K_STAR, K_SLASH, K_IDIV, K_MOD, K_POWER, K_INVERT,
    K_COUNT
};
struct token {
    int  kind;
    int  at;
    struct name *name;
    int  value;                        /* of a number; a K_DECIMAL has its upper six digits in high */
    int  high;
    char *text;                        /* K_PATTERN: behind 0t. K_TEXT: behind the quote; K_NAME: where it begins */
    int  length;
    int  tight;                        /* nothing between it and the next one */
    int  glued;                        /* nothing between it and the one before */
};
extern struct token tk;
void tokens_start(void);
void open_file(int file);              /* the first token of a file */
void next(void);
int  took(int kind);                   /* if it is there: 1, and on to the next */
void need(int kind, const char *where);
const char *token_name(int kind);      /* for messages */
const char *found(void);               /* the present token, for messages */
int  word(const char *text);           /* the present token is this name, and something that is no operator follows */
int  following(void);                  /* the next character behind the token that is no blank */
int  line_has(int kind, int something_behind);     /* does the rest of this line have K_DO at its end, or K_THEN in it ...? */
void skip_line(void);                  /* after a mistake */
void next_or_line(void);               /* like next(), but a sign at the end of the line does not take the next one along */
int  no_brackets(void);                /* a block inside of brackets has lines again -> what brackets() wants later */
void brackets(int depth);
char *text_place(void);                /* for texts with values in them: where the reader stands */
void continue_at(char *p);
void deeper(int by);                   /* brackets: lines do not end */

/* --- the tree --- */
enum {
    N_INT, N_REAL, N_DECIMAL, N_STRING, N_TEXT, N_FORMAT, N_TRUTH, N_NOTHING, N_LIST, N_MAP, N_TUPLE, N_NAME, N_MEMBER,
    N_INDEX, N_CALL, N_NAMED, N_BINARY, N_UNARY, N_AND, N_OR, N_NOT, N_RANGE, N_FN, N_EACH, N_MATCH, N_ARM, N_CHOOSE, N_IS, N_ADDRESS, N_REGION,
    N_ASK, N_WAIT, N_SYSTEM, N_CONVERT, N_SELF, N_SUPER, N_SAFE, N_WITH, N_TEMP, N_PUT, N_PUT_TRIT,
    /* patterns in the arms of match */
    N_SIGN, N_TRITS, N_BIND, N_ELSE, N_ARG,
    /* types */
    N_T_NAME, N_T_LIST, N_T_MAP, N_T_TUPLE, N_T_FN, N_T_MAYBE, N_T_SERIES, N_T_SET, N_T_OF, N_T_POINTER, N_T_GIVEN,
    /* statements */
    N_VAR, N_UNPACK, N_ASSIGN, N_SAY, N_IF, N_WHILE, N_FOR, N_BREAK, N_CONTINUE, N_RETURN, N_YIELD, N_OVER, N_TRY, N_FAIL, N_ASSERT, N_DO,
    N_BLOCK, N_ASM, N_ON, N_LEAVE, N_ERASE, N_TOGETHER, N_APART, N_GRAPHICS, N_EVERY, N_EMIT, N_STOP, N_RETRY, N_HANDLER, N_SHOW, N_TEST, N_NONE,
    /* declarations */
    N_FUN, N_PARAM, N_CLASS, N_FIELD, N_PROP, N_NEW, N_EVENT, N_ROW, N_CONTROL
};
struct node {
    int  kind;
    int  at;
    int  op;                           /* K_ of an operator, and other things that are told where they are used */
    struct type *type;
    struct node *a;
    struct node *b;
    struct node *c;
    struct node *d;
    struct node *e;
    struct node *next;                 /* in a list */
    struct name *name;
    struct sym *sym;
    char *text;
    int  value;
    int  high;
    int  effect;                       /* 0 always the same, 1 depends on variables, 2 changes something */
    struct fun *fun;
};
struct node *node(int kind);           /* at the present token */

/* --- parse.c, express.c --- */
struct node *node_at(int kind, int at);
struct node *member_of(struct node *a, struct name *name, int at);
struct node *copy_of(struct node *n);
void negate(struct node *n);
struct node *parse_file(int file);     /* its statements; functions and classes are declared on the way */
struct node *block(const char *of, int at);                /* the lines of a block, up to the `end` that belongs to it */
void close_block(void);                /* takes that `end`, and checks what stands behind it */
struct node *statement(void);
struct node *expression(void);
struct node *expression_from(struct node *left);           /* goes on behind an operand that was read already */
struct node *operand(void);            /* with calls, places and members */
struct node *type_expression(void);
struct node *with_unit(struct node *value);                /* 2 s */
struct node *later(struct node *value, struct node *type, int which);              /* a function that gives this value */
struct node *parameters(int closing);
struct node *match_arms(int as_value);
void each(struct node *n);               /* from `for` on: loops and comprehensions */
extern int trusted;
extern int inner;                      /* functions and reactions are open around what is read now */

/* --- type.c --- */
enum { T_ERROR, T_NONE, T_NOTHING, T_TRIT, T_TRUTH, T_TRYTE, T_INT, T_REAL, T_DECIMAL, T_BIG, T_TEXT, T_LIST, T_MAP, T_TUPLE, T_FN,
       T_MAYBE, T_OBJECT, T_PACKED, T_WATCH, T_EVENT, T_RANGE, T_SERIES, T_POINTER, T_STRUCT, T_UNKNOWN };
struct type {
    int  kind;
    struct type *a;                    /* of the items, of the keys, behind the ?; T_UNKNOWN: what it turned out to be */
    struct type *b;                    /* of the values, of the result */
    struct types *list;                /* T_TUPLE, T_FN */
    struct class *class;
    int  event;                        /* T_EVENT: E_DATA ... */
    struct node *from;                 /* E_INPUT: the devices */
    int  number;                       /* of its description in the C text */
};
struct types {
    struct type *type;
    struct types *next;
};
extern struct type t_error, t_none, t_nothing, t_trit, t_truth, t_tryte, t_int, t_real, t_decimal, t_big, t_text, t_range, t_watch;
struct type *type_new(int kind, struct type *a, struct type *b);
struct type *list_of(struct type *item);
struct type *maybe_of(struct type *a);
struct type *set_of(struct type *item);                    /* a map whose values are nothing: most of the rules are the same */
int  is_a_set(struct type *t);
struct type *pointer_to(struct type *shown);
struct type *object_of(struct class *class);
struct type *unknown(void);
struct types *types_add(struct types *list, struct type *type);    /* behind the last one */
struct type *real_type(struct type *t);                    /* follows T_UNKNOWN */
int  same(struct type *a, struct type *b);                 /* settles what is unknown */
int  fits(struct type *from, struct type *to);             /* 0 not, 1 as it is, 2 it has to be converted */
int  is_address(struct type *t);       /* the collector has to look at it */
int  is_settled(struct type *t);
struct type *series_of(struct type *item);                 /* what a function with yield gives, one after the other */
int  known(struct type *t);            /* settled, all the way down */
void type_text(struct type *t, char *to, int size);
struct type *type_from(struct node *tree);                 /* what a type in the source means */

/* --- names.c --- */
enum { S_VAR, S_FUN, S_CLASS, S_FIELD, S_PROP, S_METHOD, S_EVENT, S_FOREIGN };
struct sym {
    int  kind;
    struct name *name;
    struct sym *outer;                 /* what the name meant before */
    struct sym *below;                 /* the variable declared before it, of the same function; or the next member */
    int  at;
    struct type *type;
    struct type *now;                  /* what is known of it here: after "is nothing" and "is Circle" */
    struct node *tree;
    struct fun *fun;                   /* the function that has it, NULL: the program */
    struct class *class;               /* the class itself, or the one that has this member */
    struct sym *from;                  /* in a function value: the variable that was taken along. Methods: the first one of
                                          this name in the parents */
    struct fun *instances;
    int  number;                       /* 0: the C name is the plain one */
    char constant;
    char hidden;
    char boxed;                        /* function values share it, so it has a block of its own */
    char captured;
    int  slot;                         /* a method that a child replaces: its place behind struct t_class, from 1 */
    char state;                        /* 1: being worked on */
    char used;
    /* For watches, see watch.c */
    struct sites *sites;               /* those that depend on it */
    struct sites *reads;               /* on read(it) */
    int  depth;                        /* of the block to which it belongs */
    struct type *early;                /* the type of a variable that a watch names above its declaration */
    char later;                        /* the program has to know whether it has a value already */
    int  time;                         /* a variable of the program: when it was declared, counted */
    int  pointed;                      /* where a pointer to it is made, or 0 */
};
extern struct fun *here;               /* the function that is checked, NULL never: the program is one too */
extern struct class *inside;           /* the class whose names can be used without a prefix */
void names_start(void);
struct sym *declare(int kind, struct name *name, int at);
struct sym *find(struct name *name);   /* a variable, function or class, or NULL */
struct sym *scope_mark(void);
void scope_end(struct sym *mark);      /* forgets the variables declared since */
struct left *scope_leave(void);        /* hides all variables of functions, for a look at another function ... */
void scope_return(struct left *kept);  /* ... and has them back */
void forget_now(void);                 /* variables that can change have no special knowledge any more */
void forget_changed(void);             /* after a statement that may set reactions off */
void forget_globals(void);             /* the same for those of the program: a function was called that may change them */
struct name *near_name(struct name *name);                 /* for "did you mean" */
struct name *near_known(struct name *name, int (*nearly)(struct name *a, struct name *b));
/* What is known of variables on the ways through if and match: every way begins with the same and may end differently. */
struct know *know_start(void);
void know_end(struct know *k, int leaves);                 /* the end of one way; leaves: nothing goes on from there */
void know_join(struct know *k);
void know_begin(struct know *k);                           /* the ways from here on begin with what is known now */
void know_set(struct know *k, struct sym *s);              /* the same for one variable */

/* --- functions --- */
enum { F_PROGRAM, F_FUN, F_METHOD, F_PROP, F_NEW, F_VALUE, F_EACH, F_ON };
struct capture {
    struct capture *next;
    struct sym *outer;
    struct sym *inner;
};
struct fun {
    struct fun *next;                  /* in the order in which they are written */
    struct fun *same;                  /* the next one made from the same function */
    int  kind;
    struct sym *sym;
    struct class *class;
    struct node *tree;                 /* N_FUN or N_FN: a = parameters, b = body, c = type of the result */
    struct types *args;
    struct type *result;               /* NULL: no return was seen yet */
    struct sym *self;
    int  number;
    int  state;                        /* 0 new, 1 being checked, 2 checked */
    int  open;                         /* types were not written: the tree has to be checked again before it is used */
    int  asked;                        /* somebody calls it, so it has to be written; 2: it is */
    int  tried;                        /* it has a try: its variables must not live in registers */
    int  series;                       /* it has a yield */
    int  loops;                        /* open while it is checked */
    int  temps;
    struct fun *outer;                 /* the function around a function value */
    struct capture *captures;
    int  called_at;
    int  wrapped;                      /* as a value: number of the function that drops the block, or 0 */
    struct use *uses;                  /* the variables, fields and functions that it uses */
    struct laters *laters;             /* a watch: variables that may have no value yet when it runs */
    int  seen;
    int  recursive;                    /* it can come back to itself */
};
struct use {
    struct use *next;
    int  system;                       /* a value of the system, see add_system() */
    struct sym *sym;                   /* a variable, or */
    struct fun *fun;
    int  at;
};
extern struct fun *funs;
struct fun *fun_new(int kind, struct sym *sym, struct node *tree);
struct fun *instance(struct sym *sym, struct types *args, int at);         /* checked, so that its result is known */
void check_fun(struct fun *f);
void check_program(struct node *statements);
void check_alone(struct fun *f);       /* while another one is being checked */
void check_block(struct node *statements);
int  always_leaves(struct node *statements);
int  contains(struct node *statements, int kind);          /* N_RETURN with a value, or N_YIELD; not in function values */
void declare_loop(struct node *n, struct type *t);         /* the names behind for, for a loop over a t */
extern int block_depth;                /* of the block that is checked */
int  at_program_level(void);           /* outside of all blocks */
extern struct sym *globals;            /* functions, classes and variables of the program, linked by below */
struct sym *declare_variable(struct name *name, struct type *type, int constant, int at);
struct sym *new_variable(struct node *n, struct name *name, struct type *t, int constant);
struct type *variable_type(struct node **p, struct name *name);
void note_use(struct sym *sym, struct fun *fun, int at, int system);

/* --- check.c, call.c --- */
struct type *check(struct node **p, struct type *want);    /* want: what would be welcome, or NULL */
struct type *check_plain(struct node **p);                 /* a value is needed, and not nothing */
struct type *check_source(struct node **p);                /* behind `in`: only here a series is welcome */
void convert(struct node **p, struct type *to, const char *what);          /* or an error: "what needs a ..., found a ..." */
void check_as(struct node **p, struct type *to, const char *what);         /* both together */
struct type *check_call(struct node **p, struct type *want);
struct type *check_member(struct node **p);
struct type *check_binary(struct node **p, struct type *want);
struct type *check_match(struct node *n, struct type *want, int as_value);
struct type *check_each(struct node *n, struct type *want);
void check_condition(struct node **p, const char *what);
void learn(struct node *condition, int holds);             /* what is known when a condition is yes, or when it is not */
struct type *item_type(struct type *t);                    /* what for x in t gives, or NULL */
int  is_whole(struct type *t);         /* trit, tryte, int */
int  is_number(struct type *t);
int  comparable(struct type *t);       /* with < */
struct type *common(struct type *a, struct type *b);       /* the type that both fit into, or NULL */

/* What a N_CALL turned out to be, in op. d: its arguments, one N_ARG for each, with the value in a. c: the object. */
enum { CALL_NONE, CALL_FUN, CALL_NEW, CALL_METHOD, CALL_DIRECT, CALL_VALUE, CALL_BUILTIN, CALL_FOREIGN };

/* What is built in: functions, and methods of texts, lists and maps. */
enum { B_NONE, B_MIN, B_MAX, B_AGREE, B_ABS, B_SIGN, B_INT, B_REAL, B_TEXT, B_DECIMAL, B_TRYTE, B_TRIT, B_TRUTH, B_SUM, B_COUNT,
       B_LEAST, B_MOST, B_FIRST, B_ANY, B_ALL, B_TRITS, B_CYCLES, B_RANDOM, B_CHAR, B_LIST, B_ARGS, B_CLEAR, B_CURSOR, B_COLOUR,
       B_PORT, B_SLEEP, B_TIME, B_SQRT, B_SIN, B_COS, B_TAN, B_ATAN, B_EXP, B_LOG, B_FLOOR, B_CEIL, B_ROUND, B_BEEP, B_READ, B_SAVE, B_APPEND, B_DELETE, B_SEND, B_GUI, B_GUI_ADD, B_GUI_ASK, B_COLLECT, B_SET,
       B_COUNTER, B_PULSES, B_HALT, B_BYTES, B_SEND_SERIAL, B_PICTURE, B_PICTURE_ASK, B_ATAN2, B_BIG, B_RUN, B_CBRT, B_LOG2, B_LOG3, B_HELD, B_BUFFER, B_POINTER,
       M_LENGTH = 100, M_UPPER, M_LOWER, M_TRIM, M_SPLIT, M_REPLACE, M_REPEAT, M_STARTS, M_ENDS, M_FIND, M_CODE, M_TO_INT,
       M_TO_REAL, M_ADD, M_INSERT, M_REMOVE, M_POP, M_CLEAR, M_COPY, M_FILL, M_SORT, M_REVERSE, M_JOIN, M_FIRST, M_LAST,
       M_KEYS, M_VALUES, M_GET, M_PAUSE, M_RESUME, M_INT_AT, M_REAL_AT, M_PAD, M_PAD_LEFT,
       M_INDEX, M_SHUFFLE, M_SORT_BY, M_NUMBERED, M_ITEMS, M_FROM_CSV, M_TO_CSV, M_CHECK, M_BIG_AT, M_TO_SET, M_TO_LIST, M_LIKE, M_TO_TEXT, M_SPAN, M_SET_TEXT };
int  builtin(struct name *name);
int  arrange(struct node *n, struct node *params, const char *what);       /* the arguments in the order of the parameters: n->d */
void check_args(struct node *n, struct types *types, struct node *params);

/* --- class.c --- */
enum { C_CLASS, C_ROLE, C_PACKED, C_ROW, C_CHOICE, C_CASE, C_WINDOW, C_GENERIC, C_STRUCT };
struct class {
    struct class *next;
    int  kind;
    struct name *name;
    struct sym *sym;
    struct node *tree;                 /* a = members, b = name of the parent, c = names of the roles, e = names of types */
    struct class *parent;
    struct classes *roles;
    struct sym *members;
    struct sym *last;
    struct sym *maker;                 /* new, or NULL */
    struct type *type;
    int  state;                        /* 0 new, 1 the parent is looked for, 2 members known */
    int  number;                       /* of a role */
    int  numbered;
    int  slots;                        /* methods that children replace, with those of the parents */
    struct fun *init;                  /* gives the fields their first values */
    struct classes *children;
    int  trits;                        /* C_PACKED */
    int  used;
    struct class *pattern;             /* C_GENERIC, from which this one was made */
    struct types *of;                  /* with these types */
    int  made_at;                      /* because of this line */
};
struct classes {
    struct class *class;
    struct classes *next;
};
extern struct class *classes;
struct classes *with_class(struct classes *list, struct class *c);
struct class *class_new(int kind, struct name *name, struct node *tree);
void add_case(struct class *choice, struct class *one);
int  is_plain(struct class *c);         /* only fields: compared and printed by what is in it */
void prepare_class(struct class *c);   /* parent, roles, members and their types */
struct sym *member(struct class *c, struct name *name);    /* also of the parents */
struct sym *own_member(struct class *c, struct name *name);
int  is_child(struct class *c, struct class *of);          /* or itself; also: has this role */
struct sym *maker_of(struct class *c); /* the new that counts: its own or that of a parent */
void check_classes(void);
void note_class(struct class *c);
struct type *field_type(struct sym *s);
struct type *prop_type(struct sym *s, int at);
struct fun *method_fun(struct sym *s, int at);             /* a method with the types that it says itself */

/* --- generic.c --- */
struct type *with_types(struct class *pattern, struct types *types, int at);
struct type *type_with_types(struct node *n, struct node *given);          /* Stack of int */
struct class *class_of_call(struct node *n, struct class *pattern, struct type *want);      /* Stack(...) */

/* --- pointer.c --- */
struct type *check_address(struct node *n);                /* @x, @a[3], @b.balance */
struct type *check_pointer_part(struct node *n, struct type *t);           /* p.value, p.count, p.address */
struct type *check_pointer_step(struct node *n, struct type *a, struct type *b);            /* p + 1, p - q */
const char *why_nothing(struct node *n);                   /* behind "it may be nothing": because of a pointer, or NULL */
int  can_learn(struct sym *s);         /* what a condition tells of it stays true */
void put_address(struct node *n);
void put_pointer_part(struct node *n);
void put_pointer_step(struct node *n);
void join_pointed(void);               /* watches: what a pointer to T shows to, and all to which one can show, count as one thing */
int  tells_places(int write);          /* a watch asks who reads or writes a variable or field to which a pointer shows */
int  told_by(struct type *pointer, int write);             /* and one of this type; then the statement has to run reactions */
void put_told_table(void);
void put_text_value(struct name *name);                    /* event.c: a text of Tercet */
void put_hoisted(const char *name, struct node **values, int count, int at);                /* value.c: name(values, at) */

/* --- foreign.c --- */
void use_foreign(const char *name, int at);
struct type *call_foreign(struct node *n, struct sym *s, struct type *(*wrong)(struct node *n));
void put_foreign(struct node *n, struct node **values, int *temps, int count);
struct sites *sites_of_foreign(struct node *n);
int  is_foreign_file(const char *path);
void put_foreign_files(int handle);    /* the first lines of the C text name them for TCT.EXE */
int  with_foreign(void);
struct shape;
struct class *shape_class(struct shape *s);
struct sym *foreign_class(struct name *name);              /* a struct of C with this name, or NULL */
int  struct_is_known(struct class *c, int at);             /* its fields are there from now on; 0 after a message */
struct node *struct_params(struct class *c, struct types **types);
void put_struct_field(struct node *n);
void put_struct_store(struct node *target, struct node *value);
void put_new_struct(struct node *n);
void put_struct_place(struct node *n);
void put_struct_parts(struct class *c);
int  can_point_to(struct sym *field);
void check_announced(void);            /* functions of the program that a file in C announces */
void put_announced(void);

/* --- watch.c --- */
/* on read(x), on created(o) as Type ...: which of them, a trit + for each. The tree has it in `type`, see KINDS. */
enum { KIND_READ = 1, KIND_WRITE = 3, KIND_CREATED = 9, KIND_ERASED = 27, KIND_REF = 81, KIND_ADDED = 243, KIND_REMOVED = 729,
       KIND_ONCE = 2187, KIND_MAYBE = 6561, KIND_POLLED = 19683, KIND_UNBOX = 59049, KIND_SCOPE = 177147 };
#define KINDS(n) (*(int *)&(n)->type)
#define HAS(kinds, one) (((kinds) & (one)) == (one))
#define K_WATCH_BOX (-1)                                   /* op of a N_NAME: its block, not what is in it */
enum { W_REGION = -3, W_ACCESS, W_STATE };                           /* op of those that watch a variable or value and not a type */
enum { W_CHANGE, W_WHEN, W_ONCE, W_EVERY, W_AFTER, W_AT, W_TICKS, W_EXIT = 10, W_KEY, W_INPUT, W_OUTPUT, W_IDLE, W_BREAK };     /* op of N_ON */
enum { FN_REACTION = 1, FN_TEST, FN_LIVE, FN_TIME };                /* high of a N_FN */
struct site {
    struct site *next;
    struct node *node;                 /* N_ON: a = the function that gives the value, b c d = reactions for yes, maybe, no */
    struct fun *outer;
    struct fun *test;
    struct type *type;
    struct class *class;               /* a watch of an object */
    int  number;
    int  time;
    int  poll;                         /* see add_system() */
    int  wakes;
    int  dead;                         /* it names something that does not exist */
    int  risky;                        /* its value is at a place that may not be there */
    int  kinds;                        /* KIND_ of the watch, and what the check has found out */
    struct sym *target;                /* W_ACCESS: the variable or field */
};
struct sites {
    struct sites *next;
    struct site *site;
};
struct laters {
    struct laters *next;
    struct sym *sym;
};
extern struct site *all_sites;
extern int clock_now;
void check_watch(struct node *n);
void check_erase(struct node *n);
int  in_watch(int which);              /* 1 when `here` is a function of this kind, or a part of one */
struct type *early_type(struct sym *s, int at);            /* of a variable of the program that is declared further down */
struct type *no_such_name(struct node *n);                 /* a watch names something unknown: a warning */
int  takes_region(void);
void note_risky(void);                 /* the value that is checked stands at a place in a list or map */
int  is_live(struct sym *s);
void plan_watches(void);               /* everything is checked: who depends on what? */
struct sites *sites_of_type(struct type *t);               /* the watches that depend on the content of such a list or map */
struct sites *sites_of_target(struct node *target);
void put_touches(struct sites *l);
struct sites *with_sites(struct sites *list, struct sites *more);
struct sites **place_of_sites(struct type *t);
struct sites *sites_of_pointers(void);  /* those that depend on something behind a pointer */
void check_kind_watch(struct node *n, struct site *s, struct site *kept);
struct sym *origin(struct sym *s);     /* the variable that a function value has taken along */
extern int regions_used;               /* on write(p[0..9]): the bus watcher */
extern int kinds_used;                 /* there is a watch of W_ACCESS or W_STATE */
void put_there(struct sym *s);         /* does it have a value already? */
void put_watch(struct node *n, int scope);
void put_erase(struct node *n);
void put_sites(void);
void put_first_lines(struct fun *f);
void put_watched_class(struct class *c, const char *object, int in_expression);    /* starts the watches of a new object */
void note_watches(struct class *c, int at);                /* an object of this class is made here */
void plan_again(struct fun *f);
struct name *watches_field(struct class *c);

void check_wait(struct node *n);
void put_wait(struct node *n, int chain);

/* --- debug.c --- */
extern int debugging;                  /* TERCET /D */
void debug_local(struct sym *s, int from);                 /* the function has this variable, known behind this line */
int  debug_mark(void);
void debug_close(int mark);
void debug_enter(struct fun *f);
void debug_leave(void);
int  debug_active(void);
void debug_statement(struct node *n);
void debug_frame(struct fun *f);
void debug_class(struct class *c);
void debug_tables(void);

/* --- event.c --- */
enum { E_DATA = 1, E_ERROR, E_INPUT, E_ACCESS, E_STATE, E_ITEM, E_REGION };
extern int data_used;
extern int exit_used;                  /* on exit */
extern int input_used;                 /* on key, on input, on interrupt(break) */
extern int output_used;
extern int at_used;                    /* at "12:30" */
extern int serial_used;                /* on input(x) from serial */
struct node *control_event(struct node *n, struct node *place, struct node **event);     /* on place.clicked: its N_ARG */
struct node *devices(int output);      /* reads keyboard, pin[3] ... : N_ARG with a letter in op and what stands in brackets in a */
void check_event_watch(struct node *n, struct site *s, struct site *kept);
void put_devices(struct site *s);
int window_event(const char *name);
struct type *event_of(int kind, struct type *value);
struct type *check_event_part(struct node *n, struct type *t);             /* o.value */
void put_event_part(struct node *n);
int  related(struct class *a, struct class *b);            /* an object can be of both */
int  takes_all(struct type *t);        /* every value of this type can be watched, not only named variables */
struct type *check_data(struct node *n, struct site *s);
int  is_data(struct site *s);          /* on data(...) */
void plan_data(void);
int  data_before(struct node *target, struct node *value, int inside_too, const char *after);
int  data_call_before(struct node *call, const char *after);
void data_after(void);
int  tells_new(struct class *c);
void put_new_object(struct class *c, const char *object, const char *before, const char *after);
void put_names(struct site *s);
int  put_reads(struct node *n);        /* n is a variable or field that is read here: who wants to know? 1: a bracket is open */
int  who_tells(struct node *target, int write);
struct node *base_of(struct node *n);  /* rows in rows[2][1] */
extern struct node *base_before;
void keep_quiet(struct node *target);  /* the place where an assignment writes is not read by that */

/* --- system.c --- */
extern int system_used;
struct type *check_system(struct node *n);                 /* NULL when it is no value of the system */
int  is_screen(struct node *n);          /* the word screen, and nothing of the program */
int  system_target(struct node *n);
void add_system(struct site *s, int number);
void put_system(struct node *n);
void put_system_store(struct node *n, struct node *value);

/* --- write.c --- */
struct buffer { char *at; int length; int room; };
extern struct buffer *to;              /* where out() writes */
extern struct buffer heads;            /* what has to be said first: shapes of objects, functions */
extern struct buffer data;             /* texts and tables */
/* %s %d as usual; %v the value of a node, %y a condition that holds when it is yes, %x one that holds when it is no,
   %t the description of a type, %n the C name of a variable, %a a variable as it is read, %f the C name of a function,
   %r a function of the library, which is declared when it is used for the first time */
void out(const char *format, ...);
void put_line(const char *format, ...);    /* a whole line, with the blanks in front */
extern int margin;
void write_program(struct node *statements, const char *path);
int  temporary(void);                  /* a new variable for a value in between -> its number */
void local(struct sym *s);             /* this variable has to be declared in the function that is written */
int  data_number(void);                /* for the name of something in data */
void want_class(struct class *c);
void want_data(const char *name);      /* declares a table of the library once */
void put_end_of_program(void);
void begin_line(void);
void put_buffer(struct buffer *b);
void put_class_function(struct class *c, void (*body)(struct fun *f));
void put_quoted(const char *text, int length);
void put_arg(struct node *n, int temp);

/* --- value.c --- */
extern struct node *quiet_call;
struct sites *sites_of_call(struct node *n);
int  changes_list(struct node *call);  /* add, remove ... */
struct node *last_argument(struct node *call);
void put_value(struct node *n);
void put_yes(struct node *n);
void put_no(struct node *n);
void put_variable(struct sym *s);      /* as it is read: a shared one stands in a box */
void put_binary(struct node *n);
void put_show(struct node *n);         /* adds it to the text that is being made */
void put_store(struct node *target, struct node *value);
void put_test(struct node *pattern, struct type *t, int subject);  /* does temporary `subject` fit? */
void put_arm(struct node *arm, struct type *t, int subject);       /* all patterns of an arm, its names, and `where` */
int  is_boxed(struct type *t);         /* T? where T fills the whole word */
int  nothing_of(struct type *t);       /* the word that means nothing in a T? */
int  is_static(struct node *n);        /* a constant that can stand in a table */
int  mask_of(int trits);
char *hex(int n);
int  scans(struct type *t);            /* what the library wants to know of the items: can they be addresses? */

/* --- work.c --- */
void touch_site(struct site *s);       /* the same, if this one has a watch at the moment */
extern int line_now;                   /* of the statement that is written */
void touch(void);                      /* reactions may have to run behind the present statement */
void put_block(struct node *statements);
void put_sources(struct node *n);      /* the loops of `for` and of [x for ...] */
void put_loop(struct node *n, void (*inside)(struct node *n));
void series_begins(void);              /* a function with yield is written: */
void series_ends(void);                /* its table of the ways back into it */
int  series_try(int which);            /* the numbers of its `try`, from 0; 0 behind the last one */

/* --- shape.c --- */
void put_type(struct type *t);         /* the C name of its description */
void put_class_name(struct class *c);
void put_class(struct class *c);
void number_methods(void);
int  in_table(struct sym *method);     /* its place in the table of the class, or 0: nobody replaces it */
int  place_in_role(struct sym *method);

#endif
