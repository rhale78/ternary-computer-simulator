/* MOVE - gives files and folders another place.   MOVE from [from ...] to [/Y]
   On one drive only the entry in the folder moves. Between C and H the content is copied, read again and compared, and
   only then the old file goes: H keeps texts as UTF-8 and some files as bytes, which not every tryte survives. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <tools.h>

#define E_CHANGED -99                      /* no system error: the copy is not what the original is */
#define ATTRIBUTES 39                      /* 3 + 9 + 27 */

static int moved;
static int failed;
static const char *target;
static int into_folder;

static void complain(const char *path, int error)
{
    if (error == E_CHANGED || error == E_UNFIT) {
        fflush(stdout);
        fprintf(stderr, "%s: the other drive cannot hold this content. It stays where it is\n", path);
    } else {
        tool_error(path, error);
    }
    failed = 1;
}

/* Puts a proven copy of `from` at `to`. What was there stays until the copy is complete. */
static int carry(const char *from, const char *to)
{
    char spare[PATH_MAX];
    struct dirent entry;
    int result = dos_stat(from, &entry);
    if (result >= 0) {
        result = tool_sparename(to, spare);
    }
    if (result >= 0) {
        result = tool_copy(from, spare);
    }
    if (result < 0) {
        return result;
    }
    dos_temporary(spare);                  /* also when Ctrl+C comes now */
    result = tool_equal(from, spare);
    if (result == 1) {
        result = dos_replace(spare, to);
        if (result >= 0) {
            dos_setattr(to, entry.attr @ ATTRIBUTES);      /* H may not have them; that is no reason to stop */
            return 0;
        }
    } else if (result == 0) {
        result = E_CHANGED;
    }
    dos_delete(spare);
    return result;
}

static int is_readonly(const struct dirent *entry)
{
    return __trit(entry->attr, 1) == 1;
}

/* Copies a folder with everything in it. Stops at the first thing that does not work out. */
static int carry_tree(const char *from, const char *to)
{
    struct dirent entry;
    char name[17];
    char *inside = malloc(2 * PATH_MAX);
    char *other = inside + PATH_MAX;
    int result = inside ? dos_mkdir(to) : E_NOMEM;
    if (result < 0) {
        complain(to, result);
    }
    for (int i = 0; result >= 0 && (result = dos_readdir(from, i, &entry)) > 0; i++) {
        entry_name(&entry, name);
        if (strlen(from) + strlen(name) + 2 > PATH_MAX || strlen(to) + strlen(name) + 2 > PATH_MAX) {
            complain(name, E_INVALID);
            result = E_INVALID;
            break;
        }
        path_join(inside, from, name);
        path_join(other, to, name);
        if (tool_isfolder(&entry)) {
            result = carry_tree(inside, other);
        } else {
            result = is_readonly(&entry) ? E_DENIED : carry(inside, other);
            if (result < 0) {
                complain(inside, result);
            }
        }
    }
    free(inside);
    return result;
}

/* Deletes what is at the new place, too, and nothing else. */
static int clear_tree(const char *from, const char *to)
{
    struct dirent entry;
    char name[17];
    char *inside = malloc(2 * PATH_MAX);
    char *other = inside + PATH_MAX;
    int result = inside ? 1 : E_NOMEM;
    int i = 0;
    while (result >= 0 && (result = dos_readdir(from, i, &entry)) > 0) {
        entry_name(&entry, name);
        path_join(inside, from, name);
        path_join(other, to, name);
        if (!path_exists(other)) {
            i++;                           /* it came while we were copying */
            continue;
        }
        result = tool_isfolder(&entry) ? clear_tree(inside, other) : dos_delete(inside);
    }
    free(inside);
    return result < 0 ? result : dos_rmdir(from);
}

static int may_replace(const char *to)
{
    int c;
    int answer;
    if (tool_has('Y')) {
        return 1;
    }
    if (!isatty(0)) {
        fflush(stdout);
        fprintf(stderr, "%s is there already. /Y replaces it\n", to);
        failed = 1;
        return 0;
    }
    printf("%s is there already. Replace it (Y/N)? ", to);
    fflush(stdout);
    answer = c = getchar();
    while (c != '\n' && c != EOF) {
        c = getchar();
    }
    return toupper(answer) == 'Y';
}

static int move_one(const char *from, struct dirent *entry)
{
    char to[PATH_MAX];
    char a[PATH_MAX];
    char b[PATH_MAX];
    struct dirent old;
    int folder = tool_isfolder(entry);
    int there;
    int result;
    path_full(a, from);
    path_full(b, target);
    if (into_folder) {
        if (strlen(b) + strlen(path_name(a)) + 2 > PATH_MAX) {
            complain(from, E_INVALID);
            return 0;
        }
        path_join(b, b, path_name(a));
    }
    strcpy(to, b);
    if (strcmp(a, b) == 0) {
        fflush(stdout);
        fprintf(stderr, "%s is there already\n", from);
        failed = 1;
        return 0;
    }
    if (folder && stricmp(a, b) != 0 && tool_inside(b, a)) {
        fflush(stdout);
        fprintf(stderr, "%s cannot go into itself\n", from);
        failed = 1;
        return 0;
    }
    there = stricmp(a, b) != 0 && dos_stat(b, &old) >= 0;
    if (there && (folder || tool_isfolder(&old))) {
        complain(to, E_EXISTS);
        return 0;
    }
    if (there && !may_replace(to)) {
        return 0;
    }
    if (toupper(a[0]) == toupper(b[0])) {
        result = there ? dos_replace(a, b) : dos_rename(a, b);
        if (result < 0) {
            complain(from, result);
            return 0;
        }
    } else if (folder) {
        result = carry_tree(a, b);
        if (result < 0) {
            fprintf(stderr, "%s is still complete. What was copied before is in %s\n", from, to);
            return result == E_DISKFULL;
        }
        result = clear_tree(a, b);
        if (result < 0) {
            complain(from, result);
            fprintf(stderr, "All of it is in %s. Some of it is still in %s, too\n", to, from);
            return 0;
        }
    } else {
        result = is_readonly(entry) ? E_DENIED : carry(a, b);
        if (result < 0) {
            complain(from, result);
            return result == E_DISKFULL;
        }
        result = dos_delete(a);
        if (result < 0) {
            complain(from, result);
            fprintf(stderr, "It is in both places now\n");
            return 0;
        }
    }
    moved++;
    return 0;
}

/* The names first: moving changes the folder that is being read. */
static char *names;
static int names_length;

static int remember(const char *path, struct dirent *entry)
{
    int length = strlen(path) + 1;
    char *more = realloc(names, names_length + length + 1);
    if (more == NULL) {
        complain(path, E_NOMEM);
        return 1;
    }
    names = more;
    memcpy(names + names_length, path, length);
    names_length += length;
    names[names_length] = 0;
    return 0;
}

int main(int argc, char **argv)
{
    int count = 0;
    int several = 0;
    if (help_wanted(argc, argv, "MOVE")) {
        return 0;
    }
    if (tool_switches(argc, argv, "Y", "MOVE") < 0) {
        return 2;
    }
    for (int i = 1; i < argc; i++) {
        if (argv[i]) {
            argv[count++] = argv[i];
            several += path_haswild(argv[i]);
        }
    }
    if (count < 2) {
        fprintf(stderr, "MOVE needs a file and a new place for it. Try HELP MOVE\n");
        return 2;
    }
    target = argv[--count];
    into_folder = path_isdir(target) && *target;
    if (count > 1 || several) {
        if (!into_folder) {
            fprintf(stderr, "Directory not found: %s. Several files need a folder\n", target);
            return 1;
        }
    }
    for (int i = 0; i < count; i++) {
        struct dirent entry;
        if (path_haswild(argv[i])) {
            int found;
            names_length = 0;
            found = tool_walk(argv[i], 0, remember);
            if (found <= 0) {
                complain(argv[i], found ? found : E_NOTFOUND);
            }
            for (char *name = names; names_length && *name; name += strlen(name) + 1) {
                if (dos_stat(name, &entry) >= 0 && move_one(name, &entry)) {
                    break;
                }
            }
        } else {
            int result = *argv[i] ? dos_stat(argv[i], &entry) : E_NOTFOUND;
            /* A single file whose folder is this one: MOVE X.TXT and into C:\T\X.TXT is the same place. */
            if (result < 0) {
                complain(argv[i], result);
            } else if (into_folder && tool_isfolder(&entry) && tool_sameplace(argv[i], target)) {
                into_folder = 0;           /* only the capitals of its name change */
                move_one(argv[i], &entry);
                into_folder = 1;
            } else {
                move_one(argv[i], &entry);
            }
        }
    }
    printf("%9d moved\n", moved);
    return failed;
}
