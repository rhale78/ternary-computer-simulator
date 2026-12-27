/* system.c - what the machine is doing: memory, running programs, version. */
#include "win.h"

#define MOST_SHOWN 27

enum { Y_LIST, Y_NAME, Y_STATE, Y_PID, Y_SCREEN, Y_MEMORY, Y_END, CONTROLS };

static const int tabs[] = { 96, -198, -240, -300 };

static struct window *window;
static struct procinfo shown_programs[MOST_SHOWN];
static char names[MOST_SHOWN][17];
static struct meminfo memory;
static struct control controls[CONTROLS];

static const char *states[] = { "?", "ready", "running", "sleeping", "waiting", "ended" };

static const char *row(struct window *w, int number, int *picture)
{
    static char text[80];
    struct procinfo *p = &shown_programs[number];
    char size[16];
    int state = p->state == PROC_READY ? 1 : p->state == PROC_RUNNING ? 2 : p->state == PROC_SLEEPING ? 3
              : p->state == PROC_WAITING ? 4 : p->state == PROC_ENDED ? 5 : 0;
    number_text(size, p->size);
    snprintf(text, sizeof(text), "%s\t%s\t%d\t%d\t%s", names[number], states[state], p->pid, p->console + 1, size);
    return text;
}

static void look(struct window *w)
{
    struct control *list = &controls[Y_LIST];
    int pid = list->value >= 0 ? shown_programs[list->value].pid : 0;
    int before = list->count;
    int free = memory.free;
    static struct procinfo old[MOST_SHOWN];
    memcpy(old, shown_programs, sizeof(old));
    list->count = 0;
    while (list->count < MOST_SHOWN && dos_procinfo(list->count, &shown_programs[list->count]) > 0) {
        struct procinfo *p = &shown_programs[list->count];
        strlcpy(names[list->count], p->name, 17);
        p->ticks = 0;                  /* changes all the time and is not shown */
        p->name = NULL;
        list->count++;
    }
    list->value = -1;
    for (int i = 0; i < list->count; i++) {
        if (shown_programs[i].pid == pid) {
            list->value = i;
        }
    }
    dos_meminfo(&memory);
    if (list->count != before || memcmp(old, shown_programs, list->count * sizeof(struct procinfo)) != 0) {
        control_changed(w, list);
    }
    if (memory.free != free) {
        window_part(w, 0, 44, w->width, 44);
    }
    window_part(w, 180, 24, w->width - 180, 14);
}

static void paint_all(struct window *w)
{
    char text[90];
    char used[16];
    char total[16];
    char largest[16];
    int version[2];
    int seconds = dos_millis() / 1000;
    int part = memory.total > 0 ? (memory.total - memory.free) / (memory.total / 318) : 0;
    dos_version(version);
    d_picture(12, 9, &win_icons[I_SYSTEM]);
    snprintf(text, sizeof(text), "TernDOS %d.%d on a TERN-1", version[0], version[1]);
    d_bold(57, 10, text, C_INK);
    d_text(57, 25, "T18 processor, 18 trits", C_INK);
    snprintf(text, sizeof(text), "running for %d:%02d:%02d", seconds / 3600, seconds / 60 % 60, seconds % 60);
    d_text(210, 25, text, C_INK);
    number_text(used, memory.total - memory.free);
    number_text(total, memory.total);
    number_text(largest, memory.largest);
    d_box(12, 48, 321, 14, C_INK);
    d_fill(13, 49, 319, 12, C_LIGHT);
    d_fill(13, 49, part, 12, C_TITLE);
    snprintf(text, sizeof(text), "%s of %s trytes in use, %s free in one piece", used, total, largest);
    d_text(12, 67, text, C_INK);
}

static void end_program(struct window *w)
{
    int number = controls[Y_LIST].value;
    char text[100];
    char name[17];
    int pid;
    int result;
    if (number < 0) {
        return;
    }
    if (shown_programs[number].pid == dos_getpid()) {
        leave();
        return;
    }
    pid = shown_programs[number].pid;      /* the list may move while the question is open */
    strlcpy(name, names[number], sizeof(name));
    snprintf(text, sizeof(text), "End %s? What it has not saved is lost.", name);
    if (message(I_WARNING, "System", text, "&End it|&Keep it") != 0) {
        return;
    }
    result = dos_kill(pid);                /* a pid is not used again soon, so nothing else can be hit */
    if (result < 0) {
        problem(name, result);
    }
}

static int system_run(struct window *w, int what, int a, int b)
{
    switch (what) {
    case W_PAINT:
        paint_all(w);
        break;
    case W_TIMER:
        look(w);
        w->timer = dos_millis() + 1000;
        break;
    case W_COMMAND:
        if (a == Y_END) {
            end_program(w);
        }
        break;
    case W_GONE:
        window = NULL;
        break;
    }
    return 0;
}

static void put(int id, int kind, char *text, int x, int y, int width, int height)
{
    struct control *c = &controls[id];
    memset(c, 0, sizeof(struct control));
    c->kind = kind;
    c->id = id;
    c->text = text;
    c->x = x;
    c->y = y;
    c->width = width;
    c->height = height;
}

void system_open(void)
{
    if (window) {
        window_raise(window);
        return;
    }
    put(Y_LIST, C_LIST, NULL, 12, 105, 321, 130);
    put(Y_NAME, C_LABEL, "Program", 16, 90, 60, LINE);
    put(Y_STATE, C_LABEL, "State", 108, 90, 60, LINE);
    put(Y_PID, C_LABEL, "Pid", 193, 90, 30, LINE);
    put(Y_SCREEN, C_LABEL, "Screen", 218, 90, 40, LINE);
    put(Y_MEMORY, C_LABEL, "Trytes", 280, 90, 40, LINE);
    put(Y_END, C_BUTTON, "&End program", 237, 245, 96, 22);
    controls[Y_LIST].row = row;
    controls[Y_LIST].tabs = tabs;
    controls[Y_LIST].value = -1;
    window = window_open("System", I_SYSTEM, 0, 345, 279, system_run, NULL);
    if (window) {
        look(window);
        controls[Y_LIST].value = 0;
        window_controls(window, controls, CONTROLS);
        window->timer = dos_millis() + 1000;
    }
}
