/* tercet_gui.c - `window`: between the controls, which windows.tct says in Tercet, and gui.h.

   The program has one thread for all of it. While a window is open, the program waits in gui_wait() and not for its own
   semaphore, and the helper threads (pins, the clock, the network) end that with gui_wake(). */
#include <tercet.h>
#include <string.h>
#include <dos.h>
#include <gui.h>


struct part { int object; int happened; int id; };
struct frame {
    int open;
    int entries;                           /* a text: the menu */
    int count;
    int parts;                             /* a block with GUI_MOST_CONTROLS + 1 times struct part */
};
static struct frame frames[GUI_MOST_WINDOWS + 1];
static int roots[GUI_MOST_WINDOWS + 1];    /* what the collector has to see */
static char off[GUI_MOST_WINDOWS + 1][GUI_MOST_CONTROLS + 1];     /* controls that are not enabled */
static int started;
static struct gui_event waiting;           /* came while the program rested */
static int waits;

static const char letters[] = "CGTKMUZX";  /* for on x.clicked ..., in the order of GUI_CLICK ... */

/* Tells the watches: 1 when there was one. */
static int tell(int object, int letter, int text, struct gui_event *g)
{
    int heard = 0;
    for (int *s = __t_sites; *s; s++) {
        struct t_site *site = (struct t_site *)*s;
        if (site->kind != T_INPUT || site->data[0] != letter) {
            continue;
        }
        for (int w = -site->first; w; w = -((struct t_watch *)w)->next) {
            if (((struct t_watch *)w)->alive && *(int *)((struct t_watch *)w)->last == object) {
                struct t_event *e = __t_event_new((int)site);
                e->watch = w;
                e->value = text;
                e->name = g->a;
                e->member = g->b;
                e->old = g->text[0];
                e->new = g->text[1];
                __t_event_put(e);
                heard = 1;
            }
        }
    }
    return heard;
}

/* "File\n Open\tCtrl+O\n": the words in one line of a menu */
static int entry(int menu, int line)
{
    struct t_text *t = (struct t_text *)menu;
    char words[81];
    char *p = t->at;
    int length = 0;
    while (line > 0 && *p) {
        line -= *p++ == '\n';
    }
    while (*p == ' ') {
        p++;
    }
    for (; *p && *p != '\n' && *p != '\t' && length < 81; p++) {
        if (*p != '&') {
            words[length++] = *p;
        }
    }
    return t_text(words, length);
}

static int handle(struct gui_event *g)
{
    struct frame *f = &frames[g->window];
    struct part *p = (struct part *)f->parts;
    int letter = letters[g->kind];
    int text = 0;
    int i = 0;
    if (!f->open) {
        return 0;
    }
    if (g->kind == GUI_KEY) {
        if (KEY_CODE(g->a) == KEY_ENTER && g->id) {
            letter = 'E';
        } else {
            text = __t_key_name(g->a);
            g->id = 0;
            if (text == 0) {
                return 0;
            }
        }
    }
    while (i < f->count && p[i].id != g->id) {
        i++;
    }
    if (i == f->count) {
        return 0;
    }
    if (g->kind == GUI_CLICK && off[g->window][g->id]) {
        return 0;                          /* it was enabled when the key came, but not any more */
    }
    if (g->kind == GUI_MENU) {
        text = entry(f->entries, g->a);
    }
    if (g->kind == GUI_CHANGE || g->kind == GUI_TAKEN || g->kind == GUI_SIZE) {
        (*(int (**)())p[i].happened)(p[i].happened, g->kind, g->a, g->b, t_textz(g->text));
    }
    if (!tell(p[i].object, letter, text, g) && g->kind == GUI_CLOSE) {
        (*(int (**)())p[i].happened)(p[i].happened, GUI_CLOSE, 0, 0, t_textz(""));
    }
    return 1;
}

/* From t_point() */
static int look(void)
{
    struct gui_event g;
    int found = 0;
    if (waits) {
        waits = 0;
        g = waiting;
        found = handle(&g);
    }
    /* One after the other, each with its reactions, as with the keys */
    while (__t_windows && !found && !__t_held() && gui_wait(&g, 0) > 0) {
        found = handle(&g);
        __t_more = 1;
    }
    return found;
}

/* Instead of waiting for the semaphore */
static int rest(void)
{
    if (gui_wait(&waiting, -1) > 0) {
        waits = 1;
    }
    return 0;
}

static int check(int result, int line)
{
    if (result < 0) {
        t_kind = T_OWN;
        t_error_code = result;
        t_failc(result == E_MANYOPEN ? "too many windows or canvases are open" : result == E_NOMEM ? "this text is too long for a window"
                : "the window cannot do this; the numbers are too large, or it is not open", line);
    }
    return result;
}

static void start(int line)
{
    if (!started) {
        if (gui_start() < 0) {
            t_failc("windows need a screen of 80 columns, and it must not belong to a file or pipe", line);
        }
        started = 1;
        __t_gui_look = look;
        __t_gui_rest = rest;
        __t_gui_wake = gui_wake;
        __t_gui_end = t_gui_end;
        t_root(roots);
        for (int i = 1; i <= GUI_MOST_WINDOWS; i++) {
            t_root(roots + i);
        }
    }
}

/* Before a message about a mistake, and at the end */
int t_gui_end(void)
{
    if (started) {
        started = 0;
        __t_windows = 0;
        gui_end();
    }
    return 0;
}

int t_gui(int what, int window, int id, int a, int b, int c, int d, int e, int text, int more, int line)
{
    const char *s = ((struct t_text *)text)->at;
    int result = 0;
    if (what > 2 && what < 15 && window == 0) {
        return 0;                          /* it is not open yet, or not any more */
    }
    start(line);
    switch (what) {
    case 1: {
        int parts = t_new((GUI_MOST_CONTROLS + 1) * sizeof(struct part), 1, line);
        int both[2];
        both[0] = parts;
        both[1] = more;
        roots[0] = t_tuple_words(1, 2, both);
        window = check(gui_window(s, a, b), line);
        frames[window].open = 1;
        memset(off[window], 0, sizeof(off[window]));
        frames[window].count = 0;
        frames[window].parts = parts;
        frames[window].entries = more;
        roots[window] = roots[0];
        __t_windows++;
        if (((struct t_text *)more)->length) {
            check(gui_menu(window, ((struct t_text *)more)->at), line);
        }
        return window;
    }
    case 2:
        frames[window].open = 0;
        roots[window] = 0;
        __t_windows--;
        gui_close(window);
        return __t_windows ? 0 : t_gui_end();          /* what is said now belongs on the screen of the program */
    case 3: off[window][id] = 0; result = gui_control(window, id, a, b, c, d, e, s); break;
    case 4: result = gui_text(window, id, s); break;
    case 5: result = gui_value(window, id, a); break;
    case 6: result = gui_items(window, id, s); break;
    case 7: off[window][id] = a == 0; result = gui_enable(window, id, a); break;
    case 9: result = gui_title(window, s); break;
    case 10: result = gui_clear(window, id, a); break;
    case 11: result = gui_line(window, id, a, b, c, d, e); break;
    case 12: result = gui_fill(window, id, a, b, c, d, e); break;
    case 13: result = gui_circle(window, id, a, b, c, d); break;
    case 14: result = gui_draw(window, id, a, b, s, c); break;
    case 15: {
        char title[81];
        char *buttons = strchr(((struct t_text *)more)->at, '\n') + 1;
        strlcpy(title, ((struct t_text *)more)->at, sizeof(title));
        title[strcspn(title, "\n")] = 0;
        result = gui_message(title, s, buttons);
        break;
    }
    case 16: result = gui_copy(s); break;
    }
    return check(result, line);
}

int t_gui_add(int window, int id, int object, int happened, int line)
{
    struct frame *f = &frames[window];
    struct part *p = (struct part *)f->parts + f->count;
    if (f->count > GUI_MOST_CONTROLS) {
        t_failn("a window has at most %d controls", GUI_MOST_CONTROLS, 0, line);
    }
    p->object = object;
    p->happened = happened;
    p->id = id;
    f->count++;
    return 0;
}

/* 0 a question, 1 a file, 2 a new file. more: two texts with \n between them */
int t_gui_ask(int what, int text, int more, int line)
{
    char first[81];
    char answer[PATH_MAX + 1];
    char *second = strchr(((struct t_text *)more)->at, '\n') + 1;
    int result;
    start(line);
    strlcpy(first, ((struct t_text *)more)->at, sizeof(first));
    first[strcspn(first, "\n")] = 0;
    if (what == 0) {
        strlcpy(answer, second, sizeof(answer));
        result = gui_ask(first, ((struct t_text *)text)->at, answer, sizeof(answer));
    } else {
        strlcpy(answer, first, sizeof(answer));
        result = gui_file(((struct t_text *)text)->at, answer, second, what == 2);
    }
    return check(result, line) ? t_textz(answer) : 0;
}
