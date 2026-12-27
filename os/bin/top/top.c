/* TOP - the running programs, live.   TOP [/seconds]
   The kernel counts for every program the ticks (hundredths of a second) in which it had the processor. The difference
   between two looks, divided by the time between them, is its share. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <tools.h>
#include <conio.h>

#define MOST  27                           /* lines in the table of the kernel */
#define FIRST 5                            /* the row of the first program */
#define NAME  17

#define BACK   ATTR(GREY, BLACK)
#define TITLE  ATTR(BLACK, CYAN)
#define HEADS  ATTR(YELLOW, BLACK)
#define CHOSEN ATTR(BLACK, GREY)
#define ALARM  ATTR(WHITE, RED)

struct program {
    int  pid;
    int  console;
    int  state;
    int  base;
    int  size;
    int  ticks;
    int  share;                            /* in thousandths of the processor */
    char name[NAME];
};

static struct program now[MOST];
static struct program before[MOST];
static int count;
static int before_count;
static int looked_at;                      /* milliseconds, when `now` was taken; 0 at first */
static int busy;                           /* thousandths */
static int order = 'C';
static int chosen;                         /* pid */
static int top;                            /* the first line on the screen */
static int seconds = 1;
static char note[81];

static char *state_name(int state)
{
    static char *names[] = { "?", "ready", "running", "sleeping", "waiting", "ended" };
    return names[state >= PROC_READY && state <= PROC_ENDED ? state : 0];
}

static int compare(const void *a, const void *b)
{
    struct program *x = (struct program *)a;
    struct program *y = (struct program *)b;
    int result = 0;
    if (order == 'C') {
        result = (y->pid != 0) <=> (x->pid != 0);          /* IDLE last: it is no work */
        result = result ? result : y->share <=> x->share;
        result = result ? result : y->ticks <=> x->ticks;
    } else if (order == 'M') {
        result = y->size <=> x->size;
    }
    return result ? result : x->pid <=> y->pid;
}

static void look(void)
{
    struct procinfo p;
    int time = dos_millis();
    int passed = (time - looked_at) / 10;
    memcpy(before, now, sizeof(now));
    before_count = count;
    count = 0;
    busy = 0;
    for (int i = 0; count < MOST && dos_procinfo(i, &p) > 0; i++) {
        struct program *q = &now[count++];
        q->pid = p.pid;
        q->console = p.console;
        q->state = p.state;
        q->base = p.base;
        q->size = p.size;
        q->ticks = p.ticks;
        q->share = 0;
        strlcpy(q->name, p.name, NAME);
        for (int k = 0; k < before_count && looked_at && passed > 0; k++) {
            if (before[k].pid == q->pid && q->ticks >= before[k].ticks) {
                q->share = (q->ticks - before[k].ticks) * 1000 / passed;
                q->share = q->share > 1000 ? 1000 : q->share;
            }
        }
        busy += q->pid ? q->share : 0;
    }
    busy = busy > 1000 ? 1000 : busy;
    looked_at = time ? time : 1;
    qsort(now, count, sizeof(struct program), compare);
}

static int place_of(int pid)
{
    for (int i = 0; i < count; i++) {
        if (now[i].pid == pid) {
            return i;
        }
    }
    return -1;
}

/* A bar of a third of the screen. Each cell has three steps. */
static void bar(int row, const char *label, int part, const char *text, int color)
{
    int width = con.cols / 3;
    int steps = (part * width * 3 + 500) / 1000;
    con_field(0, row, con.cols, "", BACK);
    con_text(1, row, label, BACK);
    for (int i = 0; i < width; i++, steps -= 3) {
        con_put(12 + i, row, steps >= 3 ? '\u{2588}' : steps == 2 ? '\u{2593}' : steps == 1 ? '\u{2592}' : '\u{2591}',
                ATTR(color, BLACK));
    }
    con_text(13 + width, row, text, BACK);
}

static int color_of(int part)
{
    return part > 900 ? RED : part > 600 ? YELLOW : GREEN;
}

static void draw(void)
{
    char text[81];
    struct datetime t;
    struct meminfo m;
    int up = dos_millis() / 1000;
    int rows = con.rows - FIRST - 2;
    int at = place_of(chosen);
    dos_gettime(&t);
    dos_meminfo(&m);
    snprintf(text, sizeof(text), " TOP   %02d:%02d:%02d    on for %d:%02d:%02d    %d programs", t.hour, t.minute, t.second,
             up / 3600, up / 60 % 60, up % 60, count);
    con_field(0, 0, con.cols, text, TITLE);
    snprintf(text, sizeof(text), "%3d%%", (busy + 5) / 10);
    bar(1, "Processor", busy, text, color_of(busy));
    snprintf(text, sizeof(text), "%3d%% of %d K, %d K free", (m.total - m.free) / (m.total / 100), m.total / 1000, m.free / 1000);
    bar(2, "Memory", (m.total - m.free) / (m.total / 1000), text, color_of((m.total - m.free) / (m.total / 1000)));
    con_field(0, 3, con.cols, "", BACK);
    con_field(0, 4, con.cols, "  Pid Screen State       CPU %   Memory   CPU time  Name", HEADS);
    if (at < 0) {
        at = 0;
        chosen = now[0].pid;
    }
    top = at < top ? at : at >= top + rows ? at - rows + 1 : top;
    top = top + rows > count ? count > rows ? count - rows : 0 : top;
    for (int i = 0; i < rows; i++) {
        struct program *p = &now[top + i];
        text[0] = 0;
        if (top + i < count) {
            snprintf(text, sizeof(text), "%5d %6d %-9s %3d.%d %8d %7d.%02d  %s", p->pid, p->console + 1, state_name(p->state),
                     p->share / 10, p->share % 10, p->size, p->ticks / 100, p->ticks % 100, p->name);
        }
        con_field(0, FIRST + i, con.cols, text, top + i == at ? CHOSEN : BACK);
    }
    con_field(0, con.rows - 2, con.cols, note, note[0] ? ALARM : BACK);
    con_field(0, con.rows - 1, con.cols, " \u{2191}\u{2193} choose  K end it  C busiest  M largest  N number  F1 help  Esc leave", TITLE);
}

static void end_program(void)
{
    int at = place_of(chosen);
    struct program *p = &now[at < 0 ? 0 : at];
    int c;
    int result;
    if (p->base == 0) {
        snprintf(note, sizeof(note), " %s belongs to the system", p->name);
        return;
    }
    snprintf(note, sizeof(note), " End %s (%d)? What it has not saved is lost. Y/N", p->name, p->pid);
    draw();
    c = KEY_CODE(con_key());
    note[0] = 0;
    if (c != 'Y') {
        return;
    }
    result = dos_kill(chosen);
    if (result < 0) {
        snprintf(note, sizeof(note), " %s: %s", p->name, strerror(result));
    }
    dos_sleep(50);
    look();
}

/* Returns 0 when it is time to go. */
static int act(int key)
{
    int at = place_of(chosen);
    int page = con.rows - FIRST - 2;
    note[0] = 0;
    switch (KEY_CODE(key)) {
    case KEY_ESC:
    case 'Q':     return 0;
    case KEY_UP:   at--; break;
    case KEY_DOWN: at++; break;
    case KEY_PGUP: at -= page; break;
    case KEY_PGDN: at += page; break;
    case KEY_HOME: at = 0; break;
    case KEY_END:  at = count - 1; break;
    case KEY_DEL:
    case 'K':      end_program(); return 1;
    case 'C':
        if (HAS_CTRL(key)) {
            return 0;
        }
    case 'M':
    case 'N':
        order = KEY_CODE(key);
        qsort(now, count, sizeof(struct program), compare);
        return 1;
    case KEY_SPACE: look(); return 1;
    case KEY_F1:    tool_helpwindow("TOP"); return 1;
    }
    at = at < 0 ? 0 : at >= count ? count - 1 : at;
    chosen = now[at].pid;
    return 1;
}

int main(int argc, char **argv)
{
    if (help_wanted(argc, argv, "TOP")) {
        return 0;
    }
    if (tool_switches(argc, argv, "#", "TOP") < 0) {
        return 2;
    }
    if (!isatty(1)) {
        fprintf(stderr, "TOP needs a screen. PS prints the list once\n");
        return 2;
    }
    if (tool_has('#') && tool_number > 0) {
        seconds = tool_number > 3600 ? 3600 : tool_number;
    }
    con_open();
    dos_breakmode(0);                      /* Ctrl+C is a key like Esc here, and the screen is left clean */
    dos_cursor(CURSOR_HIDDEN);
    look();
    dos_sleep(200);                        /* a first difference */
    look();
    chosen = now[0].pid;
    for (;;) {
        dos_coninfo(&con);                 /* a window may have another size now */
        draw();
        for (int i = 0; i < seconds * 10 && !con_keyready(); i++) {
            dos_sleep(100);
        }
        if (!con_keyready()) {
            look();
        } else if (!act(con_key())) {
            break;
        }
    }
    con_close();
    return 0;
}
