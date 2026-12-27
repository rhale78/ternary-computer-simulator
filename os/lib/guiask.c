/* guiask.c - questions for programs with windows: a message, a line of text, a file. They are ordinary windows; WIN and
   guitext.c only see to it that the other windows of the program wait. */
#include <string.h>
#include <stdlib.h>
#include <stdio.h>
#include <dos.h>
#include <gui.h>

int __gui_wait_in(int window, struct gui_event *e);
int __gui_above(int window);

#define WIDE  54                       /* letters in a line of a message */
#define LINES 14

/* The next line of a text: copies what fits, returns where the rest begins, or NULL at the end. */
static const char *next_line(const char *text, char *line)
{
    int length = 0;
    int space = 0;
    while (text[length] && text[length] != '\n' && length <= WIDE) {
        if (text[length] == ' ') {
            space = length;
        }
        length++;
    }
    if (length > WIDE) {
        length = space ? space : WIDE;
    }
    memcpy(line, text, length);
    line[length] = 0;
    text += length;
    if (*text == ' ' || *text == '\n') {
        text++;
        return text;
    }
    return *text ? text : NULL;
}

int gui_message(const char *title, const char *text, const char *buttons)
{
    char line[WIDE + 1];
    char names[80];
    char *label = names;
    struct gui_event e;
    const char *rest = text;
    int lines = 0;
    int width = strlen(title) + 8;
    int wide = 0;                      /* of all buttons */
    int count = 1;
    int answer = -1;
    int window;
    int x;
    while (rest && lines < LINES) {
        rest = next_line(rest, line);
        width = (int)strlen(line) > width ? strlen(line) : width;
        lines++;
    }
    strlcpy(names, buttons && *buttons ? buttons : "&OK", sizeof(names));
    for (char *p = names; *p; p++) {
        count += *p == '|';
    }
    wide = strlen(names) + 5 * count;
    width = wide > width ? wide : width;
    window = gui_window(title, width + 4, lines + 4);
    if (window < 0) {
        return window;
    }
    x = (width + 4 - wide) / 2 + 1;
    for (int i = 0; i < count; i++) {
        char *end = strchr(label, '|');
        int cols;
        if (end) {
            *end = 0;
        }
        cols = strlen(label) + 4;
        gui_control(window, i, GUI_BUTTON, x, lines + 2, cols, 1, label);
        x += cols + 2;
        label = end ? end + 1 : label;
    }
    rest = text;                       /* last, so that whoever reads the question can answer it */
    for (int i = 0; i < lines; i++) {
        rest = next_line(rest, line);
        gui_control(window, 100 + i, GUI_LABEL, 2, 1 + i, width, 1, line);
    }
    __gui_above(window);
    while (answer < 0) {
        int result = __gui_wait_in(window, &e);
        if (result < 0) {
            answer = result;
            break;
        }
        if (e.kind == GUI_CLICK) {
            answer = e.id;
        } else if (e.kind == GUI_CLOSE || e.kind == GUI_KEY && KEY_CODE(e.a) == KEY_ESC) {
            answer = count - 1;
        }
    }
    gui_close(window);
    return answer;
}

/* --- a line of text ------------------------------------------------------------------------------------------------------- */

enum { A_TEXT = 1, A_FIELD, A_OK, A_CANCEL };

int gui_ask(const char *title, const char *text, char *answer, int size)
{
    struct gui_event e;
    char typed[GUI_MOST_TEXT + 1];
    int width = strlen(text) + 4 < 48 ? 48 : strlen(text) + 4;
    int window = gui_window(title, width, 6);
    int result = -1;
    if (window < 0) {
        return window;
    }
    strlcpy(typed, answer, sizeof(typed));
    gui_control(window, A_TEXT, GUI_LABEL, 2, 1, width - 4, 1, text);
    gui_control(window, A_FIELD, GUI_FIELD, 2, 2, width - 4, 1, typed);
    gui_control(window, A_OK, GUI_BUTTON, width - 26, 4, 11, 1, "&OK");
    gui_control(window, A_CANCEL, GUI_BUTTON, width - 13, 4, 11, 1, "&Cancel");
    __gui_above(window);
    while (result < 0) {
        int happened = __gui_wait_in(window, &e);
        if (happened < 0) {
            result = 0;
        } else if (e.kind == GUI_CHANGE) {
            strlcpy(typed, e.text, sizeof(typed));
        } else if (e.kind == GUI_CLICK) {
            result = e.id == A_OK;
        } else if (e.kind == GUI_CLOSE || e.kind == GUI_KEY && KEY_CODE(e.a) == KEY_ESC) {
            result = 0;
        } else if (e.kind == GUI_KEY && KEY_CODE(e.a) == KEY_ENTER) {
            result = 1;
        }
    }
    gui_close(window);
    if (result == 0 || typed[0] == 0) {
        return 0;
    }
    strlcpy(answer, typed, size);
    return 1;
}

/* --- a file ------------------------------------------------------------------------------------------------------------------ */

enum { F_FOLDER = 1, F_LIST, F_UP, F_C, F_H, F_LABEL, F_NAME, F_OK, F_CANCEL };

#define MOST_FILES 300

struct files {
    int window;
    int count;
    char folder[PATH_MAX];
    char pattern[34];
    char names[MOST_FILES][18];        /* a folder begins with \ */
};

static int by_name(const void *a, const void *b)
{
    int first = *(char *)a == '\\';
    int second = *(char *)b == '\\';
    return first != second ? second - first : stricmp((char *)a, (char *)b);
}

/* "*.PIC;*.BMP" stands for the files of both kinds. */
static int matches(const char *patterns, const char *name)
{
    char one[17];
    for (const char *p = patterns; *p; p += *p == ';') {
        int length = strcspn(p, ";");
        strlcpy(one, p, length < 16 ? length + 1 : 17);
        if (path_match(one, name)) {
            return 1;
        }
        p += length;
    }
    return 0;
}

/* Shows a folder; when it cannot be read, says so and leaves everything as it is. */
static void show_folder(struct files *f, const char *folder)
{
    struct find found;
    char all[PATH_MAX + 4];
    char *lines;
    char *to;
    int ok;
    int count = 0;
    if (strlen(folder) + 20 > PATH_MAX) {
        return;
    }
    path_join(all, folder, "*");
    ok = find_first(&found, all);
    if (ok < 0) {
        gui_message("Files", strerror(ok), "&OK");
        return;
    }
    for (; ok > 0 && count < MOST_FILES; ok = find_next(&found)) {
        int is_folder = __trit(found.entry.attr, 0) == 1;
        if (is_folder || matches(f->pattern, found.name)) {
            strcpy(f->names[count], is_folder ? "\\" : "");
            strcat(f->names[count++], found.name);
        }
    }
    f->count = count;
    if (count) {
        qsort(f->names, count, sizeof(f->names[0]), by_name);
    }
    if (folder != f->folder) {
        strlcpy(f->folder, folder, PATH_MAX);
    }
    lines = malloc(count * 19 + 1);
    if (lines) {
        to = lines;
        for (int i = 0; i < count; i++) {
            strcpy(to, f->names[i]);
            to += strlen(to);
            *to++ = '\n';
        }
        *to = 0;
        gui_items(f->window, F_LIST, lines);
        gui_value(f->window, F_LIST, -1);
        free(lines);
    }
    gui_text(f->window, F_FOLDER, f->folder);
}

static void go_to(struct files *f, const char *name)
{
    char path[PATH_MAX + 20];
    char full[PATH_MAX];
    if (strlen(f->folder) + strlen(name) + 2 > PATH_MAX) {
        return;
    }
    path_join(path, f->folder, name);
    path_full(full, path);
    if (strlen(full) > 3 && full[strlen(full) - 1] == '\\') {
        full[strlen(full) - 1] = 0;
    }
    show_folder(f, full);
}

/* The field may hold a file, a folder or a pattern. Returns 1 when `path` has the answer. */
static int accepted(struct files *f, char *name, char *path, int saving)
{
    char joined[PATH_MAX + GUI_MOST_TEXT + 2];
    char full[PATH_MAX + 17];
    char text[PATH_MAX + 40];
    if (name[0] == 0) {
        return 0;
    }
    if (path_haswild(name) && !strpbrk(name, "\\/:")) {
        strlcpy(f->pattern, name, sizeof(f->pattern));
        show_folder(f, f->folder);
        gui_text(f->window, F_NAME, name);             /* selected, for the name that comes next */
        return 0;
    }
    if (name[1] == ':') {
        strcpy(joined, name);
    } else {
        path_join(joined, f->folder, name);
    }
    if (strlen(joined) >= PATH_MAX - 17) {
        gui_message("Files", "This path is too long.", "&OK");
        return 0;
    }
    path_full(full, joined);
    if (path_isdir(full)) {
        show_folder(f, full);
        name[0] = 0;
        gui_text(f->window, F_NAME, "");
        return 0;
    }
    if (*path_extension(full) == 0 && strlen(path_name(full)) <= 12 && !path_haswild(path_extension(f->pattern))
        && (saving || !path_exists(full))) {
        if (strlen(full) + strlen(path_extension(f->pattern)) >= PATH_MAX) {
            gui_message("Files", "This path is too long.", "&OK");
            return 0;
        }
        strcat(full, path_extension(f->pattern));
    }
    if (!saving && !path_exists(full)) {
        snprintf(text, sizeof(text), "%s\nis not there.", full);
        gui_message("Files", text, "&OK");
        gui_text(f->window, F_NAME, name);
        return 0;
    }
    if (saving && path_exists(full)) {
        snprintf(text, sizeof(text), "%s\nis there already. Replace it?", full);
        if (gui_message("Files", text, "&Replace|&Keep") != 0) {
            gui_text(f->window, F_NAME, name);         /* selected, so another name can be typed at once */
            return 0;
        }
    }
    strcpy(path, full);
    return 1;
}

static void put_name(int window, const char *name)
{
    gui_control(window, F_LABEL, GUI_LABEL, 2, 13, 6, 1, "&Name");
    gui_control(window, F_NAME, GUI_FIELD, 8, 13, 30, 1, name);
}

int gui_file(const char *title, char *path, const char *pattern, int saving)
{
    struct files *f = calloc(1, sizeof(struct files));
    struct gui_event e;
    char name[GUI_MOST_TEXT + 1];
    char folder[PATH_MAX];
    int result = -1;
    int w;
    if (f == NULL) {
        return E_NOMEM;
    }
    w = f->window = gui_window(title, 56, 17);
    if (w < 0) {
        free(f);
        return w;
    }
    strlcpy(f->pattern, pattern, sizeof(f->pattern));
    strlcpy(name, path_name(path), sizeof(name));
    if (strpbrk(path, "\\:")) {
        path_folder(path, folder);
    } else {
        dos_getcwd(folder);
    }
    if (saving) {
        put_name(w, name);             /* the first control has the keys */
    }
    gui_control(w, F_FOLDER, GUI_LABEL, 2, 1, 52, 1, "");
    gui_control(w, F_LIST, GUI_LIST, 2, 2, 36, 10, "");
    gui_control(w, F_UP, GUI_BUTTON, 40, 2, 14, 1, "&Up");
    gui_control(w, F_C, GUI_BUTTON, 40, 4, 14, 1, "Drive &C:");
    gui_control(w, F_H, GUI_BUTTON, 40, 6, 14, 1, "Drive &H:");
    if (!saving) {
        put_name(w, name);
    }
    gui_control(w, F_OK, GUI_BUTTON, 26, 15, 12, 1, saving ? "&Save" : "&Open");
    gui_control(w, F_CANCEL, GUI_BUTTON, 40, 15, 14, 1, "Cancel");
    __gui_above(w);
    f->folder[0] = 0;
    show_folder(f, strlen(folder) > 3 && folder[strlen(folder) - 1] == '\\' ? (folder[strlen(folder) - 1] = 0, folder) : folder);
    if (f->folder[0] == 0) {
        show_folder(f, "C:\\");
    }
    while (result < 0) {
        int take = 0;
        if (__gui_wait_in(w, &e) < 0 || e.kind == GUI_CLOSE || e.kind == GUI_CLICK && e.id == F_CANCEL
            || e.kind == GUI_KEY && KEY_CODE(e.a) == KEY_ESC) {
            result = 0;
            break;
        }
        if (e.kind == GUI_CHANGE && e.id == F_NAME) {
            strlcpy(name, e.text, sizeof(name));
        } else if (e.id == F_LIST && e.a >= 0 && e.a < f->count && (e.kind == GUI_CHANGE || e.kind == GUI_TAKEN)) {
            char *chosen = f->names[e.a];
            if (chosen[0] != '\\') {
                strcpy(name, chosen);
                gui_text(w, F_NAME, name);
                take = e.kind == GUI_TAKEN;
            } else if (e.kind == GUI_TAKEN) {
                go_to(f, chosen + 1);
            }
        } else if (e.kind == GUI_CLICK && e.id == F_UP || e.kind == GUI_KEY && KEY_CODE(e.a) == KEY_BACKSPACE) {
            go_to(f, "..");
        } else if (e.kind == GUI_CLICK && (e.id == F_C || e.id == F_H)) {
            show_folder(f, e.id == F_C ? "C:\\" : "H:\\");
        } else if (e.kind == GUI_CLICK && e.id == F_OK || e.kind == GUI_KEY && KEY_CODE(e.a) == KEY_ENTER) {
            take = 1;
        }
        if (take && accepted(f, name, path, saving)) {
            result = 1;
        }
    }
    gui_close(w);
    free(f);
    return result;
}
