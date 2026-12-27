/* files.c - the file manager. Several can be open, so everything that belongs to one is in a struct of its own. */
#include "win.h"

enum { F_C, F_H, F_UP, F_FOLDER, F_NAMES, F_SIZES, F_DATES, F_LIST, CONTROLS };

#define HEAD   45                      /* height of what is above the list */
#define STATUS 18

struct files {
    char folder[PATH_MAX];
    struct item *items;
    char status[60];
    struct control controls[CONTROLS];
};

static char carried[PATH_MAX];         /* the file that was copied or cut, waiting to be pasted */
static int cutting;

enum { M_OPEN = 100, M_TEXT, M_COPY, M_CUT, M_PASTE, M_RENAME, M_DELETE, M_FOLDER, M_READ_ONLY, M_AGAIN, M_NEW, M_CLOSE };

static const struct entry file_entries[] = {
    { "&Open", "Enter", 0, M_OPEN },
    { "Open as &text", "Ctrl+E", KEYS('E', MOD_CTRL), M_TEXT },
    { "-", NULL, 0, 0 },
    { "&Rename\u{2026}", "F2", KEYS(KEY_F1 + 1, 0), M_RENAME },
    { "&Delete\u{2026}", "Del", KEYS(KEY_DEL, 0), M_DELETE },
    { "Read &only", NULL, 0, M_READ_ONLY },
    { "-", NULL, 0, 0 },
    { "&New folder\u{2026}", "F7", KEYS(KEY_F1 + 6, 0), M_FOLDER },
    { "&Close", "Alt+F12", 0, M_CLOSE },
    { NULL, NULL, 0, 0 }
};
static const struct entry edit_entries[] = {
    { "&Copy the file", "Ctrl+C", KEYS('C', MOD_CTRL), M_COPY },
    { "C&ut the file", "Ctrl+X", KEYS('X', MOD_CTRL), M_CUT },
    { "&Paste it here", "Ctrl+V", KEYS('V', MOD_CTRL), M_PASTE },
    { NULL, NULL, 0, 0 }
};
static const struct entry view_entries[] = {
    { "&Read again", "F5", KEYS(KEY_F1 + 4, 0), M_AGAIN },
    { "&Second window", NULL, 0, M_NEW },
    { NULL, NULL, 0, 0 }
};
static const struct menu menus[] = {
    { "&File", file_entries }, { "&Edit", edit_entries }, { "&View", view_entries }, { NULL, NULL }
};

static const int tabs[] = { -204, 216 };       /* the size ends there, the date begins here */

/* --- the list ------------------------------------------------------------------------------------------------------ */

static const char *row(struct window *w, int number, int *picture)
{
    static char text[60];
    char size[16];
    struct item *it = &((struct files *)w->data)->items[number];
    const char *extension = path_extension(it->name);
    if (it->folder) {
        *picture = it->folder == 2 ? S_UP : S_FOLDER;
        return it->name;
    }
    *picture = stricmp(extension, ".EXE") == 0 || stricmp(extension, ".BAT") == 0 ? S_PROGRAM
             : stricmp(extension, ".PIC") == 0 || stricmp(extension, ".BMP") == 0 || stricmp(extension, ".PNG") == 0
               || stricmp(extension, ".GIF") == 0 ? S_PICTURE
             : stricmp(extension, ".SYM") == 0 || stricmp(extension, ".OBJ") == 0 || stricmp(extension, ".DAT") == 0 ? S_DATA : S_TEXT;
    number_text(size, it->size);
    snprintf(text, sizeof(text), "%s\t%s\t%d-%02d-%02d  %02d:%02d", it->name, size, it->date / 10000, it->date / 100 % 100,
             it->date % 100, it->time / 10000, it->time / 100 % 100);
    return text;
}

static void count_up(struct files *f, int count)
{
    struct diskinfo disk;
    char used[16];
    char left[16];
    int files = 0;
    int size = 0;
    for (int i = 0; i < count; i++) {
        if (!f->items[i].folder) {
            files++;
            size += f->items[i].size;
        }
    }
    number_text(used, size);
    snprintf(f->status, sizeof(f->status), "%d %s, %s trytes", files, files == 1 ? "file" : "files", used);
    if (dos_diskinfo(f->folder[0], &disk) >= 0) {
        number_text(left, disk.free * 729);
        snprintf(f->status + strlen(f->status), sizeof(f->status) - strlen(f->status), "    %s free", left);
    }
}

/* Reads a folder and shows it. `select` is a name that shall be chosen, or NULL. Returns 0, or an error and all stays. */
static int show(struct window *w, const char *folder, const char *select)
{
    struct files *f = w->data;
    struct control *list = &f->controls[F_LIST];
    struct item *items;
    char name[17];
    char title[60];
    int before = list->value;
    int count = folder_read(folder, "*", &items);
    if (count < 0) {
        return count;
    }
    strlcpy(name, select ? select : "", sizeof(name));
    if (folder != f->folder) {
        strlcpy(f->folder, folder, PATH_MAX);
        before = 0;
        list->top = 0;
    }
    free(f->items);
    f->items = items;
    list->count = count;
    list->value = -1;
    for (int i = 0; i < count; i++) {
        if (stricmp(items[i].name, name) == 0) {
            before = i;
        }
    }
    if (count) {
        list_show(w, list, before < 0 ? 0 : before);
    }
    count_up(f, count);
    snprintf(title, sizeof(title), "Files: %s", f->folder);
    window_title(w, title);
    window_changed(w);
    return 0;
}

static void go(struct window *w, const char *folder, const char *select)
{
    int result;
    pointer_shape(P_BUSY);
    result = show(w, folder, select);
    pointer_shape(P_ARROW);
    if (result < 0) {
        problem(folder, result);
    }
}

static struct item *current(struct window *w)
{
    struct files *f = w->data;
    int number = f->controls[F_LIST].value;
    return number >= 0 && number < f->controls[F_LIST].count ? &f->items[number] : NULL;
}

/* The chosen file or folder, but not "..". */
static struct item *chosen(struct window *w, char *path)
{
    struct files *f = w->data;
    struct item *it = current(w);
    if (it == NULL || it->folder == 2) {
        return NULL;
    }
    if (join_path(path, f->folder, it->name) < 0) {
        problem(it->name, E_INVALID);
        return NULL;
    }
    return it;
}

static int files_run(struct window *w, int what, int a, int b);

/* Is this path a file or folder right in this folder? */
static int lies_in(const char *path, const char *folder)
{
    char there[PATH_MAX];
    return path && join_path(there, folder, path_name(path)) == 0 && stricmp(there, path) == 0;
}

void files_again(const char *made)
{
    for (int i = 0; i < MOST_WINDOWS; i++) {
        struct window *w = &windows[i];
        if (w->used && w->run == files_run) {
            struct item *it = current(w);
            char root[4];
            const char *name = lies_in(made, ((struct files *)w->data)->folder) ? path_name(made) : it ? it->name : NULL;
            if (show(w, ((struct files *)w->data)->folder, name) < 0) {
                strlcpy(root, ((struct files *)w->data)->folder, sizeof(root));       /* the folder itself is gone */
                show(w, root, NULL);
            }
        }
    }
}

void files_progress(void)
{
    for (int i = 0; i < MOST_WINDOWS; i++) {
        struct window *w = &windows[i];
        if (w->used && w->run == files_run) {
            window_part(w, 0, w->height - STATUS + 1, w->width, STATUS - 1);
        }
    }
}

/* --- what can be done with a file -------------------------------------------------------------------------------------- */

int is_text(const char *path)
{
    char buffer[243];
    int file = dos_open(path, O_READ);
    int count = file < 0 ? file : dos_read(file, buffer, sizeof(buffer));
    if (file >= 0) {
        dos_close(file);
    }
    for (int i = 0; i < count; i++) {
        if (buffer[i] < 32 && buffer[i] != '\n' && buffer[i] != '\r' && buffer[i] != '\t') {
            return 0;
        }
    }
    return count < 0 ? count : 1;
}

/* Files that belong to a program with windows. Returns 1 when it was started. */
static int open_with_guest(const char *path)
{
    static const char *kinds[] = { ".BMP", "VIEW", ".PNG", "VIEW", ".GIF", "VIEW", ".MUS", "MUSIC", ".LGC", "LOGIC", ".HTM", "WEB", NULL };
    char program[30];
    char *argv[3];
    for (int i = 0; kinds[i]; i += 2) {
        if (stricmp(path_extension(path), kinds[i]) == 0) {
            snprintf(program, sizeof(program), "C:\\BIN\\%s.EXE", kinds[i + 1]);
            argv[0] = (char *)kinds[i + 1];
            argv[1] = (char *)path;
            argv[2] = NULL;
            if (guest_program(program)) {
                guest_start(program, argv);
                return 1;
            }
        }
    }
    return 0;
}

void open_path(const char *path)
{
    const char *extension = path_extension(path);
    char quoted[PATH_MAX + 2];
    int text;
    if (path_isdir(path)) {
        files_open(path);
    } else if (stricmp(extension, ".EXE") == 0) {
        terminal_program(path);
    } else if (stricmp(extension, ".BAT") == 0) {
        snprintf(quoted, sizeof(quoted), "\"%s\"", path);     /* names on drive H may have an & */
        terminal_command(quoted);
    } else if (stricmp(extension, ".PIC") == 0) {
        paint_open(path);
    } else if (!open_with_guest(path)) {
        text = is_text(path);
        if (text > 0) {
            notes_open(path);
        } else if (text < 0) {
            problem(path, text);
        } else {
            message(I_NOTICE, "Open", "This is not a program, not a text and not a picture, so WIN cannot show it.", "&OK");
        }
    }
}

static void open_item(struct window *w)
{
    struct files *f = w->data;
    struct item *it = current(w);
    char path[PATH_MAX];
    char full[PATH_MAX];
    if (it == NULL) {
        return;
    }
    if (it->folder == 2) {
        path_join(path, f->folder, it->name);
    } else if (chosen(w, path) == NULL) {
        return;
    }
    path_full(full, path);
    if (it->folder) {
        char from[17];
        strlcpy(from, it->folder == 2 ? path_name(f->folder) : "", sizeof(from));
        go(w, full, from);             /* going up, the folder that we come from is chosen */
    } else {
        open_path(full);
    }
}

static int bad_name(const char *name)
{
    return strpbrk(name, "\\/:*?") != NULL;
}

static void rename_item(struct window *w)
{
    char from[PATH_MAX];
    char to[PATH_MAX];
    char name[17];
    int result;
    struct item *it = chosen(w, from);
    if (it == NULL) {
        return;
    }
    strcpy(name, it->name);
    if (!ask_text("Rename", "The new name, at most 16 characters:", name, sizeof(name)) || strcmp(name, it->name) == 0) {
        return;
    }
    result = bad_name(name) ? E_INVALID : join_path(to, ((struct files *)w->data)->folder, name);
    if (result >= 0) {
        result = dos_rename(from, to);
    }
    if (result < 0) {
        problem(name, result);
    } else {
        show(w, ((struct files *)w->data)->folder, name);
        files_again(NULL);
    }
}

/* A folder or a large file takes a while: jobs.c does it, and the windows go on. */
static void work_on(int what, int folder, int size, const char *from, const char *to)
{
    if (!job_add(what, folder, size, from, to)) {
        message(I_NOTICE, "Files", "Enough is waiting to be done already. Try it again in a moment.", "&OK");
    }
}

static void delete_item(struct window *w)
{
    char path[PATH_MAX];
    char text[120];
    struct dirent entry;
    struct item *it = chosen(w, path);
    int full;
    int result;
    if (it == NULL) {
        return;
    }
    full = it->folder && dos_readdir(path, 0, &entry) > 0;
    snprintf(text, sizeof(text), full ? "Delete the folder %s and everything in it?" : it->folder ? "Delete the empty folder %s?"
             : "Delete %s?", it->name);
    if (message(I_QUESTION, "Delete", text, "&Delete|&Keep") != 0) {
        return;
    }
    if (it->folder) {
        work_on(J_DELETE, 1, 0, path, "");
        return;
    }
    result = dos_delete(path);
    files_again(NULL);
    if (result < 0) {
        problem(path, result);
    }
}

static void new_folder(struct window *w)
{
    char name[17];
    char path[PATH_MAX];
    int result;
    name[0] = 0;
    if (!ask_text("New folder", "Its name, at most 16 characters:", name, sizeof(name))) {
        return;
    }
    result = bad_name(name) ? E_INVALID : join_path(path, ((struct files *)w->data)->folder, name);
    if (result >= 0) {
        result = dos_mkdir(path);
    }
    if (result < 0) {
        problem(name, result);
    } else {
        show(w, ((struct files *)w->data)->folder, name);
        files_again(NULL);
    }
}

static void read_only(struct window *w)
{
    char path[PATH_MAX];
    struct dirent entry;
    struct item *it = chosen(w, path);
    int result = it ? dos_stat(path, &entry) : 0;
    if (it && result >= 0) {
        result = dos_setattr(path, entry.attr + (it->read_only ? -ATTR_READONLY : ATTR_READONLY));
    }
    if (result < 0) {
        problem(path, result);
    }
    files_again(NULL);
}

/* --- copy and paste ------------------------------------------------------------------------------------------------------- */

static void carry(struct window *w, int cut)
{
    char path[PATH_MAX];
    if (chosen(w, path) && clip_set(path, strlen(path))) {     /* in a text, pasting gives the name */
        strcpy(carried, path);
        cutting = cut;
    }
}

/* When something else was copied since, there is no file to paste. */
static int can_paste(void)
{
    return carried[0] && clip_text && strcmp(clip_text, carried) == 0;
}

static void paste(struct window *w)
{
    struct files *f = w->data;
    char to[PATH_MAX];
    char name[17];
    struct dirent entry;
    int folder;
    int result;
    if (!can_paste()) {
        return;
    }
    folder = path_isdir(carried);
    strlcpy(name, path_name(carried), sizeof(name));
    if (!path_exists(carried)) {
        problem(carried, E_NOTFOUND);
        return;
    }
    if (strlen(f->folder) + 18 > PATH_MAX) {
        problem(f->folder, E_INVALID);
        return;
    }
    path_join(to, f->folder, name);
    while (path_exists(to) || job_makes(to)) {          /* another name, or the old one goes */
        int same = stricmp(to, carried) == 0;
        char text[80];
        if (same && cutting) {
            return;
        }
        if (!same && !folder && !path_isdir(to)) {
            snprintf(text, sizeof(text), "%s is here already.", name);
            result = message(I_QUESTION, "Paste", text, "&Replace|&New name|&Cancel");
            if (result == 0) {
                break;
            }
            if (result != 1) {
                return;
            }
        }
        snprintf(text, sizeof(text), "%s is here already. A name for the %s:", name, cutting ? "one that comes" : "copy");
        if (!ask_text("Paste", text, name, sizeof(name))) {
            return;
        }
        if (bad_name(name)) {
            problem(name, E_INVALID);
            return;
        }
        path_join(to, f->folder, name);
    }
    if (folder && lies_inside(to, carried)) {
        message(I_NOTICE, "Paste", "A folder cannot go into itself.", "&OK");
        return;
    }
    /* On one drive a file is moved by a new name; from drive to drive it is copied, and then the old one goes. */
    if (!cutting || toupper(carried[0]) != toupper(to[0])) {
        work_on(cutting ? J_MOVE : J_COPY, folder, folder || dos_stat(carried, &entry) < 0 ? 0 : entry.size, carried, to);
        if (cutting) {
            carried[0] = 0;
        }
        return;
    }
    result = path_exists(to) ? dos_replace(carried, to) : dos_rename(carried, to);
    if (result >= 0) {
        carried[0] = 0;
    }
    files_again(to);
    if (result < 0) {
        problem(to, result);
    }
}

/* --- the window ------------------------------------------------------------------------------------------------------------- */

static void layout(struct window *w)
{
    struct files *f = w->data;
    struct control *list = &f->controls[F_LIST];
    list->width = w->width;
    list->height = w->height - HEAD - STATUS;
}

static void command(struct window *w, int id, int happened)
{
    struct files *f = w->data;
    char path[PATH_MAX];
    struct item *it;
    switch (id) {
    case F_C: go(w, "C:\\", NULL); break;
    case F_H: go(w, "H:\\", NULL); break;
    case F_UP:
        if (strlen(f->folder) > 3) {
            list_show(w, &f->controls[F_LIST], 0);
            open_item(w);
        }
        break;
    case F_LIST:
        if (happened == TAKEN) {
            open_item(w);
        }
        break;
    case M_OPEN: open_item(w); break;
    case M_TEXT:
        it = chosen(w, path);
        if (it && !it->folder) {
            notes_open(path);
        }
        break;
    case M_COPY:      carry(w, 0); break;
    case M_CUT:       carry(w, 1); break;
    case M_PASTE:     paste(w); break;
    case M_RENAME:    rename_item(w); break;
    case M_DELETE:    delete_item(w); break;
    case M_FOLDER:    new_folder(w); break;
    case M_READ_ONLY: read_only(w); break;
    case M_AGAIN:     files_again(NULL); break;
    case M_NEW:       files_open(f->folder); break;
    case M_CLOSE:     window_close(w); break;
    }
}

static int state(struct window *w, int id)
{
    struct item *it = current(w);
    int real = it && it->folder != 2;
    switch (id) {
    case M_OPEN:      return it ? 0 : -1;
    case M_TEXT:      return real && !it->folder ? 0 : -1;
    case M_COPY:
    case M_CUT:
    case M_RENAME:
    case M_DELETE:    return real ? 0 : -1;
    case M_READ_ONLY: return !real || it->folder ? -1 : it->read_only;
    case M_PASTE:     return can_paste() ? 0 : -1;
    }
    return 0;
}

static int files_run(struct window *w, int what, int a, int b)
{
    struct files *f = w->data;
    char text[60];
    switch (what) {
    case W_PAINT:
        d_text_in(6, w->height - STATUS + 4, w->width - 12, job_text(text, sizeof(text)) ? text : f->status, C_INK);
        break;
    case W_SIZE:
        layout(w);
        break;
    case W_KEY:
        if (KEY_CODE(a) == KEY_BACKSPACE) {
            command(w, F_UP, 0);
            return 1;
        }
        if (KEY_CODE(a) == KEY_ESC && jobs_busy()) {
            jobs_stop();
            files_progress();
            return 1;
        }
        break;
    case W_COMMAND:
        command(w, a, b);
        break;
    case W_STATE:
        return state(w, a);
    case W_GONE:
        free(f->items);
        free(f);
        break;
    }
    return 0;
}

static void put(struct files *f, int id, int kind, char *text, int x, int y, int width, int height)
{
    struct control *c = &f->controls[id];
    c->kind = kind;
    c->id = id;
    c->text = text;
    c->x = x;
    c->y = y;
    c->width = width;
    c->height = height;
}

void files_open(const char *folder)
{
    struct files *f = calloc(1, sizeof(struct files));
    struct window *w;
    int result;
    if (f == NULL) {
        problem("Files", E_NOMEM);
        return;
    }
    put(f, F_C, C_BUTTON, "C:", 6, 5, 36, 20);
    put(f, F_H, C_BUTTON, "H:", 48, 5, 36, 20);
    put(f, F_UP, C_BUTTON, "Up", 90, 5, 48, 20);
    put(f, F_FOLDER, C_LABEL, f->folder, 150, 9, 200, LINE);
    put(f, F_NAMES, C_LABEL, "Name", 24, 31, 60, LINE);
    put(f, F_SIZES, C_LABEL, "Size", 180, 31, 40, LINE);
    put(f, F_DATES, C_LABEL, "Changed", 216, 31, 60, LINE);
    put(f, F_LIST, C_LIST, NULL, 0, HEAD, 0, 0);
    f->controls[F_LIST].row = row;
    f->controls[F_LIST].tabs = tabs;
    f->controls[F_LIST].value = -1;
    w = window_open("Files", I_FILES, F_SIZE, 351, 270, files_run, f);
    if (w == NULL) {
        free(f);
        return;
    }
    w->least_width = 201;
    w->least_height = HEAD + STATUS + 3 * 14 + 4;
    window_menus(w, menus);
    layout(w);
    window_controls(w, f->controls, CONTROLS);
    control_focus(w, F_LIST);
    result = show(w, folder ? folder : "C:\\", NULL);
    if (result < 0) {
        window_drop(w);
        problem(folder, result);
    }
}
