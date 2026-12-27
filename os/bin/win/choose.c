/* choose.c - the box in which the user chooses a file, for opening and for saving. */
#include "win.h"

enum { B_FOLDER, B_LIST, B_UP, B_C, B_H, B_LABEL, B_NAME, B_OK, B_CANCEL, CONTROLS };

struct box {
    char folder[PATH_MAX];
    char name[PATH_MAX];
    char pattern[17];
    int saving;
    struct item *items;
    char *path;                        /* the answer goes here */
    struct control controls[CONTROLS];
};

static char last_folder[PATH_MAX] = "C:\\";    /* where the box was used last */

static const char *row(struct window *w, int number, int *picture)
{
    struct item *it = &((struct box *)w->data)->items[number];
    *picture = it->folder == 2 ? S_UP : it->folder ? S_FOLDER : stricmp(path_extension(it->name), ".PIC") == 0 ? S_PICTURE : S_TEXT;
    return it->name;
}

/* Shows another folder. When it cannot be read the old one stays. */
static void go(struct window *w, const char *folder)
{
    struct box *b = w->data;
    struct control *list = &b->controls[B_LIST];
    struct item *items;
    char came_from[17];
    int count = folder_read(folder, b->pattern, &items);
    if (count < 0) {
        problem(folder, count);
        return;
    }
    strlcpy(came_from, strlen(folder) < strlen(b->folder) ? path_name(b->folder) : "", sizeof(came_from));
    free(b->items);
    b->items = items;
    if (folder != b->folder) {
        strlcpy(b->folder, folder, PATH_MAX);
    }
    list->count = count;
    list->top = 0;
    list->value = -1;
    for (int i = 0; i < count; i++) {
        if (stricmp(items[i].name, came_from) == 0) {
            list_show(w, list, i);
        }
    }
    window_changed(w);
}

static void go_up(struct window *w, const char *name)
{
    char path[PATH_MAX];
    char full[PATH_MAX];
    path_join(path, ((struct box *)w->data)->folder, name);
    path_full(full, path);
    go(w, full);
}

static int may_replace(const char *path)
{
    char text[PATH_MAX + 40];
    if (!path_exists(path)) {
        return 1;
    }
    snprintf(text, sizeof(text), "%s\nis there already. Replace it?", path);
    return message(I_QUESTION, "Replace the file", text, "&Replace|&Keep") == 0;
}

/* What is in the field may be a file, a folder or a pattern such as *.C. */
static void accept(struct window *w)
{
    struct box *b = w->data;
    struct control *field = &b->controls[B_NAME];
    char path[PATH_MAX];
    char full[PATH_MAX];
    if (b->name[0] == 0) {
        return;
    }
    if (path_haswild(b->name) && !strpbrk(b->name, "\\/:")) {
        strlcpy(b->pattern, b->name, sizeof(b->pattern));
        go(w, b->folder);
        return;
    }
    if (b->name[1] == ':') {
        strlcpy(path, b->name, PATH_MAX);
    } else if (strlen(b->folder) + strlen(b->name) + 2 < PATH_MAX) {
        path_join(path, b->folder, b->name);
    } else {
        problem(b->name, E_INVALID);
        return;
    }
    path_full(full, path);
    if (path_isdir(full)) {
        go(w, full);
        field_set(w, field, "");
        return;
    }
    if (b->saving && *path_extension(full) == 0 && strlen(path_name(full)) <= 12
        && strlen(full) + strlen(path_extension(b->pattern)) < PATH_MAX) {
        strcat(full, path_extension(b->pattern));
    }
    if (b->saving ? !may_replace(full) : !path_exists(full)) {
        if (!b->saving) {
            problem(full, E_NOTFOUND);
        }
        field_set(w, field, b->name);  /* chosen as a whole, so another name can be typed at once */
        return;
    }
    strlcpy(b->path, full, PATH_MAX);
    dialog_end(w, 1);
}

static int choose_run(struct window *w, int what, int a, int b)
{
    struct box *box = w->data;
    struct item *it;
    if (what == W_CLOSE || what == W_COMMAND && a == B_CANCEL) {
        dialog_end(w, 0);
        return 1;
    }
    if (what == W_KEY && KEY_CODE(a) == KEY_BACKSPACE) {
        go_up(w, "..");
        return 1;
    }
    if (what != W_COMMAND) {
        return 0;
    }
    switch (a) {
    case B_LIST:
        it = &box->items[box->controls[B_LIST].value];
        if (b == TAKEN && it->folder) {
            go_up(w, it->name);
        } else if (!it->folder) {
            field_set(w, &box->controls[B_NAME], it->name);
            if (b == TAKEN) {
                accept(w);
            }
        }
        break;
    case B_UP: go_up(w, ".."); break;
    case B_C:  go(w, "C:\\"); break;
    case B_H:  go(w, "H:\\"); break;
    case B_OK: accept(w); break;
    }
    return 0;
}

static void put(struct box *b, int id, int kind, char *text, int x, int y, int width, int height)
{
    struct control *c = &b->controls[id];
    c->kind = kind;
    c->id = id;
    c->text = text;
    c->x = x;
    c->y = y;
    c->width = width;
    c->height = height;
}

int choose_file(const char *title, char *path, const char *pattern, int saving)
{
    struct box *b = calloc(1, sizeof(struct box));
    struct window *w;
    int result;
    if (b == NULL) {
        return 0;
    }
    b->saving = saving;
    b->path = path;
    strlcpy(b->pattern, pattern, sizeof(b->pattern));
    strcpy(b->folder, last_folder);
    if (path[0]) {
        path_folder(path, b->folder);
        if (strlen(b->folder) > 3) {
            b->folder[strlen(b->folder) - 1] = 0;
        }
    }
    put(b, B_FOLDER, C_LABEL, b->folder, 12, 11, 210, LINE);
    put(b, B_LIST, C_LIST, NULL, 12, 28, 222, 130);
    put(b, B_UP, C_BUTTON, "&Up", 246, 28, 78, 22);
    put(b, B_C, C_BUTTON, "Drive &C:", 246, 58, 78, 22);
    put(b, B_H, C_BUTTON, "Drive &H:", 246, 88, 78, 22);
    put(b, B_LABEL, C_LABEL, "&Name", 12, 172, 36, LINE);
    put(b, B_NAME, C_FIELD, b->name, 51, 168, 183, 20);
    put(b, B_OK, C_BUTTON, saving ? "&Save" : "&Open", 156, 202, 78, 22);
    put(b, B_CANCEL, C_BUTTON, "Cancel", 246, 202, 78, 22);
    b->controls[B_LIST].row = row;
    b->controls[B_LIST].value = -1;
    b->controls[B_NAME].count = PATH_MAX;
    b->controls[B_OK].value = 1;
    w = window_open(title, I_FILES, F_DIALOG, 336, 236, choose_run, b);
    if (w == NULL) {
        free(b);
        return 0;
    }
    window_controls(w, b->controls, CONTROLS);
    window_center(w);
    go(w, b->folder);
    field_set(w, &b->controls[B_NAME], path_name(path));
    control_focus(w, saving ? B_NAME : B_LIST);
    result = dialog_run(w) == 1;
    strcpy(last_folder, b->folder);
    free(b->items);
    free(b);
    return result;
}
