/* dir.c - DIR [path] [/W] [/S] [/P] [/B] [/A]
   /W wide, /S with all folders below, /P stops after each screen, /B names only, /A also hidden files. */
#include "shell.h"

struct listing {
    int wide;
    int below;
    int by_page;                           /* rows on a page, or 0 */
    int bare;
    int all;
    int lines;                             /* on this screen, for /P */
    int stopped;
    int files;
    int folders;
    int size;
};

static int is_folder(struct dirent *entry)
{
    return __trit(entry->attr, 0) == 1;
}

/* Called after every line that was printed. */
static void line_done(struct listing *how)
{
    if (interrupted()) {
        how->stopped = 1;
    }
    if (how->by_page && ++how->lines == how->by_page) {
        how->lines = 0;
        if (!pause_for_key()) {
            how->stopped = 1;
        }
    }
}

static int compare_entries(const void *a, const void *b)
{
    struct dirent *x = (struct dirent *)a;
    struct dirent *y = (struct dirent *)b;
    if (is_folder(x) != is_folder(y)) {
        return is_folder(y) - is_folder(x);
    }
    return strnicmp(x->name, y->name, 16);
}

/* Collects what matches. Returns the number of entries, or an error. */
static int collect(struct listing *how, const char *folder, const char *pattern, struct dirent **list)
{
    int room = 27;
    int count = 0;
    int result;
    char name[17];
    struct dirent *entries = malloc(room * sizeof(struct dirent));
    for (int index = 0; entries; index++) {
        result = dos_readdir(folder, index, &entries[count]);
        if (result <= 0) {
            break;
        }
        entry_name(&entries[count], name);
        if (!path_match(pattern, name) || __trit(entries[count].attr, 2) == 1 && !how->all) {
            continue;
        }
        if (++count == room) {
            struct dirent *larger = realloc(entries, 3 * room * sizeof(struct dirent));
            if (larger == NULL) {
                result = E_NOMEM;
                break;
            }
            entries = larger;
            room *= 3;
        }
    }
    *list = entries;
    if (entries == NULL) {
        return E_NOMEM;
    }
    if (result == 0) {
        qsort(entries, count, sizeof(struct dirent), compare_entries);
    }
    return result < 0 ? result : count;
}

static void print_entry(struct listing *how, struct dirent *e, const char *folder)
{
    if (how->bare) {
        printf(how->below ? "%s\\%.16s\n" : "%s%.16s\n", how->below ? folder : "", e->name);
    } else {
        printf("%-16.16s ", e->name);
        if (is_folder(e)) {
            fputs("<DIR>        ", stdout);
        } else {
            printf("%13s", grouped(e->size));
        }
        printf("   %04d-%02d-%02d  %02d:%02d\n", e->date / 10000, e->date / 100 % 100, e->date % 100,
               e->time / 10000, e->time / 100 % 100);
    }
    line_done(how);
}

/* Four names in a row, folders in brackets. */
static void print_wide(struct listing *how, struct dirent *list, int count)
{
    char text[20];
    for (int i = 0; i < count && !how->stopped; i++) {
        sprintf(text, is_folder(&list[i]) ? "[%.16s]" : "%.16s", list[i].name);
        if (i % 4 == 3 || i == count - 1) {
            puts(text);
            line_done(how);
        } else {
            printf("%-20s", text);
        }
    }
}

static void list_folder(struct listing *how, const char *folder, const char *pattern)
{
    struct dirent *list;
    int count = collect(how, folder, pattern, &list);
    int size = 0;
    int files = 0;
    if (count < 0) {
        explain(folder, count);
        free(list);
        return;
    }
    for (int i = 0; i < count; i++) {
        if (is_folder(&list[i])) {
            how->folders++;
        } else {
            size += list[i].size;
            files++;
        }
    }
    how->files += files;
    how->size += size;
    if (count && !how->bare) {
        printf(" Directory of %s\n", folder);
        line_done(how);
        putchar('\n');
        line_done(how);
    }
    if (how->wide) {
        print_wide(how, list, count);
    } else {
        for (int i = 0; i < count && !how->stopped; i++) {
            print_entry(how, &list[i], folder);
        }
    }
    if (count && how->below && !how->bare) {
        printf("%16d file(s) %12s trytes\n\n", files, grouped(size));
        line_done(how);
        line_done(how);
    }
    free(list);
}

/* Goes through the folder and, with /S, through everything below it. */
static void walk(struct listing *how, const char *folder, const char *pattern)
{
    struct dirent entry;
    char name[17];
    char *inside;
    list_folder(how, folder, pattern);
    if (!how->below || how->stopped) {
        return;
    }
    inside = malloc(PATH_MAX);
    for (int i = 0; inside && !how->stopped && dos_readdir(folder, i, &entry) > 0; i++) {
        if (is_folder(&entry)) {
            entry_name(&entry, name);
            path_join(inside, folder, name);
            walk(how, inside, pattern);
        }
    }
    free(inside);
}

/* The whole path of a folder, for the headline. */
static int full_path(const char *folder, char *full)
{
    char before[PATH_MAX];
    int result;
    dos_getcwd(before);
    result = *folder ? dos_chdir(folder) : 0;
    dos_getcwd(full);
    dos_chdir(before);
    return result;
}

static void print_volume(struct listing *how, int drive)
{
    struct diskinfo disk;
    if (dos_diskinfo(drive, &disk) >= 0 && disk.label[0]) {
        printf(" Volume in drive %c is %s\n", drive, disk.label);
        line_done(how);
    } else if (drive == 'H') {
        puts(" Drive H is a folder on the computer that runs this simulation");
        line_done(how);
    }
}

/* Lists one of the names behind DIR. `full` gets the folder it led to. Returns 0 when there was nothing. */
static int list_name(struct listing *how, char *what, char *full, int first)
{
    char folder[PATH_MAX];
    char *pattern = "*";
    int before = how->files + how->folders;
    int result;
    if (path_haswild(what) || !path_isdir(what)) {
        path_folder(what, folder);
        pattern = path_name(what);
    } else {
        strlcpy(folder, what, PATH_MAX);
    }
    result = full_path(folder, full);
    if (result == E_NOTFOUND) {
        complain("Directory not found: %s", folder);
        return 0;
    }
    if (result < 0) {
        explain(folder, result);
        return 0;
    }
    if (first && !how->bare) {
        print_volume(how, full[0]);
    }
    walk(how, full, pattern);
    if (how->files + how->folders > before || how->stopped) {
        return 1;
    }
    if (strcmp(pattern, "*") != 0 && strcmp(pattern, "*.*") != 0) {
        complain("File not found: %s", what);
        return 0;
    }
    if (!how->bare) {
        printf(" %s is empty\n", full);
    }
    return 1;
}

void do_dir(char *tail)
{
    struct args *a = malloc(sizeof(struct args));
    struct listing how;
    struct diskinfo disk;
    struct coninfo screen;
    char full[PATH_MAX];
    int found = 0;
    int bylines = stdout->bylines;
    if (a == NULL) {
        return;
    }
    split_args(a, tail);
    if (!check_switches(a, "WSPBA", "DIR")) {
        free(a);
        return;
    }
    if (a->count == 0) {
        a->item[a->count++] = "";
    }
    memset(&how, 0, sizeof(how));
    how.wide = has_switch(a, 'W');
    how.below = has_switch(a, 'S');
    dos_coninfo(&screen);
    how.by_page = has_switch(a, 'P') ? screen.rows - 1 : 0;
    how.bare = has_switch(a, 'B');
    how.all = has_switch(a, 'A');
    stdout->bylines = 0;                   /* the screen scrolls many lines at once, which is much faster */
    for (int i = 0; i < a->count && !how.stopped; i++) {
        found += list_name(&how, a->item[i], full, i == 0);
    }
    if (found && !how.bare && !how.stopped) {
        printf("%16d file(s) %12s trytes\n", how.files, grouped(how.size));
        printf("%16d dir(s)", how.folders);
        if (dos_diskinfo(full[0], &disk) >= 0) {
            printf("  %12s trytes free", grouped(disk.free * disk.sector));
        }
        putchar('\n');
    }
    fflush(stdout);
    stdout->writing = 0;                   /* so that the next output looks again where it goes */
    stdout->bylines = bylines;
    free(a);
}
