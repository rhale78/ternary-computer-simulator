/* files.c - the dialogs that ask for a file. */
#include "edit.h"

#define MOST_NAMES 600

struct names {
    char (*name)[18];                  /* room for as many as memory allows */
    int  room;
    int  count;
};

static struct names files;
static struct names folders;
static char folder[PATH_MAX];          /* what the lists show, with a \ at the end */
static char typed[PATH_MAX];
static char shown_folder[60];

static char *file_item(int index)
{
    return files.name[index];
}

static char *folder_item(int index)
{
    return folders.name[index];
}

static void names_room(struct names *n, int most)
{
    n->count = 0;
    while (n->room < most) {
        n->name = malloc(most * 18);
        if (n->name) {
            n->room = most;
            return;
        }
        most /= 3;
        if (most == 0) {
            return;
        }
    }
}

static void add_name(struct names *n, const char *name)
{
    if (n->count < n->room) {
        strlcpy(n->name[n->count++], name, 18);
    }
}

static int compare_names(const void *a, const void *b)
{
    return stricmp(a, b);
}

static struct control controls[] = {
    { D_FIELD, 3, 2, 45, 0, "File &name:", typed, PATH_MAX },
    { D_TEXT, 3, 4, 0, 0, shown_folder },
    { D_LIST, 3, 7, 30, 10, "&Files", NULL, 0, 0, 0, file_item },
    { D_LIST, 37, 7, 24, 10, "&Directories and drives", NULL, 0, 0, 0, folder_item },
    { D_BUTTON, 18, 18, 0, 0, "OK" },
    { D_BUTTON, 34, 18, 0, 0, "Cancel" },
};
#define THE_NAME    0
#define THE_FOLDER  1
#define THE_FILES   2
#define THE_FOLDERS 3
#define THE_OK      4

const char *file_pattern = "*.*";
static char pattern[18];
static int saving;
static int folder_marked;              /* the last thing somebody chose was a line in the list of folders ... */
static char typed_before[PATH_MAX];    /* ... while the field held this */

static void read_folder(void)
{
    struct dirent entry;
    char name[18];
    int fixed;
    int length = strlen(folder);
    names_room(&files, MOST_NAMES);
    names_room(&folders, 120);
    snprintf(shown_folder, sizeof(shown_folder), "In %-54s", length > 52 ? folder + length - 52 : folder);
    if (length > 3) {
        add_name(&folders, "..");
    }
    fixed = folders.count;
    for (int i = 0; folders.room && dos_readdir(folder, i, &entry) > 0; i++) {
        entry_name(&entry, name);
        if (__trit(entry.attr, 0) == 1) {
            strcat(name, "\\");
            add_name(&folders, name);
        } else if (path_match(pattern, name)) {
            add_name(&files, name);
        }
    }
    if (files.count) {
        qsort(files.name, files.count, 18, compare_names);
    }
    if (folders.count > fixed) {
        qsort(folders.name + fixed, folders.count - fixed, 18, compare_names);
    }
    add_name(&folders, "[C:]");
    add_name(&folders, "[H:]");
    controls[THE_FILES].count = files.count;
    controls[THE_FILES].value = -1;
    controls[THE_FILES].at = 0;
    controls[THE_FOLDERS].count = folders.count;
    controls[THE_FOLDERS].value = -1;
    folder_marked = 0;
    controls[THE_FOLDERS].at = 0;
}

static void show_folder(struct dialog *d)
{
    read_folder();
    if (!saving) {
        strcpy(typed, pattern);
    }
    controls[THE_NAME].at = strlen(typed);
    controls[THE_NAME].fresh = 1;
    dialog_paint(d, THE_NAME);
    dialog_paint(d, THE_FOLDER);
    dialog_paint(d, THE_FILES);
    dialog_paint(d, THE_FOLDERS);
    dialog_paint(d, d->focus);
}

/* A folder must end with a backslash, so that names can simply follow. */
static int enter_folder(struct dialog *d, const char *path)
{
    struct dirent entry;
    char next[PATH_MAX];
    int length = strlen(path);
    int result;
    strlcpy(next, path, PATH_MAX - 1);
    if (length == 0 || next[length - 1] != '\\') {
        strcat(next, "\\");
    }
    result = dos_readdir(next, 0, &entry);
    if (result < 0) {
        return complain(path, result);
    }
    strcpy(folder, next);
    show_folder(d);
    return 1;
}

static void list_moved(struct dialog *d, int index)
{
    if (index == THE_FILES && controls[THE_FILES].value >= 0) {
        strcpy(typed, files.name[controls[THE_FILES].value]);
        controls[THE_NAME].at = strlen(typed);
        controls[THE_NAME].first = 0;
        folder_marked = 0;
        dialog_paint(d, THE_NAME);
    }
    if (index == THE_FOLDERS) {
        folder_marked = 1;
        strcpy(typed_before, typed);
    }
}

/* OK: a folder is opened, a pattern filters the list, and only a real name ends the dialog. */
static int name_pressed(struct dialog *d, int index)
{
    struct dirent entry;
    char path[PATH_MAX];
    char *name;
    if (index != THE_OK) {
        return 0;
    }
    /* OK after a click on a folder means the folder, unless a name was typed since. */
    if (controls[THE_FOLDERS].value >= 0
        && (d->focus == THE_FOLDERS || d->focus == THE_OK && folder_marked && strcmp(typed, typed_before) == 0)) {
        name = folders.name[controls[THE_FOLDERS].value];
        if (name[0] == '[') {
            path[0] = name[1];
            strcpy(path + 1, ":\\");
        } else {
            path_join(path, folder, name);
            full_path(path, path);
        }
        enter_folder(d, path);
        return 1;
    }
    if (typed[0] == 0) {
        return 1;
    }
    if (typed[1] == ':' || typed[0] == '\\' || typed[0] == '/') {
        full_path(typed, path);
    } else {
        path_join(path, folder, typed);
        full_path(path, path);
    }
    if (path_haswild(path_name(path))) {
        strlcpy(pattern, path_name(path), sizeof(pattern));
        path_folder(path, path);
        enter_folder(d, path);
        return 1;
    }
    if (path_isdir(path)) {
        if (saving) {
            typed[0] = 0;
        }
        enter_folder(d, path);
        return 1;
    }
    if (dos_stat(path, &entry) < 0 && !name_ok(path)) {
        return 1;
    }
    strcpy(typed, path);
    return 0;
}

/* The rules of the file system for drive C:, and those of the other computer for H:. */
int name_ok(const char *path)
{
    const char *name = path_name(path);
    int length = strlen(name);
    int ok;
    char text[240];
    if (toupper(path[0]) == 'H') {
        ok = length > 0 && strpbrk(name, "*?\"<>|") == NULL;
    } else {
        const char *p = name;
        while (*p && *p < 128 && (isalnum(*p) || strchr("_-.~!#$%&()@^{}", *p))) {
            p++;
        }
        ok = length > 0 && length <= 16 && *p == 0;
    }
    if (ok && !path_isdevice(name, length)) {
        return 1;
    }
    snprintf(text, sizeof(text), "\"%.40s\" is not a name for a file.\nNames have up to 16 characters: letters, digits, and signs\n"
             "such as _ - . and ( ), but no blanks.", name);
    message("Problem", text, "&OK");
    return 0;
}

static int run(char *path, const char *title)
{
    static struct dialog dialog = { "", 64, 20, controls, 6 };
    int result;
    dialog.title = title;
    dialog.focus = THE_NAME;
    dialog.pressed = name_pressed;
    dialog.moved = list_moved;
    if (folder[0] == 0) {
        full_path(".", folder);
        if (folder[strlen(folder) - 1] != '\\') {
            strcat(folder, "\\");
        }
    }
    read_folder();
    result = dialog_run(&dialog) == THE_OK;
    if (result) {
        strcpy(path, typed);
        path_folder(typed, folder);
    }
    free(files.name);
    free(folders.name);
    files.name = NULL;
    files.room = 0;
    folders.name = NULL;
    folders.room = 0;
    return result;
}

int open_dialog(char *path, const char *title)
{
    saving = 0;
    if (pattern[0] == 0) {
        strcpy(pattern, file_pattern);
    }
    strcpy(typed, pattern);
    return run(path, title);
}

int save_dialog(char *path, const char *title)
{
    saving = 1;
    strcpy(typed, path_name(path));
    if (path[0]) {
        path_folder(path, folder);
    }
    strcpy(pattern, file_pattern);
    return run(path, title);
}

/* 1 when the file does not exist or may be replaced. */
int confirm_overwrite(const char *path)
{
    char text[240];
    if (!path_exists(path)) {
        return 1;
    }
    snprintf(text, sizeof(text), "%.70s\nexists already. Replace it?", path);
    return message("Save", text, "&Yes|&No") == 0;
}
