/* window.c - consoles in windows.
 *
 * A window is a console whose page lies in ordinary memory. The programs in it notice nothing: they print, ask
 * for the size, or write into the page, as on a screen. One program, the window manager, makes the windows and
 * copies what they show to its own screen. The kernel does for it what it could not do well by itself:
 *
 *  - it brings keys and the mouse straight to the program in the window that has the focus,
 *  - it says when there is something new to copy, without waking the manager for every single character,
 *  - it cleans up when the manager ends, however that happens.
 *
 * Two kinds of news come from a window. What was printed is certain, and the kernel knows the rows. A program
 * that knows the address of its page may write there without telling anybody, so whenever such a program has
 * run, something MAY be new. The manager says how patient it is with news of the second kind.
 */
#include "kernel.h"

#define PAGE_SIZE   4000        /* 80 x 25 cells of one word */
#define SYSTEM      1           /* the pages belong to process 1: they must outlive every program */
#define FRAME       3           /* ticks between two looks of the manager while programs are busy ... */
#define FRAME_IDLE  2           /* ... and when the processor has nothing else to do */

static struct console *screen_of(struct console *c)
{
    return IS_WINDOW(c) ? &consoles[c->screen] : c;
}

/* The window with number n, if the running process manages it. */
static struct console *my_window(int n)
{
    if (n < NCON || n >= NCON + NWIN) return NULL;
    struct console *w = &consoles[n];
    return w->manager == this_program && !w->closing ? w : NULL;
}

/* ---------------------------------------------------------------- telling the manager */

static void tell(struct console *s)
{
    if (s->waiting) wakeup(s->keys);
}

/* There may be something to copy from tick `when` on. The timer wakes the manager then, or win_early() before. */
static void output_from(struct console *s, int when)
{
    if (when < s->last_look + FRAME) when = s->last_look + FRAME;
    if (when >= s->output_at) return;
    s->output_at = when;
    struct proc *m = s->manager;
    if (s->waiting && m && (m->wake_at == 0 || m->wake_at > when)) m->wake_at = when;
}

/* Something was written in a window (sure), or a program ran that may have done it. */
void win_output(struct console *w, int sure)
{
    if (w->closing || w->manager == NULL) return;
    if (!sure) w->maybe = 1;
    output_from(&consoles[w->screen], sure ? ticks : w->patient_until);
}

void win_ran(struct proc *p)
{
    win_output(&consoles[p->console], 0);
}

/* Called when no process wants to run. A manager that would be told of new output in a moment is told now. */
struct proc *win_early(void)
{
    for (struct console *s = consoles; s < &consoles[NCON]; s++) {
        if (s->waiting && s->output_at - (FRAME - FRAME_IDLE) <= ticks && s->manager->state == PROC_SLEEPING) {
            s->output_at = ticks;
            s->manager->slice = SLICE;
            return s->manager;
        }
    }
    return NULL;
}

/* Another program has written to the screen of a manager. */
void win_spoiled(struct console *s)
{
    s->got_writing = 1;
    tell(s);
}

static void changed(struct console *w)
{
    struct console *s = &consoles[w->screen];
    w->stale = 1;
    w->patient_until = 0;                       /* another program, another behaviour */
    s->got_change = 1;
    tell(s);
}

/* What there is to tell, as the sum of WIN_ flags. Everything is told once, except keys that wait. */
static int news(struct console *s)
{
    int flags = 0;
    if (s->key_count || s->got_mouse) flags += WIN_INPUT;
    if (s->output_at <= ticks) {
        flags += WIN_OUTPUT;
        s->output_at = NEVER;
    }
    if (s->got_change) flags += WIN_CHANGE;
    if (s->got_writing) flags += WIN_SPOILED;
    s->got_mouse = s->got_change = s->got_writing = 0;
    return flags;
}

int win_wait(int ms)
{
    struct console *s = &consoles[current->console];
    if (s->manager != this_program) return E_DENIED;
    int f = irq_off();
    s->drawing = 0;
    wakeup(&s->drawing);
    int until = ms < 0 ? NEVER : ticks + ms / 10 + (ms % 10 > 0);
    int flags;
    while ((flags = news(s)) == 0 && ticks < until) {
        current->wake_at = until < s->output_at ? until : s->output_at;
        s->waiting = 1;
        int result = sleep_on(s->keys, 1);
        s->waiting = 0;
        current->wake_at = 0;
        if (result < 0) {
            irq_restore(f);
            return result;
        }
    }
    s->last_look = ticks;
    irq_restore(f);
    return flags;
}

/* ---------------------------------------------------------------- keys and mouse */

/* Where a key goes that was pressed on the visible screen s. */
struct console *win_for_key(struct console *s, int event)
{
    if (s->full) return &consoles[s->full];
    if (s->focus == 0) return s;
    for (int i = 0; i < s->own_count; i++) {
        if (s->own_keys[i] == KEY_HIGH(event)) return s;
    }
    return &consoles[s->focus];
}

static int limit(int n, int count)
{
    return n < 0 ? 0 : n >= count ? count - 1 : n;
}

/* A program may take a while to draw something, and a finger is quick. So every press and every release of a button waits
   here until the program asks, one after the other. (Until 2026-12-25 only for a manager that shows graphics; all others
   lost a click that was over before they looked.) Nothing is kept when nobody wants the mouse. */
void keep_click(struct console *c, struct mouse *now)
{
    if (c->mouse_user == 0 && c->manager == NULL || now->buttons == c->mouse.buttons || c->click_count == CLICKS) return;
    c->clicks[c->click_count] = *now;
    c->clicks[c->click_count].wheel = 0;
    c->click_times[c->click_count] = now_millis();
    c->click_count++;
}

/* The program that asks now gets no clicks that were meant for the one before it, and none that is older than CLICK_AGE: it
   has done something else in between, such as waiting for another program. */
int next_click(struct console *c, struct mouse *m, int pid)
{
    int now = now_millis();
    int found = 0;
    if (c->mouse_user && c->mouse_user != pid) c->click_count = 0;
    c->mouse_user = pid;
    while (c->click_count && !found) {
        found = now - c->click_times[0] <= CLICK_AGE;
        *m = c->clicks[0];
        c->mouse_time = c->click_times[0];
        c->click_count--;
        for (int i = 0; i < c->click_count; i++) {
            c->clicks[i] = c->clicks[i + 1];
            c->click_times[i] = c->click_times[i + 1];
        }
    }
    if (found) c->stirred = 1;                  /* there is more to ask for: the next click, or where the mouse is now */
    return found;
}

static void give_mouse(struct console *w, struct mouse *now, int col, int row)
{
    now->wheel += w->mouse.wheel;
    now->col = limit(col, w->cols);
    now->row = limit(row, w->rows);
    keep_click(w, now);
    w->mouse = *now;
    w->held = now->buttons != 0;
    if (!w->stubborn) w->patient_until = 0;
    con_stir(w);
}

/* What such a manager hands on to the program in a window, in the cells of that window. */
int win_hand_on(int n, struct mouse *m)
{
    struct console *w = my_window(n);
    if (w == NULL) return E_NOTFOUND;
    struct mouse now = *m;
    int f = irq_off();
    give_mouse(w, &now, now.col, now.row);
    irq_restore(f);
    return 0;
}

/* A key that the manager types for the user, as when it pastes. 0: the queue is full, try again later. */
int win_type(int n, int event)
{
    struct console *w = my_window(n);
    if (w == NULL) return E_NOTFOUND;
    int f = irq_off();
    int room = w->key_count < KEYQ;
    if (room) put_key(w, event);
    irq_restore(f);
    return room;
}

/* The mouse on a screen with a manager. A window with the focus gets everything that happens over it, in its own
   coordinates; the manager gets the rest. Whoever saw a button go down keeps the mouse until it is up again. */
int win_mouse(struct console *s, struct mouse *now)
{
    if (s->graphics && !s->full) {
        s->got_mouse = 1;                       /* it draws the pointer, so each movement is news */
        s->manager->slice = SLICE;
        tell(s);
        return 0;
    }
    struct console *w = s->full ? &consoles[s->full] : s->focus ? &consoles[s->focus] : NULL;
    if (w) {
        int col = s->full ? now->col : now->col - w->left;
        int row = s->full ? now->row : now->row - w->top;
        int inside = col >= 0 && col < w->cols && row >= 0 && row < w->rows;
        if (s->full || w->held || inside && !s->held) {
            s->mouse.col = now->col;
            s->mouse.row = now->row;
            s->mouse.buttons = s->held = 0;
            give_mouse(w, now, col, row);
            return 1;
        }
    }
    /* A pointer that only passes by is no news. */
    if (now->buttons != s->mouse.buttons || now->buttons || now->wheel) {
        s->got_mouse = 1;
        s->manager->slice = SLICE;              /* a hand is waiting, also when the manager has just had its turn */
        tell(s);
    }
    s->held = now->buttons != 0;
    return 0;
}

/* ---------------------------------------------------------------- graphics */

/* Before a program in a window shows graphics, a manager that draws graphics itself must have come to an end of what it is
   drawing just now, or it would draw into the program's picture. It says so with dos_picture() or dos_winwait(). */
void win_lend(struct console *w)
{
    struct console *s = &consoles[w->screen];
    if (!IS_WINDOW(w) || !s->graphics) return;
    int f = irq_off();
    int until = ticks + 50;                     /* half a second, should it never ask */
    s->lending = 1;
    while (s->drawing && ticks < until) {
        current->wake_at = until;
        if (sleep_on(&s->drawing, 1) < 0) break;
    }
    current->wake_at = 0;
    s->lending = 0;
    s->got_writing = 1;                         /* it has left something out, and paints it when it has the picture back */
    irq_restore(f);
}

/* There is one picture memory, so a program that asks for graphics gets the whole screen until it goes back. */
void win_graphics(struct console *w)
{
    struct console *s = &consoles[w->screen];
    if (w->graphics) s->full = w->number;
    else if (s->full == w->number) s->full = 0;
    else return;
    if (s == active) con_switch(s->number);
    changed(w);
}

/* ---------------------------------------------------------------- programs come and go */

/* The program in the foreground is the last one in the chain: shell, program, child of the program. */
static void count_programs(struct console *w)
{
    w->stale = 0;
    w->front = NULL;
    w->programs = 0;
    for (struct proc *p = &proctab[1]; p < &proctab[NPROC]; p++) {
        if (p->state == 0 || p->state == PROC_ENDED || p->leader != p || p->console != w->number) continue;
        w->programs++;
        if (!p->background && !has_foreground_child(p) && (w->front == NULL || p->pid > w->front->pid)) w->front = p;
    }
}

/* w->closing of a window that another program has closed. Its manager still paints from the page, so the page
   stays until the manager has asked about the window and heard that it is gone. */
#define UNNOTICED 2

/* The last program of a closing window has ended, so nobody will write into its page any more. */
static void free_when_empty(struct console *w)
{
    count_programs(w);
    if (w->programs || w->coming || w->closing == UNNOTICED) return;
    mem_free(&user_heap, w->page, SYSTEM);
    mem_free(&kernel_heap, (int)w->history, SYSTEM);
    w->page = 0;
    w->manager = NULL;
    w->closing = 0;
}

void win_started(int console)
{
    if (console < NCON) return;
    consoles[console].opener = 0;
    changed(&consoles[console]);
}

/* Reading a program from the disk takes time. Meanwhile (n = 1, afterwards -1) its window may be closed, but the
   page must stay, and the number must not go to another window. */
void win_coming(int console, int n)
{
    struct console *w = &consoles[console];
    if (!IS_WINDOW(w)) return;
    w->coming += n;
    if (w->closing) free_when_empty(w);
}

void win_left(int console)
{
    struct console *w = &consoles[console];
    if (!IS_WINDOW(w)) return;
    if (w->closing) free_when_empty(w);
    else changed(w);
}

/* ---------------------------------------------------------------- opening and closing */

static void shut(struct console *w, int closing)
{
    struct console *s = &consoles[w->screen];
    if (s->focus == w->number) s->focus = 0;
    if (s->full == w->number) {
        s->full = 0;
        if (s == active) con_switch(s->number);
    }
    w->closing = closing;
    for (struct proc *p = &proctab[1]; p < &proctab[NPROC]; p++) {
        if (p->state && p->state != PROC_ENDED && p->console == w->number) proc_kill(p);
    }
    free_when_empty(w);
}

static void noticed(struct console *w)
{
    if (w->manager == this_program && w->closing == UNNOTICED) {
        w->closing = 1;
        free_when_empty(w);
    }
}

/* Closes a window for the program that has opened it. The manager will find that it is gone. */
static void take_back(struct console *w)
{
    struct console *s = &consoles[w->screen];
    shut(w, UNNOTICED);
    s->got_change = 1;
    tell(s);
}

/* A program ends. Windows that it has opened, but in which nothing was ever started, are of no use to anybody. */
void win_opener_ends(int pid)
{
    for (struct console *w = &consoles[NCON]; w < &consoles[NCON + NWIN]; w++) {
        if (w->page && !w->closing && w->opener == pid) take_back(w);
    }
}

/* Called when a process ends, before anything else. If it was a manager, its windows go with it. */
void win_manager_ends(void)
{
    if (this_program->uses < USES_WINDOWS) return;
    this_program->uses -= USES_WINDOWS;
    for (struct console *w = &consoles[NCON]; w < &consoles[NCON + NWIN]; w++) {
        if (w->manager == this_program && !w->closing) shut(w, 1);
        noticed(w);
    }
    struct console *s = &consoles[current->console];
    s->manager = NULL;
    s->focus = s->held = s->own_count = 0;
    s->got_mouse = s->got_change = s->got_writing = 0;
    con_rescue(s);
    con_clear(s);
}

static void set_up(struct console *w, struct console *s, int page, int history, int cols, int rows)
{
    int number = w->number;
    kfill(w, 0, sizeof(struct console) / 2);
    w->number = number;
    w->page = page;
    w->history = (char *)history;
    w->cols = cols;
    w->rows = rows;
    w->attr = DEFAULT_ATTR;
    w->screen = s->number;
    w->manager = s->manager;
    w->first = NEVER;
    w->last = -1;
    con_clear(w);
}

static int bad_size(int cols, int rows)
{
    return cols < 1 || cols > STRIDE || rows < 1 || rows > PAGE_SIZE / 2 / STRIDE;
}

/* The first call from a screen makes the process its window manager. A program inside a window may open another
   window for a program it is going to start; the manager finds it and takes it over. */
int win_open(int cols, int rows)
{
    struct console *here = &consoles[current->console];
    struct console *s = screen_of(here);
    if (bad_size(cols, rows)) return E_INVALID;
    if (!IS_WINDOW(here) && s->manager && s->manager != this_program) return E_DENIED;
    if (s->manager == NULL && current->background) return E_DENIED;     /* the shell reads the keys of this screen */
    struct console *w = &consoles[NCON];
    while (w < &consoles[NCON + NWIN] && w->page) w++;
    if (w == &consoles[NCON + NWIN]) return E_MANYOPEN;
    int page = mem_alloc(&user_heap, PAGE_SIZE, SYSTEM);
    int history = mem_alloc(&kernel_heap, HISTORY * (LINEMAX + 1), SYSTEM);
    if (page == 0 || history == 0) {
        if (page) mem_free(&user_heap, page, SYSTEM);
        if (history) mem_free(&kernel_heap, history, SYSTEM);
        return E_NOMEM;
    }
    if (s->manager == NULL) {
        s->manager = this_program;
        s->output_at = NEVER;
        s->last_look = ticks - FRAME;
        this_program->uses += USES_WINDOWS;
    }
    set_up(w, s, page, history, cols, rows);
    w->opener = this_program->pid;
    changed(w);
    return w->number;
}

/* For the manager, and for the program that has opened the window, as long as nothing was started in it. */
int win_close(int n)
{
    struct console *w = my_window(n);
    if (w) {
        shut(w, 1);
        return 0;
    }
    if (n < NCON || n >= NCON + NWIN) return E_NOTFOUND;
    w = &consoles[n];
    noticed(w);
    if (w->page == 0 || w->closing || w->opener != this_program->pid) return E_NOTFOUND;
    take_back(w);
    return 0;
}

/* May the running process start a program in this window? The manager may, and so may its programs. */
int win_may_start(int console)
{
    if (console < NCON) return 0;
    struct console *w = &consoles[console];
    return w->page && !w->closing && w->manager == screen_of(&consoles[current->console])->manager;
}

/* ---------------------------------------------------------------- the other calls of a manager */

/* When the last row with the cursor would get lost, printed text moves up. A program with a screen of its own
   would not know about that, so its page stays as it is. */
int win_size(int n, int cols, int rows)
{
    struct console *w = my_window(n);
    if (w == NULL) return E_NOTFOUND;
    if (bad_size(cols, rows)) return E_INVALID;
    if (w->stale) count_programs(w);
    int below = w->row - (rows - 1);
    if (below > 0 && !(w->front && w->front->uses >= USES_MOUSE)) {
        con_scroll(w, 0, w->rows - 1, below);
        w->line_row -= below;
    }
    w->cols = cols;
    w->rows = rows;
    con_goto(w, w->col, w->row - (below > 0 ? below : 0));
    con_touch(w, 0, rows - 1);
    con_cursor(w);
    con_stir(w);
    return 0;
}

int win_focus(int n, int col, int row)
{
    struct console *s = &consoles[current->console];
    if (s->manager != this_program) return E_DENIED;
    if (n != 0) {
        struct console *w = my_window(n);
        if (w == NULL) return E_NOTFOUND;
        w->left = col;
        w->top = row;
    }
    if (s->focus && s->focus != n) {
        consoles[s->focus].held = 0;
        consoles[s->focus].mouse.buttons = 0;
    }
    s->focus = n;
    return 0;
}

int win_keys(int *keys, int count)
{
    struct console *s = &consoles[current->console];
    if (s->manager != this_program) return E_DENIED;
    kcopy(s->own_keys, keys, 2 * count);
    s->own_count = count;
    return 0;
}

/* patience: for how many milliseconds from now the manager does not want to hear that something MAY be new.
   Input for the window ends the patience, because an answer will follow; a negative number keeps it even then. */
int win_info(int n, struct wininfo *info, int patience)
{
    struct console *w = my_window(n);
    if (w == NULL) {
        if (n >= NCON && n < NCON + NWIN) noticed(&consoles[n]);
        return E_NOTFOUND;
    }
    if (w->stale) count_programs(w);
    struct proc *p = w->front;
    info->page = w->page;
    info->cols = w->cols;
    info->rows = w->rows;
    info->col = w->col < w->cols ? w->col : w->cols - 1;
    info->row = w->row;
    info->shape = w->shape;
    info->first = w->first;
    info->last = w->last;
    info->front = p ? p->pid : w->opener ? -1 : 0;
    info->name = p ? p->name : "";
    info->programs = w->programs;
    info->waiting = p && p->state == PROC_SLEEPING && p->channel == (int)w->keys;
    info->fullscreen = p && p->uses >= USES_MOUSE;
    info->graphics = w->graphics;
    w->first = NEVER;
    w->last = -1;
    info->maybe = w->maybe && w->patient_until <= ticks;
    if (info->maybe) {
        w->maybe = 0;
        w->stubborn = patience < 0;
        w->patient_until = ticks + (patience < 0 ? -patience : patience) / 10;
    }
    else if (w->maybe) output_from(&consoles[w->screen], w->patient_until);
    return 0;
}
