/* DU - how much the folders hold.   DU [path ...] [/R] */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <tools.h>

#define SECTOR 729

struct sum { int trytes; int sectors; int files; };

static int failed;
static int on_c;

static void show(const struct sum *s, const char *path)
{
    if (on_c) {
        printf("%10d %8d %7d  %s\n", s->trytes, s->sectors, s->files, path);
    } else {
        printf("%10d %8s %7d  %s\n", s->trytes, "", s->files, path);
    }
}

/* Adds up a folder with all that is below it. Folders down to `depth` get a line. */
static void add_folder(const char *path, int depth, struct sum *total)
{
    struct dirent entry;
    char name[17];
    char *inside = malloc(PATH_MAX);
    int result = inside ? 1 : E_NOMEM;
    struct sum here;
    memset(&here, 0, sizeof(here));
    for (int i = 0; result > 0 && (result = dos_readdir(path, i, &entry)) > 0; i++) {
        entry_name(&entry, name);
        if (strlen(path) + strlen(name) + 2 > PATH_MAX) {
            result = E_INVALID;
        } else if (tool_isfolder(&entry)) {
            path_join(inside, path, name);
            add_folder(inside, depth - 1, &here);
        } else {
            here.trytes += entry.size;
            here.sectors += (entry.size + SECTOR - 1) / SECTOR;
            here.files++;
        }
    }
    if (result < 0) {
        tool_error(path, result);
        failed = 1;
    }
    free(inside);
    if (depth >= 0) {
        show(&here, path);
    }
    total->trytes += here.trytes;
    total->sectors += here.sectors;
    total->files += here.files;
}

int main(int argc, char **argv)
{
    int named = 0;
    struct sum total;
    if (help_wanted(argc, argv, "DU")) {
        return 0;
    }
    if (tool_switches(argc, argv, "R", "DU") < 0) {
        return 2;
    }
    argv[0] = NULL;
    for (int i = 1; i < argc; i++) {
        named += argv[i] != NULL;
    }
    if (!named) {
        argv[0] = ".";
    }
    memset(&total, 0, sizeof(total));
    printf("    trytes  sectors   files  folder\n");
    for (int i = 0; i < argc; i++) {
        char full[PATH_MAX];
        if (argv[i] == NULL) {
            continue;
        }
        if (*argv[i] == 0 || !path_isdir(argv[i])) {
            fflush(stdout);
            fprintf(stderr, "Directory not found: %s\n", argv[i]);
            failed = 1;
            continue;
        }
        path_full(full, argv[i]);
        on_c = full[0] == 'C';             /* H has no sectors */
        add_folder(full, tool_has('R') ? PATH_MAX : 1, &total);
    }
    return failed;
}
