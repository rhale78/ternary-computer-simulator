/* XCOPY - copies folders.   XCOPY from [to] [/S] [/E] [/D] [/V] */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <tools.h>

static int copied;
static int failed;
static int stop;                           /* no room any more: the next file would only fail as well */

/* Makes a folder and those on the way to it. */
static int make_folder(const char *path)
{
    char full[PATH_MAX];
    int result = 0;
    path_full(full, path);
    for (int i = 3; full[i] && result >= 0; i++) {
        int end = full[i] == '\\' ? i : i + 1;
        int c = full[end];
        if (c == '\\' && end == i || c == 0) {
            full[end] = 0;
            if (!path_isdir(full)) {
                result = dos_mkdir(full);
            }
            full[end] = c;
        }
    }
    return result;
}

static void complain(const char *path, int error)
{
    tool_error(path, error);
    failed = 1;
    stop = error == E_DISKFULL || error == E_NOMEM;
}

/* Is the copy there already, and not older? */
static int is_up_to_date(const struct dirent *entry, const char *to)
{
    struct dirent old;
    if (dos_stat(to, &old) < 0) {
        return 0;
    }
    return old.date > entry->date || old.date == entry->date && old.time >= entry->time;
}

static void copy_file(const char *from, const char *to, const struct dirent *entry)
{
    int result;
    if (tool_has('D') && is_up_to_date(entry, to)) {
        return;
    }
    puts(from);
    result = tool_copy(from, to);
    if (result == 0 && tool_has('V')) {
        int same = tool_equal(from, to);
        if (same == 0) {
            fflush(stdout);
            fprintf(stderr, "%s is not the same as %s\n", to, from);
            failed = 1;
            return;
        }
        result = same < 0 ? same : 0;
    }
    if (result < 0) {
        complain(to, result);
        return;
    }
    copied++;
}

/* Copies what matches in one folder, then goes into the folders below it. `made` says that the folder `to` is there;
   without /E it is made when the first file comes. */
static void copy_folder(const char *from, const char *pattern, const char *to, int made)
{
    struct dirent entry;
    char name[17];
    char *source = malloc(2 * PATH_MAX);
    char *target = source + PATH_MAX;
    int result = source ? 1 : E_NOMEM;
    if (tool_has('E') && !made && result > 0) {
        result = make_folder(to);
        made = 1;
    }
    for (int folders = 0; folders < (tool_has('S') || tool_has('E') ? 2 : 1); folders++) {
        for (int i = 0; result >= 0 && !stop && (result = dos_readdir(from, i, &entry)) > 0; i++) {
            entry_name(&entry, name);
            if (tool_isfolder(&entry) != folders || !folders && !path_match(pattern, name)) {
                continue;
            }
            if (strlen(from) + strlen(name) + 2 > PATH_MAX || strlen(to) + strlen(name) + 2 > PATH_MAX) {
                result = E_INVALID;
                break;
            }
            path_join(source, from, name);
            path_join(target, to, name);
            if (folders) {
                copy_folder(source, pattern, target, 0);
                continue;
            }
            if (!made) {
                int error = make_folder(to);
                if (error < 0) {
                    complain(to, error);
                    free(source);
                    return;
                }
                made = 1;
            }
            copy_file(source, target, &entry);
        }
    }
    if (result < 0) {
        complain(from, result);
    }
    free(source);
}

int main(int argc, char **argv)
{
    char *words[2];
    int count = 0;
    char folder[PATH_MAX];
    char from[PATH_MAX];
    char to[PATH_MAX];
    char *pattern = "*";
    if (help_wanted(argc, argv, "XCOPY")) {
        return 0;
    }
    if (tool_switches(argc, argv, "SEDVY", "XCOPY") < 0) {
        return 2;
    }
    words[1] = ".";
    for (int i = 1; i < argc; i++) {
        if (argv[i]) {
            if (count == 2 || *argv[i] == 0) {
                count = 0;
                break;
            }
            words[count++] = argv[i];
        }
    }
    if (count == 0) {
        fprintf(stderr, "XCOPY needs a folder or files, and a folder to put them. Try HELP XCOPY\n");
        return 2;
    }
    if (path_haswild(words[0]) || !path_isdir(words[0])) {
        pattern = path_name(words[0]);
        path_folder(words[0], folder);
        path_full(from, folder);
    } else {
        path_full(from, words[0]);
    }
    path_full(to, words[1]);
    if (!path_isdir(from)) {
        fprintf(stderr, "Directory not found: %s\n", from);
        return 1;
    }
    if (path_exists(to) && !path_isdir(to)) {
        fprintf(stderr, "%s is a file. XCOPY copies into a folder\n", to);
        return 1;
    }
    if (stricmp(from, to) == 0 || (tool_has('S') || tool_has('E')) && tool_inside(to, from)) {
        fprintf(stderr, "%s cannot be copied into itself\n", from);
        return 1;
    }
    copy_folder(from, pattern, to, 0);
    printf("%9d file%s copied\n", copied, copied == 1 ? "" : "s");
    if (copied == 0 && !failed && !tool_has('D')) {
        fprintf(stderr, "File not found: %s\n", words[0]);
        failed = 1;
    }
    return failed;
}
