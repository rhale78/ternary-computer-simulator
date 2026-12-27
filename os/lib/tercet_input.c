/* tercet_input.c - on key, on input and on interrupt(break).

   One thread reads the keys and the mouse and puts them into a ring; one for each port of the network and one for the standard
   input hold one message or line until it was taken. All else happens in t_point(), where the watches get their events. While
   `ask` waits, the keys belong to it alone. */
#include <tercet.h>
#include <string.h>
#include <stdlib.h>
#include <dos.h>
#include <pins.h>
#include <thread.h>

#define RING  81
#define LINE  243
#define PORTS 3
#define WATCH(p) ((struct t_watch *)(p))

static int *sites;
int (*__t_line_begin)(int line);
int (*__t_line_look)(void);

static struct mouse ring[RING];            /* a key stands in col, and buttons is A_KEY */
#define A_KEY 9841
static int in;
static int out;
static int keys_run;
static int first_break;                    /* when Ctrl+C came that nobody has looked at yet */

struct line {
    int  length;
    char text[LINE];
};
static struct line typed;                  /* the line for on input(x) from keyboard, */
static struct line asked;                  /* and the one for ask */
static int asking;
static int ask_line(void);
static int answered;

struct port {
    int  number;
    int  handle;
    int  full;
    sem_t taken;
    struct netmsg message;
};
static struct port *ports[PORTS];

static char part[LINE];                    /* of the standard input */
static int part_length;                    /* -1: there is nothing more */
static int part_full;
static int part_runs;
static sem_t part_taken;

/* --- threads --- */

static void push(struct mouse *m)
{
    while ((in + 1) % RING == out) {
        dos_sleep(20);                     /* the program is busy; the kernel keeps the next ones */
    }
    ring[in] = *m;
    in = (in + 1) % RING;
    __t_tell();
}

static int keys_thread(void *unused)
{
    struct mouse last;
    struct mouse m;
    dos_mouse(&last);
    for (;;) {
        int key = dos_readkey(KEY_OR_MOUSE);
        if (key < 0) {
            return 0;
        }
        if (key && KEY_CODE(key) == 'C' && HAS_CTRL(key)) {
            int now = dos_millis();
            if (__t_break && now - first_break > 2000) {
                dos_exit(EXIT_FAILURE);    /* the program does not get there any more */
            }
            if (!__t_break) {
                first_break = now;
                __t_break = 1;
            }
            __t_tell();
        } else if (key) {
            m.col = key;
            m.buttons = A_KEY;
            push(&m);
        } else {
            /* Presses and releases come one after the other. */
            for (;;) {
                dos_mouse(&m);
                if (__t_picture) {
                    m.col = m.px;
                    m.row = m.py;
                }
                if (m.col == last.col && m.row == last.row && m.buttons == last.buttons && m.wheel == 0) {
                    break;
                }
                last = m;
                push(&m);
            }
        }
    }
}

static int port_thread(void *which)
{
    struct port *p = (struct port *)which;
    for (;;) {
        if (dos_netrecv(p->handle, &p->message, -1) > 0) {
            p->full = 1;
            __t_tell();
            sem_wait(&p->taken);
        }
    }
}

static int part_thread(void *unused)
{
    for (;;) {
        int count = 0;
        int got;
        char c = 0;
        while (count < LINE && (got = dos_read(0, &c, 1)) == 1 && c != '\n') {
            part[count++] = c;
        }
        part_length = count == 0 && got != 1 ? -1 : count;
        part_full = 1;
        __t_tell();
        if (part_length < 0) {
            return 0;
        }
        sem_wait(&part_taken);
    }
}

/* --- the start of a watch --- */

static int has(struct t_site *site, int device)
{
    if (site->kind != T_INPUT) {
        return 0;
    }
    for (int *d = site->data; *d; d++) {
        if (*d == device || *d == 'a' && (device == 'k' || device == 'm') || *d == 'i' && device == 'k' && isatty(0)) {
            return 1;
        }
    }
    return 0;
}

static void open_port(int number, int line)
{
    int i = 0;
    struct port *p;
    while (i < PORTS && ports[i] && ports[i]->number != number) {
        i++;
    }
    if (i < PORTS && ports[i]) {
        return;
    }
    t_kind = T_NETWORK;
    if (i == PORTS) {
        t_failn("a program can listen to %d ports", PORTS, 0, line);
    }
    p = calloc(1, sizeof(struct port));
    if (p == NULL) {
        t_kind = T_MEMORY;
        t_failc("there is no memory for the messages of a port", line);
    }
    p->number = number;
    p->handle = dos_netopen(number);
    if (p->handle < 0) {
        t_error_code = p->handle;
        free(p);
        t_failn(t_error_code == E_EXISTS ? "port %d belongs to another program" : "port %d cannot be opened; there are 2 to 9841", number, 0, line);
    }
    t_kind = T_NUMBER;
    if (thread_start_with(port_thread, p, 729) < 0) {
        dos_close(p->handle);
        free(p);
        t_kind = T_MEMORY;
        t_failc("there is no room for another thread, and without it the network cannot be watched", line);
    }
    ports[i] = p;
}

static int file_length(int name)
{
    struct dirent e;
    return dos_stat(((struct t_text *)name)->at, &e) < 0 ? 0 : e.size;
}

/* Was the program started with & ? Then the keys, and the mouse, belong to somebody else on this screen. The kernel gives them to
   everybody who asks, so we do not ask. It has no call that tells, but its table of processes may be read: the name that procinfo
   gives stands in the line of the process, see "Kernel tables for the debugger" in docs/spec/04-os.md. */
static int in_background(void)
{
    struct procinfo p;
    int me = dos_getpid();
    for (int i = 0; dos_procinfo(i, &p) > 0; i++) {
        if (p.pid == me) {
            int line = (int)p.name - 42;
            return *(int *)line == me && *(int *)(line + 26);
        }
    }
    return 0;
}

/* w->last: what stands in the brackets behind the devices. w->no: where we are in each file, the level of each pin */
static int begin(struct t_watch *w)
{
    struct t_site *site = w->site;
    int *arguments = (int *)w->last;
    int count = 0;
    if (site->kind == T_BREAK) {
        dos_breakmode(0);
    }
    if ((site->kind == T_KEY || site->kind == T_BREAK || has(site, 'k') || has(site, 'm')) && !in_background()) {
        __t_thread(keys_thread, &keys_run);
        __t_line = ask_line;               /* one reader for all */
    }
    if (site->kind != T_INPUT) {
        return 0;
    }
    while (site->data[count]) {
        count++;
    }
    w->no = t_new(2 * count, 1, site->line);
    for (int i = 0; i < count; i++) {
        int *state = (int *)w->no + i;
        *state = 0;
        switch (site->data[i]) {
        case 'f': *state = file_length(arguments[i]); break;
        case 'p':
            __t_looking = 1;
            *state = t_pin(arguments[i], site->line);
            __t_looking = 0;
            break;
        case 'n': open_port(arguments[i], site->line); break;
        case 'r': (*__t_line_begin)(site->line); break;
        case 'i':
            if (!isatty(0)) {
                __t_thread(part_thread, &part_runs);
            }
        }
    }
    return 0;
}

/* --- keys --- */

static const struct { int code; char *name; } names[] = {
    { KEY_BACKSPACE, "backspace" }, { KEY_TAB, "tab" }, { KEY_ENTER, "enter" }, { KEY_ESC, "esc" }, { KEY_PGUP, "pgup" },
    { KEY_PGDN, "pgdn" }, { KEY_END, "end" }, { KEY_HOME, "home" }, { KEY_LEFT, "left" }, { KEY_UP, "up" }, { KEY_RIGHT, "right" },
    { KEY_DOWN, "down" }, { KEY_INS, "ins" }, { KEY_DEL, "del" },
};

/* a, B, up, f1, ctrl+s, alt+x; 0 for Shift alone and the like */
int __t_key_name(int key)
{
    char text[27];
    int code = KEY_CODE(key);
    int letter = KEY_CHAR(key);
    char *name = NULL;
    text[0] = 0;
    for (int i = 0; i < sizeof(names) / sizeof(names[0]); i++) {
        if (names[i].code == code) {
            name = names[i].name;
        }
    }
    if (HAS_CTRL(key) && !(HAS_ALT(key) && letter >= ' ')) {
        strcpy(text, "ctrl+");
    } else if (HAS_ALT(key) && !HAS_CTRL(key)) {
        strcpy(text, "alt+");
    } else if (name == NULL && letter >= ' ') {
        text[0] = letter;
        return t_text(text, 1);
    }
    if (name) {
        strcat(text, name);
    } else if (code >= KEY_F1 && code < KEY_F1 + 12) {
        strcat(text, "f");
        itoa(code - KEY_F1 + 1, text + strlen(text), 10);
    } else if (code >= '0' && code <= 'Z') {
        int length = strlen(text);
        text[length] = code >= 'A' ? code + 32 : code;
        text[length + 1] = 0;
    } else {
        return 0;
    }
    return t_textz(text);
}

/* The simple editor for a line while the keys belong to the program: 1 when Enter came. */
static int type(struct line *l, int key)
{
    char c = KEY_CHAR(key);
    if (KEY_CODE(key) == KEY_ENTER) {
        dos_write(1, "\n", 1);
        return 1;
    }
    if (KEY_CODE(key) == KEY_BACKSPACE) {
        if (l->length) {
            l->length--;
            dos_write(1, "\b \b", 3);
        }
    } else if (c >= ' ' && l->length < LINE) {
        l->text[l->length++] = c;
        dos_write(1, &c, 1);
    }
    return 0;
}

static int ask_line(void)
{
    asked.length = 0;
    answered = 0;
    asking = 1;
    __t_wait_for(&answered);
    return t_text(asked.text, asked.length);
}

/* --- events --- */

static struct t_event *event(struct t_site *site, const char *device, int text)
{
    struct t_event *e = __t_event_new((int)site);
    e->value = text;
    e->how = t_textz(device);
    return e;
}

int __t_a_line(int device, const char *name, const char *from, int length)
{
    int text = 0;
    for (int *s = sites; *s; s++) {
        struct t_site *site = (struct t_site *)*s;
        if (site->first && has(site, device)) {
            text = text ? text : t_text(from, length);
            __t_event_put(event(site, name, text));
        }
    }
    return 1;
}

static void a_key(int key)
{
    int name = 0;
    int lines = 0;
    if (asking && !answered) {
        if (type(&asked, key)) {
            asking = 0;
            answered = 1;
        }
        return;
    }
    for (int *s = sites; *s; s++) {
        struct t_site *site = (struct t_site *)*s;
        lines |= site->first && has(site, 'k');
        if (site->kind == T_KEY && site->first) {
            name = name ? name : __t_key_name(key);
            if (name) {
                struct t_event *e = __t_event_new((int)site);
                e->value = name;
                __t_event_put(e);
            }
        }
    }
    if (lines && type(&typed, key)) {
        __t_a_line('k', "keyboard", typed.text, typed.length);
        typed.length = 0;
    }
}

static void a_mouse(struct mouse *m)
{
    for (int *s = sites; *s; s++) {
        struct t_site *site = (struct t_site *)*s;
        if (site->first && has(site, 'm')) {
            struct t_event *e = event(site, "mouse", 0);
            e->name = m->col;
            e->member = m->row;
            e->old = m->buttons;
            e->new = m->wheel;
            __t_event_put(e);
        }
    }
}

/* Whole lines that were added since the last look. A file that has become shorter is new. */
static int more_of(struct t_watch *w, int name, int *place)
{
    char block[LINE];
    int now = file_length(name);
    int handle;
    int mark;
    int count;
    int found = 0;
    if (now < *place) {
        *place = 0;
    }
    if (now == *place) {
        return 0;
    }
    handle = dos_open(((struct t_text *)name)->at, O_READ);
    if (handle < 0) {
        return 0;
    }
    dos_seek(handle, *place, SEEK_SET);
    mark = t_open(0);
    while ((count = dos_read(handle, block, LINE)) > 0) {
        int from = 0;
        for (int i = 0; i < count; i++) {
            if (block[i] == '\n') {
                struct t_event *e;
                int text;
                t_puts(block + from, i - from);
                text = t_close(mark);
                *place += ((struct t_text *)text)->length + 1;
                e = event(w->site, "file", text);
                e->watch = (int)w;
                __t_event_put(e);
                found = 1;
                from = i + 1;
                mark = t_open(0);
            }
        }
        t_puts(block + from, count - from);
    }
    t_close(mark);
    dos_close(handle);
    return found;
}

static int look(int pins_changed)
{
    int found = 0;
    if (__t_break == 1) {
        int heard = 0;
        for (int *s = sites; *s; s++) {
            struct t_site *site = (struct t_site *)*s;
            if (site->kind == T_BREAK && site->first) {
                __t_event_put(__t_event_new((int)site));
                heard = 1;
            }
        }
        if (!heard) {
            t_stop_failed();               /* its watch is gone */
        }
        __t_break = 2;
        found = 1;
    }
    /* One after the other, each with its reactions: a reaction to the first key comes before all those to the second. */
    while (out != in && (asking || !found && !__t_held())) {
        struct mouse m;
        m = ring[out];
        out = (out + 1) % RING;
        if (m.buttons == A_KEY) {
            a_key(m.col);
        } else {
            a_mouse(&m);
        }
        found = 1;
    }
    if (out != in) {
        __t_more = 1;
    }
    if (part_full) {
        part_full = 0;
        if (part_length < 0) {
            /* The end of the file or pipe: a watch on nothing else is over. */
            for (int *s = sites; *s; s++) {
                struct t_site *site = (struct t_site *)*s;
                if (site->kind == T_INPUT && site->data[0] == 'i' && site->data[1] == 0) {
                    while (site->first && WATCH(-site->first)->alive) {
                        t_erase(-site->first);
                    }
                }
            }
        } else {
            __t_a_line('i', "input", part, part_length);
            sem_post(&part_taken);
        }
        found = 1;
    }
    if (__t_line_look) {
        found |= (*__t_line_look)();
    }
    for (int i = 0; i < PORTS && ports[i]; i++) {
        struct port *p = ports[i];
        if (p->full) {
            for (int *s = sites; *s; s++) {
                struct t_site *site = (struct t_site *)*s;
                if (!has(site, 'n')) {
                    continue;
                }
                for (int w = -site->first; w; w = -WATCH(w)->next) {
                    for (int d = 0; site->data[d]; d++) {
                        if (site->data[d] == 'n' && ((int *)WATCH(w)->last)[d] == p->number) {
                            struct t_event *e = event(site, "network", t_text(p->message.data, p->message.length));
                            e->name = p->message.station;
                            e->watch = w;
                            __t_event_put(e);
                        }
                    }
                }
            }
            p->full = 0;
            sem_post(&p->taken);
            found = 1;
        }
    }
    for (int *s = sites; *s; s++) {
        struct t_site *site = (struct t_site *)*s;
        int files = site->changed && has(site, 'f');
        int pins = pins_changed && has(site, 'p');
        if (!files && !pins) {
            continue;
        }
        for (int w = -site->first; w; w = -WATCH(w)->next) {
            int *arguments = (int *)WATCH(w)->last;
            int *states = (int *)WATCH(w)->no;
            for (int d = 0; site->data[d] && WATCH(w)->alive; d++) {
                if (site->data[d] == 'f' && files) {
                    found |= more_of(WATCH(w), arguments[d], states + d);
                } else if (site->data[d] == 'p' && pins && pin_read(arguments[d]) != states[d]) {
                    struct t_event *e = event(site, "pin", 0);
                    states[d] = pin_read(arguments[d]);
                    e->name = arguments[d];
                    e->member = states[d];
                    e->watch = w;
                    __t_event_put(e);
                    found = 1;
                }
            }
        }
    }
    return found;
}

int t_inputs(int all)
{
    sites = (int *)all;
    __t_input_look = look;
    __t_input_begin = begin;
    return 0;
}
