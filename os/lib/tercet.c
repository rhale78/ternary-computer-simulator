/* tercet.c - start and end of a Tercet program, failures, objects and their classes. */
#include <tercet.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>

void __t_heap_start(int *bottom, int **globals);
int  __t_written(int length);              /* how much stands in the buffer of t_put; sets it, unless length is -1 */

static char **file_names;
static int *bottom;                        /* above the frame of main: argc and argv stand right below */
static struct t_try *tries;
static int message;                        /* of the last failure */
static int failed_at;
static int failed_kind;
int t_kind;                                /* of the next failure */
int t_error_code;
int t_busy;
int __t_picture;
int t_depth;
void (*__t_unwind)(int depth);
int t_now;
int (*__t_exit)(int kind);
static int serials;
static int spare_event;                    /* for t_error_event(): there may be no memory when it is needed */
static int failed_code;
static int going_home;                     /* a mistake in a reaction looks for this block, past those that only happen to run */
int (*__t_rest)(int milliseconds);         /* waits while reactions go on, see tercet_sys.c */
int (*__t_call)(int (*function)(int), int argument);

int t_start(int *above_main, int **globals, char **files)
{
    bottom = above_main;
    file_names = files;
    __t_heap_start(bottom, globals);
    t_root(&message);
    t_root(&spare_event);
    t_kind = T_NUMBER;
    return 0;
}

/* On every way out except being killed. */
int t_leaving(int unused)
{
    if (__t_exit) {
        tries = NULL;
        (*__t_exit)(0);
    }
    return 0;
}

int t_stop(void)
{
    t_leaving(0);
    exit(EXIT_SUCCESS);
    return 0;
}

int (*__t_gui_end)(void);

int t_stop_failed(void)
{
    t_leaving(0);
    exit(EXIT_FAILURE);
    return 0;
}

/* The words behind the name of the program on the command line. */
int t_args(void)
{
    char **argv = (char **)bottom[-1];
    int count = bottom[-2];
    int list = t_list_new(0, 1, 0);
    for (int i = 1; i < count; i++) {
        t_add(list, t_textz(argv[i]), 0);
    }
    return list;
}

int t_time(void)
{
    return dos_millis();
}

int t_sleep(int milliseconds)
{
    return __t_rest ? (*__t_rest)(milliseconds) : dos_sleep(milliseconds);
}

/* --- failures --- */

int t_try(int block)
{
    struct t_try *t = (struct t_try *)block;
    t->before = tries;
    t->written = __t_written(-1);
    t->busy = t_busy;
    t->depth = t_depth;
    t->now = t_now;
    t->kind = 0;
    t->serial = ++serials;
    tries = t;
    return (int)t->back;
}

int t_try_always(int block)
{
    t_try(block);
    tries->kind = 1;
    return (int)tries->back;
}

int t_try_error(int block)
{
    t_try(block);
    tries->kind = 2;
    return (int)tries->back;
}

static struct t_try *find_home(int home, int serial)
{
    for (struct t_try *t = tries; t; t = t->before) {
        if ((int)t == home && t->serial == serial) {
            return t;
        }
    }
    return NULL;
}

int t_home(int *serial)
{
    for (struct t_try *t = tries; t; t = t->before) {
        if (t->kind == 2) {
            *serial = t->serial;
            return (int)t;
        }
    }
    return 0;
}

int t_done(void)
{
    tries = tries->before;
    return 0;
}

int t_error(void)
{
    return message;
}

static void number_out(int n)
{
    char digits[12];
    itoa(n, digits, 10);
    dos_write(1, digits, strlen(digits));
}

/* FILE.TCT(line): error: text - the form that EDIT understands. */
static void tell(int test)
{
    char *name = file_names[failed_at >> 9];
    struct t_text *t = (struct t_text *)message;
    dos_write(1, name, strlen(name));
    if (failed_at) {
        dos_write(1, "(", 1);
        number_out(failed_at @ 9841);
        dos_write(1, ")", 1);
    }
    dos_write(1, ": error: ", 9);
    if (test) {
        dos_write(1, ((struct t_text *)test)->at, ((struct t_text *)test)->length);
        dos_write(1, ": ", 2);
    }
    dos_write(1, t->at, t->length);
    dos_write(1, "\n", 1);
}

static void give_up(void)
{
    if (__t_gui_end) {
        (*__t_gui_end)();                  /* or the message would vanish with the windows */
    }
    tell(0);
    t_stop_failed();
}

/* --- TCT /T --- */

static int tests;
static int tests_failed;
static int test_failed;

int t_test_failed(void)
{
    test_failed = 1;
    return 0;
}

/* Behind each test; what went wrong is still known. */
int t_tested(int name)
{
    tests++;
    if (test_failed) {
        test_failed = 0;
        tests_failed++;
        tell(name);
    } else {
        dos_write(1, "good: ", 6);
        dos_write(1, ((struct t_text *)name)->at, ((struct t_text *)name)->length);
        dos_write(1, "\n", 1);
    }
    return 0;
}

int t_tests_end(void)
{
    number_out(tests);
    dos_write(1, tests == 1 ? " test, " : " tests, ", tests == 1 ? 7 : 8);
    if (tests_failed) {
        number_out(tests_failed);
        dos_write(1, " failed\n", 8);
        t_stop_failed();
    }
    dos_write(1, "all good\n", 9);
    return t_stop();
}

int t_again(void)
{
    struct t_try *t = tries;
    if (t && t_depth > t->depth && t_now) {
        /* A reaction has failed, and nobody in it has caught that. It belongs to the block where the watch stands. */
        struct t_watch *w = (struct t_watch *)t_now;
        going_home = w->home && find_home(w->home, w->serial) ? w->home : 0;
    }
    while (going_home && (int)t != going_home && t->kind != 1) {
        t = t->before;
    }
    if (t == NULL) {
        give_up();
    }
    if ((int)t == going_home) {
        going_home = 0;
    }
    tries = t->before;
    __t_written(t->written);
    t_busy = t->busy;
    if (t_depth > t->depth) {
        (*__t_unwind)(t->depth);
    }
    t_now = t->now;
    longjmp(t->back, 1);
    return 0;
}

int t_fail(int text, int line)
{
    message = text;
    failed_at = line;
    failed_kind = t_error_code == E_UNFIT ? T_UNFIT : t_error_code == E_DAMAGED ? T_DAMAGED : t_kind;
    failed_code = t_error_code;
    t_kind = T_NUMBER;
    t_error_code = 0;
    return t_again();
}

/* `fail` in the program. */
int t_fail_own(int text, int line)
{
    t_kind = T_OWN;
    return t_fail(text, line);
}

/* --- on error(e) --- */

int t_error_ready(void)
{
    if (spare_event == 0) {
        int e = t_new(sizeof(struct t_event), 1, 0);
        memset((void *)e, 0, sizeof(struct t_event));
        spare_event = e;
    }
    return 0;
}

static char *const kinds[] = {
    "\u{3}\0" "own", "\u{6}\0" "number", "\u{5}\0" "place", "\u{6}\0" "memory", "\u{4}\0" "file", "\u{7}\0" "nothing",
    "\u{7}\0" "network", "\u{5}\0" "unfit", "\u{7}\0" "damaged", "\u{6}\0" "serial"
};

int t_error_event(void)
{
    struct t_event *e;
    t_error_ready();                       /* a function that was called may have used it */
    e = (struct t_event *)spare_event;
    spare_event = 0;
    e->value = message;
    e->how = (int)kinds[failed_kind];
    e->old = failed_at @ 9841;
    e->new = failed_code;
    return (int)e;
}

/* None of the reactions has taken it. */
int t_pass_on(void)
{
    return t_again();
}

int t_failed_kind(void)
{
    return failed_kind;
}

int t_failc(const char *text, int line)
{
    return t_fail(t_textz(text), line);
}

int t_failn(const char *format, int a, int b, int line)
{
    char text[162];
    char *to = text;
    while (*format && to < text + 140) {
        if (*format == '%') {
            itoa(a, to, 10);
            to += strlen(to);
            a = b;
            format += 2;
        } else {
            *to++ = *format++;
        }
    }
    *to = 0;
    return t_failc(text, line);
}

int t_assert(int line, const char *what)
{
    char text[162];
    strcpy(text, "this is not true: ");
    strlcat(text, what, sizeof(text));
    return t_failc(text, line);
}

/* --- objects --- */

int t_object(int size, int *class, int line)
{
    int object = t_new(size, 1, line);
    memset((void *)object, 0, size);
    *(int *)object = (int)class;
    return object;
}

int t_is(int object, int *class)
{
    struct t_class *c;
    if (object == 0) {
        return 0;
    }
    for (c = *(struct t_class **)object; c; c = c->parent) {
        if (c == (struct t_class *)class) {
            return 1;
        }
    }
    return 0;
}

static int look_for_role(int object, int role)
{
    int *r = (*(struct t_class **)object)->roles;
    while (*r) {
        if (*r == role) {
            return r[1];
        }
        r += 2;
    }
    return 0;
}

int t_role(int object, int role)
{
    return look_for_role(object, role);
}

int t_has_role(int object, int role)
{
    return object && look_for_role(object, role) != 0;
}
