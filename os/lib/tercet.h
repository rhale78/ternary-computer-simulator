/* tercet.h - the library behind Tercet programs (docs/toolchain/tercet.md, "How it works inside").

   TCT.EXE translates a program into Tern C that calls these functions. Every value of Tercet is one word:

       trit truth tryte int     the number itself
       real                     the word of a float
       text                     address of a struct t_text
       decimal, int?            address of a small block with the number
       list, map, pair, object  address of the struct
       nothing                  0 where the value is an address, T_NOTHING_WORD for trit?, truth?, tryte?, real? and packed?

   So the library takes and returns int everywhere. The line that a function wants last is for its message. */
#ifndef TERCET_H
#define TERCET_H

#include <setjmp.h>

#define T_NOTHING_WORD 4782969         /* 3^14: no trit or tryte, and no float is written this way */

/* No block is larger than this. Everything that works out a size compares with it first, so no size can wrap around. */
#define T_MOST       1000000
#define T_MOST_ITEMS (T_MOST / 2)
#define T_MOST_TEXT  (T_MOST - 3)

struct t_text {
    int  length;
    char at[1];                        /* length characters and a 0 */
};

struct t_list {
    int  count;
    int  room;
    int *at;                           /* the items, a block of its own */
    int  scan;                         /* they can be addresses: the collector has to look at them */
};

/* Entries in the order in which they came; index has 3^n places and tells where the entry of a key is. */
struct t_entry {
    int key;
    int value;
    int hash;
    int used;                          /* 0: taken away */
};

struct t_map {
    int count;
    int used;                          /* entries that were ever written */
    int room;
    struct t_entry *at;
    int *index;                        /* number of an entry + 1, 0: free. NULL while there is no entry */
    int mask;                          /* n trits 1, for @ */
    int texts;                         /* the keys are texts */
    int scan;                          /* the values can be addresses */
};

/* What the library has to know of a type to print and to compare its values. */
struct t_type {
    int (*show)(int value, struct t_type *type);
    int (*compare)(int a, int b, struct t_type *type);      /* -1, 0, 1 */
    struct t_type *a;                  /* of the items or keys; a pair has a list of types here, with 0 behind the last */
    struct t_type *b;                  /* of the values; NULL for a set, which is a map without them */
};

/* What an object knows of its class; the methods that a child may replace stand behind it. */
struct t_class {
    char *name;
    struct t_class *parent;
    int  *roles;                       /* number of a role, address of its methods, ..., 0 */
    int (*show)(int self);             /* -> text, or NULL */
    int (*compare)(int self, int other);                    /* or NULL */
    int  size;                         /* of an object */
    struct t_type **fields;            /* cases of a choice and lines of a table are compared and printed by them; or NULL */
};

/* --- the heap (tercet_heap.c) --- */
int  t_new(int size, int scan, int line);  /* a block that the collector gives back. scan 0: there are no addresses in it, 2: at any tryte;
                                          line: for the message when there is no memory left, 0 when it is not known */
int  t_words(int count, int line);     /* the size of so many items of a list, or the message that there cannot be so many */
int  t_collect(void);                  /* now -> trytes in use */
int  t_box(int value);                 /* one word of its own */
void t_root(int *word);                /* another variable that the collector has to look at */
int  t_heap_used(void);

/* --- start, end and mistakes (tercet.c) --- */
struct t_try {
    struct t_try *before;
    int     written;                   /* so much stood in the buffer of t_put */
    int     busy;                      /* no other reaction could run */
    int     depth;                     /* so many reactions were running, one in the other */
    int     now;                       /* the innermost of them */
    int     kind;                      /* 0 catch, 1 always: it goes on afterwards, 2 on error */
    int     serial;
    jmp_buf back;
};
int  t_start(int *bottom, int **globals, char **files);
int  t_try(int block);                 /* a struct t_try: from here on failures go there -> block + where its jmp_buf is */
int  t_home(int *serial);              /* the block with `on error` in which we are, or 0 */
int  t_try_always(int block);
int  t_done(void);                     /* the innermost one is over */
int  t_stop_failed(void);
int  t_error(void);                    /* the message, as a text */
int  t_again(void);                    /* the failure goes on to the next one */
int  t_fail(int message, int line);
int  t_failc(const char *message, int line);
int  t_failn(const char *format, int a, int b, int line);   /* with %d for a and b */
int  t_assert(int line, const char *what);
int  t_object(int size, int *class, int line);
int  t_is(int object, int *class);     /* 1 or 0; also for children */
int  t_role(int object, int role);     /* the methods of a role */
int  t_has_role(int object, int role);

/* What went wrong, for whoever catches it. The library says it just before the message. */
enum { T_OWN, T_NUMBER, T_PLACE, T_MEMORY, T_FILE, T_NOTHING, T_NETWORK, T_UNFIT, T_DAMAGED, T_SERIAL };
extern int t_kind;
extern int t_error_code;                     /* the number that the system gave for it, or 0 */

/* --- watches (tercet_watch.c) --- */
/* One for each on, when and once in the program: a table that the compiler makes. An assignment sets changed. */
struct t_site {
    int  changed;                      /* something that it depends on: the line that did it, or -1 */
    int  first;                        /* its watches, the oldest first: struct t_watch, see there */
    int  last;
    int  round;                        /* the last one in which a reaction of it ran */
    int  kind;                         /* T_CHANGE ... */
    int  line;
    struct t_type *type;               /* of the value */
    int  nothing;                      /* the word that stands for "nothing" */
    int  boxed;                        /* the value before goes to the reaction in a box */
    int  risky;                        /* a place that may not be there is no mistake */
    int  poll;                         /* it depends on something that we have to look at so often, in ms */
    int  wakes;                        /* and on something that a helper thread notices: T_PINS */
    int  due;                          /* the next look */
    char *text;                        /* on change(x) */
    int  *data;                        /* on data(o): class or 0, role or 0, 1 when named, 1 when equal ones are the same,
                                          1 when the values are objects of the collector, names and addresses of variables, 0 */
    int  open;                         /* interruptible: other reactions may run while one of this site does */
    int  runs;                         /* the depth in which one does, or 0. No second one begins until it is over */
    int  kinds;                        /* on read(x) and the others: a trit + for each T_READ ..., see tercet_kind.c */
};
enum { T_CHANGE, T_WHEN, T_ONCE, T_EVERY, T_AFTER, T_AT, T_TICKS, T_DATA, T_DATA_WHEN, T_DATA_ONCE, T_EXIT, T_KEY, T_INPUT, T_OUTPUT,
       T_IDLE, T_BREAK };
/* on read(x), and on created(x): they are asked for before the others */
#define T_ACCESS (-1)
#define T_STATE  (-2)
#define T_REGION (-3)
enum { T_READ, T_WRITE, T_CREATED, T_ERASED, T_REF, T_ADDED, T_REMOVED, T_SINGLE, T_MAYBE_THERE, T_POLLED, T_UNBOX, T_SCOPE };
#define T_HAS(site, kind) __trit((site)->kinds, kind)
#define T_PINS  1
#define T_CLOCK 3
#define T_COUNTERS 9

/* One of them, a block of the collector. */
struct t_watch {
    int  next;                         /* the next one of the same site, negative */
    int  before;
    struct t_site *site;
    struct t_watch *below;             /* the one before it in the same block */
    int  alive;
    int  paused;
    int  last;                         /* the value when it was looked at; T_EVERY and so on: when it is due */
    int  there;                        /* it had one: not a place that did not exist. T_EVERY: the period */
    int  test;                         /* function values */
    int  yes;                          /* the reaction; of `when` the part for yes */
    int  no;
    int  maybe;
    int  home;                         /* the `on error` of the block where it stands: a struct t_try, */
    int  serial;                       /* if it is still the one with this number */
};

/* What happened, a block of the collector. It is the value that the reaction gets. */
struct t_event {
    struct t_event *next;
    struct t_site *site;
    int  value;
    int  how;                          /* texts, or 0: */
    int  name;
    int  member;
    int  old;
    int  new;
    struct t_type *type;               /* of these two */
    int  what;                         /* 0 set, 1 changed, 2 its content changed, 3 made; 4 no object, but input;
                                          T_ACCESS and T_STATE: 5, or 6 when old is not known; then member is what x belongs to */
    int  watch;                        /* only for this one, or 0 */
    int  line;                         /* that did it, or 0 */
};
/* The objects for which a `when data` is yes, only when all values of the type are blocks of the collector: data[4]. The address
   is negative, because nobody has to hold them for that. A number or text is no such address; there it is the variable. */
struct t_yes {
    int next;                              /* watch->last begins the list */
    int object;                            /* or the address of the variable, positive */
};
extern int (*__t_events)(struct t_site *site, int round);         /* runs what waits for this one -> how many reactions */
extern int *__t_sites;                 /* all, in the order of the source, 0 behind the last */
struct t_event *__t_event_new(int site);
int  __t_event_put(struct t_event *e);
int  __t_line_of(int changed);         /* for event.line */
extern int __t_quiet;                  /* a condition is worked out: nothing that is read now counts */
int  __t_own(struct t_site *site);     /* what happens now is done by a reaction of this site itself, or by a watch that looks */
int  __t_value(struct t_watch *w, int *there);              /* the value that it watches */
extern int (*__t_region)(struct t_watch *w, int line, int round);          /* tercet_region.c: round 0 at the beginning, -1 before the collector sweeps */
extern int (*__t_moved)(void);         /* the items of a list have got another place */
extern int (*__t_state)(struct t_watch *w, int line, int round);           /* tercet_kind.c -> how many reactions ran */
extern int (*__t_state_begin)(struct t_watch *w);
extern int (*__t_scope)(struct t_watch *chain);
extern int (*__t_ending)(void);
extern int (*__t_lost)(void);
int  __t_revive(int block);            /* before the sweep: this one stays, with all that it holds */
int  __t_tell_kind(struct t_watch *w, struct t_event *e, int round);
extern int (*__t_output)(int device, int argument, const char *from, int length);     /* the program has written something */
extern int (*__t_line)(void);          /* reads a line when the keys go to watches, too */
extern int __t_break;                  /* Ctrl+C: 1 it came, 2 its reaction waits or runs */
extern int __t_more;                   /* keys that t_point() has not told yet */
extern int __t_windows;                /* so many are open */
extern int (*__t_gui_look)(void);
extern int (*__t_gui_rest)(void);
extern int (*__t_gui_wake)(void);
extern int (*__t_gui_end)(void);
int  __t_key_name(int key);
int  t_gui_end(void);
int  t_gui(int what, int window, int id, int a, int b, int c, int d, int e, int text, int more, int line);
int  t_gui_add(int window, int id, int object, int happened, int line);
int  t_gui_ask(int what, int text, int more, int line);
extern int (*__t_input_look)(int pins_changed);
enum { AT_BEGIN, AT_LOOK, AT_PLAN, AT_PLANNED };
#define AT_SLEEPS (-1)
extern int (*__t_at)(struct t_watch *w, int what, int argument);
int  t_at_on(void);
extern int (*__t_input_begin)(struct t_watch *w);
extern int (*__t_line_begin)(int line);         /* the serial port, only in programs that listen to it */
extern int (*__t_line_look)(void);
int  __t_a_line(int device, const char *name, const char *from, int length);     /* sets off the watches on this device */
void __t_tell(void);                   /* for helper threads: something is there for t_point() */
int  __t_wait_for(int *over);          /* reactions go on until this is not 0 */
void __t_thread(int (*function)(void *), int *runs);
int  t_pin(int pin, int line);
int  t_counter(int n, int line);
int  t_start_counter(int n, int period, int high, int line);
int  t_count_pulses(int n, int period, int line);
int  t_stop_counter(int n, int line);
int  __t_run(int watch, int function, int argument, int round);
int  __t_look(int function, int argument);                  /* a condition; 0 when something in it is not there */

/* --- the system (tercet_sys.c) --- only in programs that watch something of it */
extern int t_flag;                     /* a helper thread has something for t_point() */
extern int __t_levels;                /* of the pins, while __t_replay */
extern int __t_replay;                /* reactions to a change at a pin run: to them the pins are as they were then */
int  __t_held(void);                  /* no reaction may run now */
extern int t_late;                     /* t_point() came when no reaction could run */
extern int __t_looking;                /* the value of a watch is worked out */
extern void (*__t_begin)(struct t_watch *w);
extern void (*__t_begun)(void);
extern int  (*__t_timed)(struct t_watch *w);
extern int  (*__t_rest)(int milliseconds);
extern int  (*__t_call)(int (*function)(int), int argument);
int  t_holds(int watch);               /* a condition, now */
int  t_watch_start(int watch, int chain, int test, int yes, int no, int maybe);

extern int t_now;                      /* the watch whose reaction runs */
extern int (*__t_exit)(int kind);      /* runs what `on exit` says */
extern int __t_picture;                /* graphics: the mouse counts in pixels */
extern int t_busy;                     /* a reaction is running, and no other one may */
extern int t_depth;                    /* so many are running, one in the other: only an interruptible one lets others in */
extern void (*__t_unwind)(int depth);  /* a failure has ended those that were deeper */
extern int (*__t_before_sweep)(void);  /* the collector is about to take back what is not marked */
int  t_failed_kind(void);
int  t_show_list(int list, struct t_type *type);
int  t_show_map(int map, struct t_type *type);
int  t_show_tuple(int tuple, struct t_type *type);
int  t_show_maybe(int value, struct t_type *type);
int  t_copy(int list);
int  t_map_copy(int map);
int  t_map_next(int map, int i);        /* the next entry behind i, 0 at the end */
int  t_map_key(int map, int i);
int  t_map_value(int map, int i);
int  t_has(int key, int map);
int  t_tuple_words(int scan, int count, const int *from);
int  t_react(void);                    /* after a statement that changed something */
int  t_erase(int watch);

/* --- text (tercet_text.c) --- */
int  t_text(const char *from, int length);
int  t_textz(const char *from);
int  t_put(int text);                  /* what follows is collected in a buffer: */
int  t_putc(int character);
int  t_puts(const char *s, int length);
int  t_open(int line);                 /* where it is now; the line is for messages until t_close */
int  t_close(int mark);                /* takes everything from there on -> text */
int  t_say(int mark);                  /* prints it, with a new line */
int  t_write(int mark);                /* without */
int  t_say_text(int text);
int  t_pad(int mark, int width, int right);
int  t_ask(int prompt);
int  t_join(int a, int b, int line);
int  t_letter(int text, int place, int line);
int  t_part(int text, int from, int to, int line);
int  t_compare_text(int a, int b, struct t_type *unused);
int  t_find(int text, int what);       /* place or -1 */
int  t_trim(int text);
int  t_held(int key, int line);
void t_beep(int hertz, int ms, int side, int steps, int line);
int  t_like(int text, int pattern);        /* strlike(): 1 or -1 */
int  t_same_text(int a, int b);

/* --- numbers (tercet_num.c, tercet_real.c) --- */
int  t_put_int(int value);
int  t_put_truth(int value);
int  t_put_quoted(int text);
int  t_int_of(int text, int line);
/* whole numbers of any size (tercet_big.c) */
int  t_big_from(int value);
int  t_big_sign(int a);
int  t_big_neg(int a);
int  t_big_add(int a, int b, int line);
int  t_big_sub(int a, int b, int line);
int  t_big_mul(int a, int b, int line);
int  t_big_div(int a, int b, int line);
int  t_big_mod(int a, int b, int line);
int  t_big_power(int base, int exponent, int line);
int  t_compare_big(int a, int b, struct t_type *unused);
int  t_int_of_big(int a, int line);
int  t_put_big(int value);

/* --- files (tercet_file.c, tercet_sys.c) --- */
int  t_save(int name, int text, int line);
int  t_append(int name, int text, int line);
int  t_file_text(int name);             /* 0 when there is none */

/* --- pointers (tercet_pointer.c) --- */
int  t_shows(int base, int count, int step);
int  t_follow(int pointer, int i, int line);
int  t_shows_count(int pointer);
int  t_shows_address(int pointer);
int  t_put_at(int pointer, int i, int value, int line);
int  __t_shown(int pointer, int i, int line);               /* the address of this place, or the mistake */
int  __t_step(int pointer);                                 /* trytes from one place to the next */
int  t_shows_base(int pointer);
int  __t_shows_object(int pointer, int *offset);

/* --- functions in C (tercet_c.c) --- */
extern int (*__t_c_roots)(int stack);
extern int (*__t_c_did)(int tells);    /* tercet_told.c: what has C changed up to now? 0: nobody wants to know */
extern int (*__t_c_back)(int seen);    /* and a function of Tercet that it has called is over: what __t_c_did gave before it */
extern int (*__t_c_gives)(int pointer);                     /* C gets this pointer */
void __t_scan_around(int from, int to);
int  __t_stack_bottom(void);
struct t_stub {                        /* a function value that C calls: see tercet_call.asm */
    int function;                      /* the function value */
    int adapter;                       /* int adapter(int function, ...): translates the arguments and the result */
    int count;                         /* of the arguments */
};
#define T_STUBS 81

/* --- the rest is called by programs only: see the files --- */
int  t_show_any(int value, struct t_type *type);
int  t_compare_word(int a, int b, struct t_type *unused);
int  t_list_new(int count, int scan, int line);  /* with room for count items, and count is set */
int  t_add(int list, int value, int line);
int  t_step(int by, int line);
int  t_search(int list, int value, struct t_type *type);
int  t_put_quoted(int text);
int  t_put_real(int value);
int  t_put_places(int value, int places);
int  t_map_clear(int map);
int  t_compare_maybe_word(int a, int b, struct t_type *type);

#endif
