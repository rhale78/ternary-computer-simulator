/* tasks.c - a list of things to do. Each task has one of three states, which is one trit: - to do, 0 unsure, + done.
   The file is a text with a line for each: the sign, a space, the task. It is saved after every change. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>
#include <gui.h>

#define MOST     500
#define NAME     "Tasks"
#define COLS     66
#define ROWS     20
#define LIST_ROWS 12

enum { LIST = 1, TODO, UNSURE, DONE, RENAME, UP, DOWN, DELETE, SHOW, ALL, ONLY_TODO, ONLY_UNSURE, ONLY_DONE, LABEL, FIELD, ADD,
       COUNTS, BAR };
enum { M_NAME = 1, M_UP, M_DOWN, M_DELETE, M_CLEAN = 6, M_LEAVE = 8, M_HELP = 10 };

static const char menu[] =
    "Ta&sks\n &Change the text\tF2\n Move &up\tCtrl+U\n Move &down\tCtrl+D\n De&lete\tCtrl+L\n -\n"
    " &Remove all that are done\n -\n L&eave\n&Help\n &Help\tF1\n";

struct task { int state; char *text; };

static struct task tasks[MOST];
static int count;
static int rows[MOST];                 /* the task in each row of the list */
static int row_count;
static int chosen = -1;                /* a task, not a row */
static int filter = 2;                 /* a state, or 2 for all */
static char path[PATH_MAX] = "C:\\TASKS.TXT";
static char typed[GUI_MOST_TEXT + 1];
static int window;

static const char *names[] = { "to do", "unsure", "done" };

static void show(void)
{
    int numbers[3] = { 0, 0, 0 };
    int length = 1;
    int row = -1;
    char *lines;
    char *to;
    char say[60];
    for (int i = 0; i < count; i++) {
        numbers[tasks[i].state + 1]++;
        length += strlen(tasks[i].text) + 9;
    }
    lines = malloc(length);
    if (lines == NULL) {
        return;
    }
    to = lines;
    row_count = 0;
    for (int i = 0; i < count; i++) {
        if (filter != 2 && tasks[i].state != filter) {
            continue;
        }
        if (i == chosen) {
            row = row_count;
        }
        rows[row_count++] = i;
        to += sprintf(to, "%s\t%s\n", names[tasks[i].state + 1], tasks[i].text);
    }
    *to = 0;
    if (row < 0 && row_count) {        /* what was chosen is not in the list any more: its neighbour */
        for (row = 0; row < row_count - 1 && rows[row] < chosen; row++) {
        }
    }
    chosen = row < 0 ? -1 : rows[row];
    gui_items(window, LIST, lines);
    gui_value(window, LIST, row);
    free(lines);
    sprintf(say, "%d to do, %d unsure, %d done", numbers[0], numbers[1], numbers[2]);
    gui_text(window, COUNTS, say);
    gui_value(window, BAR, count ? 100 * numbers[2] / count : 0);
    for (int id = TODO; id <= DELETE; id++) {
        gui_enable(window, id, chosen >= 0);
    }
}

static int save(void)
{
    int length = 1;
    int result;
    char *text;
    char *to;
    for (int i = 0; i < count; i++) {
        length += strlen(tasks[i].text) + 3;
    }
    text = malloc(length);
    if (text == NULL) {
        gui_message(NAME, "There is not enough memory to save.", "&OK");
        return 0;
    }
    to = text;
    for (int i = 0; i < count; i++) {
        to += sprintf(to, "%c %s\n", "-0+"[tasks[i].state + 1], tasks[i].text);
    }
    result = gui_save(NAME, path, text, to - text);
    free(text);
    return result;
}

static int add(int state, const char *text)
{
    char *copy;
    while (*text == ' ') {
        text++;
    }
    if (*text == 0) {
        return 0;
    }
    copy = count < MOST ? strdup(text) : NULL;
    if (copy == NULL) {
        gui_message(NAME, "There is no room for more tasks.", "&OK");
        return 0;
    }
    for (char *p = copy; *p; p++) {
        *p = *p < ' ' ? ' ' : *p;
    }
    tasks[count].state = state;
    tasks[count++].text = copy;
    return 1;
}

static int load(void)
{
    char *text;
    char *line;
    if (!path_exists(path)) {
        return 1;
    }
    text = gui_load(NAME, path, 60000, NULL);
    if (text == NULL) {
        return 0;
    }
    for (line = strtok(text, "\r\n"); line; line = strtok(NULL, "\r\n")) {
        int has_sign = strchr("-0+", line[0]) && line[1] == ' ';
        if (!add(!has_sign || line[0] == '-' ? -1 : line[0] == '+', has_sign ? line + 2 : line) && count == MOST) {
            free(text);
            return 0;                  /* saving now would lose the rest of the file */
        }
    }
    free(text);
    return 1;
}

static void changed(void)
{
    show();
    save();
}

static void set_state(int state)
{
    if (chosen >= 0 && tasks[chosen].state != state) {
        tasks[chosen].state = state;
        changed();
    }
}

static void delete(int number)
{
    free(tasks[number].text);
    count--;
    memmove(&tasks[number], &tasks[number + 1], (count - number) * sizeof(struct task));
}

/* Changes places with the next one that is shown. */
static void move(int step)
{
    int row = 0;
    struct task other;
    int with;
    while (row < row_count && rows[row] != chosen) {
        row++;
    }
    row += step;
    if (chosen < 0 || row < 0 || row >= row_count) {
        return;
    }
    with = rows[row];
    other = tasks[with];
    tasks[with] = tasks[chosen];
    tasks[chosen] = other;
    chosen = with;
    changed();
}

static void rename_it(void)
{
    char text[GUI_MOST_TEXT + 1];
    char *copy;
    if (chosen < 0) {
        return;
    }
    strlcpy(text, tasks[chosen].text, sizeof(text));
    if (gui_ask(NAME, "The task:", text, sizeof(text)) == 1 && (copy = strdup(text)) != NULL) {
        free(tasks[chosen].text);
        tasks[chosen].text = copy;
        changed();
    }
}

static void clean(void)
{
    char say[60];
    int done = 0;
    for (int i = 0; i < count; i++) {
        done += tasks[i].state == 1;
    }
    sprintf(say, done == 1 ? "Remove the task that is done?" : "Remove the %d tasks that are done?", done);
    if (done == 0 || gui_message(NAME, say, "&Remove|&Keep") != 0) {
        return;
    }
    for (int i = count - 1; i >= 0; i--) {
        if (tasks[i].state == 1) {
            delete(i);
        }
    }
    changed();
}

static void take_field(void)
{
    if (add(-1, typed)) {
        filter = filter == 2 ? 2 : -1;
        gui_value(window, filter == 2 ? ALL : ONLY_TODO, 1);
        chosen = count - 1;
        changed();
    }
    typed[0] = 0;
    gui_text(window, FIELD, "");
}

static void build(void)
{
    static const char *buttons[] = { "&To do", "&Unsure", "&Done", "&Change\u{2026}", "U&p", "Do&wn", "De&lete" };
    int side = COLS - 14;
    window = gui_window(NAME, COLS, ROWS);
    gui_menu(window, menu);
    gui_control(window, LABEL, GUI_LABEL, 1, 1, 9, 1, "&New task");
    gui_control(window, FIELD, GUI_FIELD, 11, 1, side - 12, 1, "");
    gui_control(window, ADD, GUI_BUTTON, side, 1, 13, 1, "&Add");
    gui_control(window, LIST, GUI_LIST, 1, 3, side - 2, LIST_ROWS + 1, "");
    for (int i = 0; i < 7; i++) {
        gui_control(window, TODO + i, GUI_BUTTON, side, 3 + 2 * i, 13, 1, buttons[i]);
    }
    gui_control(window, SHOW, GUI_LABEL, 1, 17, 5, 1, "Show");
    gui_control(window, ALL, GUI_CHOICE, 7, 17, 8, 1, "all");
    gui_control(window, ONLY_TODO, GUI_CHOICE, 16, 17, 10, 1, names[0]);
    gui_control(window, ONLY_UNSURE, GUI_CHOICE, 27, 17, 11, 1, names[1]);
    gui_control(window, ONLY_DONE, GUI_CHOICE, 39, 17, 9, 1, names[2]);
    gui_value(window, ALL, 1);
    gui_control(window, COUNTS, GUI_LABEL, 1, 19, 40, 1, "");
    gui_control(window, BAR, GUI_BAR, 42, 19, COLS - 43, 1, "");
}

static void take_menu(int line)
{
    switch (line) {
    case M_NAME:   rename_it(); break;
    case M_UP:     move(-1); break;
    case M_DOWN:   move(1); break;
    case M_DELETE:
        if (chosen >= 0) {
            delete(chosen);
            changed();
        }
        break;
    case M_CLEAN:  clean(); break;
    case M_HELP:   gui_help("TASKS"); break;
    }
}

static void take_click(int id)
{
    switch (id) {
    case ADD:    take_field(); break;
    case TODO:   set_state(-1); break;
    case UNSURE: set_state(0); break;
    case DONE:   set_state(1); break;
    case RENAME: take_menu(M_NAME); break;
    case UP:     take_menu(M_UP); break;
    case DOWN:   take_menu(M_DOWN); break;
    case DELETE: take_menu(M_DELETE); break;
    }
}

int main(int argc, char **argv)
{
    struct gui_event e;
    if (help_wanted(argc, argv, "TASKS")) {
        return 0;
    }
    if (argc > 1) {
        path_full(path, argv[1]);
    }
    if (gui_start() < 0) {
        return 1;
    }
    build();
    if (!load()) {
        gui_end();
        return 1;
    }
    chosen = count ? 0 : -1;
    show();
    while (gui_wait(&e, -1) > 0 && e.kind != GUI_CLOSE && !(e.kind == GUI_MENU && e.a == M_LEAVE)) {
        if (e.kind == GUI_CLICK) {
            take_click(e.id);
        } else if (e.kind == GUI_MENU) {
            take_menu(e.a);
        } else if (e.kind == GUI_CHANGE && e.id == FIELD) {
            strcpy(typed, e.text);
        } else if (e.kind == GUI_CHANGE && e.id == LIST && e.a >= 0 && e.a < row_count) {
            chosen = rows[e.a];
        } else if (e.kind == GUI_CHANGE && e.id >= ALL && e.id <= ONLY_DONE && e.a) {
            filter = e.id == ALL ? 2 : e.id - ONLY_UNSURE;
            show();
        } else if (e.kind == GUI_TAKEN && chosen >= 0) {
            set_state(tasks[chosen].state == 1 ? -1 : tasks[chosen].state + 1);
        } else if (e.kind == GUI_KEY && KEY_CODE(e.a) == KEY_ENTER && e.id == FIELD) {
            take_field();
        } else if (e.kind == GUI_KEY && KEY_CODE(e.a) == KEY_DEL && e.id == LIST) {
            take_menu(M_DELETE);
        }
    }
    gui_end();
    return 0;
}
