/* TOUCH - gives files the date and time of now, and makes those that are not there.   TOUCH name [name ...] [/C] */
#include <stdio.h>
#include <tools.h>

static int failed;

/* An empty file has nothing that could be written once more, and nothing to lose: it is made new. */
static int renew(const char *path, int attributes)
{
    int result = dos_delete(path);
    if (result >= 0) {
        result = dos_open(path, O_CREATE);
    }
    if (result >= 0) {
        result = dos_close(result);
    }
    return result >= 0 && attributes ? dos_setattr(path, attributes) : result;
}

/* The system writes the date when a file that was changed is closed. So the first tryte is written once more. */
static int touch(const char *path, int size)
{
    char first;
    int handle = dos_open(path, size ? O_RDWR : O_CREATE);
    int result = handle;
    if (handle >= 0 && size) {
        result = dos_read(handle, &first, 1);
        if (result == 1) {
            result = dos_seek(handle, 0, SEEK_SET);
        }
        if (result == 0) {
            result = dos_write(handle, &first, 1);
        }
    }
    if (handle >= 0) {
        int closed = dos_close(handle);
        result = result < 0 ? result : closed;
    }
    return result;
}

static int visit(const char *path, struct dirent *entry)
{
    char full[PATH_MAX];
    int result;
    path_full(full, path);
    if (full[0] == 'H') {
        /* Writing a text there makes all its lines end alike and turns bytes that are no UTF-8 into something else. */
        fflush(stdout);
        fprintf(stderr, "%s: a file on H gets a new date only when it is written. It stays as it is\n", path);
        failed = 1;
        return 0;
    }
    result = entry->size ? touch(path, entry->size) : renew(path, entry->attr);
    if (result < 0) {
        tool_error(path, result);
        failed = 1;
    }
    return 0;
}

int main(int argc, char **argv)
{
    int named = 0;
    if (help_wanted(argc, argv, "TOUCH")) {
        return 0;
    }
    if (tool_switches(argc, argv, "C", "TOUCH") < 0) {
        return 2;
    }
    for (int i = 1; i < argc; i++) {
        int found;
        if (argv[i] == NULL) {
            continue;
        }
        named = 1;
        if (!path_haswild(argv[i]) && path_isdir(argv[i])) {
            tool_error(argv[i], E_ISDIR);
            failed = 1;
            continue;
        }
        found = tool_walk(argv[i], 0, visit);
        if (found == 0 && !path_haswild(argv[i])) {
            found = tool_has('C') ? 1 : touch(argv[i], 0);
        } else if (found == 0) {
            found = E_NOTFOUND;
        }
        if (found < 0) {
            tool_error(argv[i], found);
            failed = 1;
        }
    }
    if (!named) {
        fprintf(stderr, "TOUCH needs the name of a file. Try HELP TOUCH\n");
        return 2;
    }
    return failed;
}
