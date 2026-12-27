/* work.c - copying, moving, renaming, deleting. Nothing that exists is overwritten or deleted without a question. */
#include "files.h"

#define COPY_BUFFER 7290               /* ten sectors */

void item_path(char *path, const struct item *it)
{
    path_join(path, here, it->name);
}

/* The chosen item, or NULL when there is none or when it is the way up. */
static struct item *current(void)
{
    return item_count == 0 || strcmp(items[chosen].name, "..") == 0 ? NULL : &items[chosen];
}

static void again(const char *select)
{
    int result = list_read(select);
    paint_all();
    if (result < 0) {
        problem(here, result);
    }
}

/* --- copying --- */

static int pour(int input, int output)
{
    char *buffer = malloc(COPY_BUFFER);
    int result = buffer ? 0 : E_NOMEM;
    while (buffer) {
        int count = dos_filecopy(input, output, 81 * COPY_BUFFER);       /* the disk does it alone if it can */
        if (count > 0) {
            continue;
        }
        if (count == 0) {
            count = dos_read(input, buffer, COPY_BUFFER);
        }
        if (count <= 0) {
            result = count;
            break;
        }
        result = dos_write(output, buffer, count);
        if (result != count) {
            result = result < 0 ? result : E_DISKFULL;
            break;
        }
    }
    free(buffer);
    return result;
}

/* A copy that did not work out goes away again, so that nobody takes half a file for a whole one. A file that was there
   before stays until the new one is complete. The system sees to that.
   Removed 2026-12-24: a copy to drive H was called F7$$$ at first, because H emptied a file at once. It does not any more,
   and when FILES was stopped the copy stayed behind. */
static int copy_file(const char *from, const char *to)
{
    int input = dos_open(from, O_READ);
    int output;
    int result;
    if (input < 0) {
        return input;
    }
    output = dos_opencopy(to, O_CREATE, input);
    if (output < 0) {
        dos_close(input);
        return output;
    }
    result = pour(input, output);
    dos_close(input);
    if (result < 0) {
        dos_discard(output);
    } else {
        result = dos_close(output);
    }
    return result;
}

static int copy_tree(const char *from, const char *to)
{
    struct dirent entry;
    char name[17];
    char *inside = malloc(2 * PATH_MAX);
    char *target = inside + PATH_MAX;
    int result = inside ? dos_mkdir(to) : E_NOMEM;
    for (int i = 0; result >= 0 && (result = dos_readdir(from, i, &entry)) > 0; i++) {
        entry_name(&entry, name);
        if (strlen(from) + strlen(name) + 2 > PATH_MAX || strlen(to) + strlen(name) + 2 > PATH_MAX) {
            result = E_INVALID;
            break;
        }
        path_join(inside, from, name);
        path_join(target, to, name);
        busy(inside);
        result = __trit(entry.attr, 0) == 1 ? copy_tree(inside, target) : copy_file(inside, target);
    }
    free(inside);
    return result;
}

static int delete_tree(const char *path)
{
    struct dirent entry;
    char name[17];
    char *inside = malloc(PATH_MAX);
    int result = inside ? 1 : E_NOMEM;
    while (result >= 0 && (result = dos_readdir(path, 0, &entry)) > 0) {     /* the first one, until none is left */
        entry_name(&entry, name);
        path_join(inside, path, name);
        busy(inside);
        result = __trit(entry.attr, 0) == 1 ? delete_tree(inside) : dos_delete(inside);
    }
    free(inside);
    return result < 0 ? result : dos_rmdir(path);
}

/* Is `to` the folder `from` itself, or a place in it? Then copying would never come to an end. */
static int lies_inside(const char *to, const char *from)
{
    int length = strlen(from);
    return strnicmp(to, from, length) == 0 && (to[length] == 0 || to[length] == '\\');
}

static int may_replace(const char *to, int folder)
{
    char text[PATH_MAX + 60];
    if (!path_exists(to)) {
        return 1;
    }
    if (folder || path_isdir(to)) {
        problem(to, E_EXISTS);
        return 0;
    }
    snprintf(text, sizeof(text), "%.60s\nis there already. Replace it?", to);
    return ask("Replace", text, "&Replace|&Keep", 1) == 0;
}

/* Replaced 2026-12-24 by dos_replace(): the old file was renamed to FILES$$$.OLD first. When the power failed then, it had
   lost its name, and when a file FILES$$$.OLD was there already, nothing could be replaced.
static int replace(const char *from, const char *to)
{
    struct dirent old;
    char aside[PATH_MAX];
    int result = dos_stat(to, &old);
    if (result < 0) {
        return result;
    }
    if (__trit(old.attr, 1) == 1) {
        return E_DENIED;
    }
    path_folder(to, aside);
    path_join(aside, aside, "FILES$$$.OLD");
    result = dos_rename(to, aside);
    if (result < 0) {
        return result;
    }
    result = dos_rename(from, to);
    if (result < 0) {
        dos_rename(aside, to);
        return result;
    }
    return dos_delete(aside);
} */

/* On one drive a file is moved by renaming it; from drive to drive it is copied, and then the old one goes. */
static int move(const struct item *it, const char *from, const char *to)
{
    int result;
    if (toupper(from[0]) == toupper(to[0])) {
        return path_exists(to) ? dos_replace(from, to) : dos_rename(from, to);
    }
    result = it->folder ? copy_tree(from, to) : copy_file(from, to);
    if (result < 0) {
        return result;
    }
    return it->folder ? delete_tree(from) : dos_delete(from);
}

void copy_or_move(int moving)
{
    struct item *it = current();
    char from[PATH_MAX];
    char to[PATH_MAX];
    char typed[PATH_MAX];
    char text[80];
    char *start;
    int result;
    if (it == NULL) {
        return;
    }
    snprintf(text, sizeof(text), "%s %s to this folder or name:", moving ? "Move" : "Copy", it->name);
    path_join(typed, here, "");        /* ends with \, so that a name can follow at once */
    if (!ask_name(moving ? "Move" : "Copy", text, typed, PATH_MAX - 18)) {
        return;
    }
    item_path(from, it);
    start = strrchr(typed, ':');          /* a whole path typed behind the one that was there counts alone */
    path_full(to, start > typed ? start - 1 : typed);     /* relative names count from the folder on the screen */
    if (path_isdir(to)) {
        path_join(to, to, it->name);
    }
    if (stricmp(from, to) == 0 || it->folder && lies_inside(to, from)) {
        ask("Problem", it->folder ? "A folder cannot go into itself." : "That is the same file. Give it another name.", "&OK", 0);
        return;
    }
    if (!may_replace(to, it->folder)) {
        return;
    }
    busy(moving ? "Moving ..." : "Copying ...");
    result = moving ? move(it, from, to) : it->folder ? copy_tree(from, to) : copy_file(from, to);
    again(NULL);
    if (result < 0) {
        problem(to, result);
    }
}

/* --- the rest --- */

static int has_folder(const char *name)
{
    return strpbrk(name, "\\/:") != NULL;
}

void rename_item(void)
{
    struct item *it = current();
    char name[17];
    char from[PATH_MAX];
    char to[PATH_MAX];
    int result;
    if (it == NULL) {
        return;
    }
    strcpy(name, it->name);
    if (!ask_name("New name", it->name, name, sizeof(name)) || strcmp(name, it->name) == 0) {
        return;
    }
    item_path(from, it);
    path_join(to, here, name);
    result = has_folder(name) ? E_INVALID : dos_rename(from, to);
    again(name);
    if (result < 0) {
        problem(name, result);
    }
}

void delete_item(void)
{
    struct item *it = current();
    struct dirent entry;
    char path[PATH_MAX];
    char text[100];
    int full;
    int result;
    if (it == NULL) {
        return;
    }
    item_path(path, it);
    full = it->folder && dos_readdir(path, 0, &entry) > 0;
    snprintf(text, sizeof(text), full ? "Delete the folder %s and everything in it?" : "Delete %s?", it->name);
    if (ask("Delete", text, "&Delete|&Keep", 1) != 0) {
        return;
    }
    result = it->folder ? delete_tree(path) : dos_delete(path);
    again(NULL);
    if (result < 0) {
        problem(path, result);
    }
}

void new_folder(void)
{
    char name[17];
    char path[PATH_MAX];
    int result;
    name[0] = 0;
    if (!ask_name("New folder", "Its name, at most 16 characters:", name, sizeof(name))) {
        return;
    }
    path_join(path, here, name);
    result = has_folder(name) ? E_INVALID : dos_mkdir(path);
    again(name);
    if (result < 0) {
        problem(name, result);
    }
}
