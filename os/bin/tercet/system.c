/* system.c - values of the machine: pin[3], clock.second, file("A.TXT").size ... None of these names is reserved: a program that
   declares its own `file` has that one. What such a value means at run time stands in tercet_sys.c. */
#include "tct.h"

int system_used;                       /* the program watches or waits for something of the system */

#define WAKES_PINS  1                   /* the same numbers as T_PINS, T_CLOCK and T_COUNTERS of the library */
#define WAKES_CLOCK 3
#define WAKES_COUNTERS 9

static const struct {
    char *name;                        /* file */
    char *part;                        /* .size, "" when it stands alone, "[]" for pin[n] */
    char *function;
    struct type *type;
    char maybe;                        /* nothing when it is not there */
    char argument;                     /* t a text in brackets, i a number in [ ], or the number of a part that the library knows */
    int  poll;                         /* looked at so often, in ms */
    int  wakes;                        /* or noticed at once */
} values[] = {
    { "pin", "[]", "t_pin", &t_trit, 0, 'i', 0, WAKES_PINS },
    { "counter", "[]", "t_counter", &t_int, 0, 'i', 0, WAKES_COUNTERS },
    { "port", "[]", "t_port", &t_int, 0, 'i', 20, 0 },
    { "clock", "year", "t_clock", &t_int, 0, 0, 1000, WAKES_CLOCK },
    { "clock", "month", "t_clock", &t_int, 0, 1, 1000, WAKES_CLOCK },
    { "clock", "day", "t_clock", &t_int, 0, 2, 1000, WAKES_CLOCK },
    { "clock", "hour", "t_clock", &t_int, 0, 3, 1000, WAKES_CLOCK },
    { "clock", "minute", "t_clock", &t_int, 0, 4, 1000, WAKES_CLOCK },
    { "clock", "second", "t_clock", &t_int, 0, 5, 1000, WAKES_CLOCK },
    { "clock", "weekday", "t_clock", &t_int, 0, 6, 1000, WAKES_CLOCK },
    { "mouse", "x", "t_mouse", &t_int, 0, 0, 50, 0 },
    { "mouse", "y", "t_mouse", &t_int, 0, 1, 50, 0 },
    { "mouse", "button", "t_mouse", &t_int, 0, 2, 50, 0 },
    { "screen", "cols", "t_screen", &t_int, 0, 0, 250, 0 },
    { "screen", "rows", "t_screen", &t_int, 0, 1, 250, 0 },
    { "screen", "width", "t_picture_size", &t_int, 0, 0, 250, 0 },
    { "screen", "height", "t_picture_size", &t_int, 0, 1, 250, 0 },
    { "memory", "free", "t_memory_free", &t_int, 0, 0, 1000, 0 },
    { "network", "plugged", "t_plugged", &t_truth, 0, 0, 500, 0 },
    { "serial", "plugged", "t_serial_plugged", &t_truth, 0, 0, 500, 0 },
    { "serial", "errors", "t_serial_errors", &t_int, 0, 0, 500, 0 },
    { "programs", "count", "t_programs", &t_int, 0, 0, 250, 0 },
    { "disk", "free", "t_disk_free", &t_int, 1, 't', 1000, 0 },
    { "program", "running", "t_program_runs", &t_truth, 0, 't', 250, 0 },
    { "file", "", "t_file_stamp", &t_text, 1, 't', 500, 0 },
    { "file", "exists", "t_file_exists", &t_truth, 0, 't', 500, 0 },
    { "file", "size", "t_file_size", &t_int, 1, 't', 500, 0 },
    { "file", "time", "t_file_time", &t_text, 1, 't', 500, 0 },
    { "file", "text", "t_file_text", &t_text, 1, 't', 500, 0 },
    { "file", "bytes", "t_file_bytes", NULL, 1, 't', 500, 0 },            /* a list of int */
    { "folder", "files", "t_folder_files", &t_text, 0, 't', 500, 0 },      /* a list of them */
};
#define VALUES (sizeof(values) / sizeof(values[0]))

/* The name in front, when the program does not mean something of its own by it. */
static struct name *own_name(struct node *n)
{
    if (n->kind != N_NAME || n->name->sym || inside && member(inside, n->name)) {
        return NULL;
    }
    return n->name;
}

int is_screen(struct node *n)
{
    struct name *name = own_name(n);
    return name && strcmp(name->text, "screen") == 0;
}

static struct type *type_of(int i)
{
    static struct type *list;
    if (strcmp(values[i].name, "folder") == 0) {
        return list = list ? list : list_of(&t_text);
    }
    if (values[i].type == NULL) {
        static struct type *bytes;
        return bytes = bytes ? bytes : maybe_of(list_of(&t_int));
    }
    return values[i].maybe ? maybe_of(values[i].type) : values[i].type;
}

/* n is .part, [place] or a call, and may be one of these values: then it becomes a N_SYSTEM. */
struct type *check_system(struct node *n)
{
    struct node *front = n->kind == N_CALL ? n : n->a;
    struct node *argument = NULL;
    struct name *name;
    const char *part = n->kind == N_MEMBER ? n->name->text : n->kind == N_INDEX ? "[]" : "";
    char parts[120];
    int found = -1;
    if (n->kind == N_SYSTEM) {
        found = n->value;
        argument = n->a;
    } else {
        if (front->kind == N_CALL) {
            argument = front->b;
            front = front->a;
        }
        name = front ? own_name(front) : NULL;
        if (name == NULL) {
            return NULL;
        }
        parts[0] = 0;
        for (int i = 0; i < VALUES; i++) {
            if (strcmp(values[i].name, name->text) == 0) {
                if ((values[i].argument == 't') != (argument != NULL)) {
                    if (strcmp(part, values[i].part) == 0 && n->kind == N_MEMBER) {
                        error(n->at, values[i].argument == 't' ? "%n needs a name: %n(\"...\").%s" : "%n has no brackets: %n.%s", name, name, part);
                        return &t_error;
                    }
                    continue;
                }
                if (strcmp(part, values[i].part) == 0) {
                    found = i;
                } else if (values[i].part[0]) {
                    strcat(parts, parts[0] ? ", ." : ".");
                    strcat(parts, values[i].part);
                }
            }
        }
        if (found < 0) {
            if (n->kind == N_MEMBER && parts[0]) {
                error(n->at, "%n has no %n; there is %s", name, n->name, parts);
                return &t_error;
            }
            return NULL;
        }
        if (n->kind == N_INDEX) {
            argument = n->b;
        }
        if (argument && argument->next) {
            error(n->at, "%n has one argument", name);
            return &t_error;
        }
        n->kind = N_SYSTEM;
        n->value = found;
        n->a = argument;
        n->b = NULL;
    }
    if (strcmp(values[found].name, "port") == 0 && !trusted) {
        error(n->at, "ports are only for programs with 'trusted' on the first line");
    }
    if (argument) {
        check_as(&n->a, values[found].argument == 't' ? &t_text : &t_int, values[found].name);
    }
    note_use(NULL, NULL, n->at, found + 1);
    n->effect = 1;
    return type_of(found);
}

/* Can the program set it? */
int system_target(struct node *n)
{
    return values[n->value].argument == 'i' && values[n->value].wakes != WAKES_COUNTERS;
}

void add_system(struct site *s, int number)
{
    int poll = values[number - 1].poll;
    s->wakes = s->wakes | values[number - 1].wakes;
    if (poll && (s->poll == 0 || poll < s->poll)) {
        s->poll = poll;
    }
    system_used = 1;
}

void put_system(struct node *n)
{
    int i = n->value;
    if (values[i].type == NULL) {
        out("%r(%v, %d)", values[i].function, n->a, n->at);
    } else if (values[i].argument == 't') {
        out("%r(%v)", values[i].function, n->a);
    } else if (strcmp(values[i].name, "port") == 0) {
        out("__in(%v)", n->a);
    } else if (values[i].argument == 'i') {
        out("%r(%v, %d)", values[i].function, n->a, n->at);
    } else {
        out("%r(%d)", values[i].function, values[i].argument);
    }
}

void put_system_store(struct node *n, struct node *value)
{
    if (strcmp(values[n->value].name, "port") == 0) {
        out("__out(%v, %v)", n->a, value);
    } else {
        out("%r(%v, %v, %d)", "t_pin_set", n->a, value, n->at);
    }
}
