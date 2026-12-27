/* TREE - draws the folders of a drive.   TREE [path] [/F] ; /F shows the files as well */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>

static int with_files;
static int folders;
static int files;
static char lead[PATH_MAX];                /* the vertical lines in front of a name */

static int is_folder(struct dirent *e)
{
    return __trit(e->attr, 0) == 1;
}

/* Files first, then folders, so that the branches below a folder stay together. */
static int compare(const void *a, const void *b)
{
    struct dirent *x = (struct dirent *)a;
    struct dirent *y = (struct dirent *)b;
    if (is_folder(x) != is_folder(y)) {
        return is_folder(x) - is_folder(y);
    }
    return strnicmp(x->name, y->name, 16);
}

static struct dirent *read_folder(const char *path, int *count)
{
    int room = 27;
    struct dirent *list = malloc(room * sizeof(struct dirent));
    *count = 0;
    for (int i = 0; list && dos_readdir(path, i, &list[*count]) > 0; i++) {
        if (!with_files && !is_folder(&list[*count])) {
            continue;
        }
        if (++*count == room) {
            struct dirent *larger = realloc(list, 3 * room * sizeof(struct dirent));
            if (larger == NULL) {
                break;
            }
            list = larger;
            room *= 3;
        }
    }
    if (list) {
        qsort(list, *count, sizeof(struct dirent), compare);
    }
    return list;
}

static void draw(const char *path)
{
    int count;
    struct dirent *list = read_folder(path, &count);
    int lead_length = strlen(lead);
    char *inside = malloc(PATH_MAX);
    for (int i = 0; list && inside && i < count; i++) {
        char name[17];
        int last = i == count - 1;
        entry_name(&list[i], name);
        printf("%s%s%s\n", lead, last ? "\u{2514}\u{2500}\u{2500}" : "\u{251C}\u{2500}\u{2500}", name);
        if (is_folder(&list[i])) {
            folders++;
            strlcat(lead, last ? "   " : "\u{2502}  ", PATH_MAX);
            path_join(inside, path, name);
            draw(inside);
            lead[lead_length] = 0;
        } else {
            files++;
        }
    }
    free(inside);
    free(list);
}

int main(int argc, char **argv)
{
    char *path = NULL;
    static char here[PATH_MAX];
    if (help_wanted(argc, argv, "TREE")) {
        return 0;
    }
    for (int i = 1; i < argc; i++) {
        if (stricmp(argv[i], "/F") == 0) {
            with_files = 1;
        } else {
            path = argv[i];
        }
    }
    if (path && dos_chdir(path) < 0) {
        fprintf(stderr, "Directory not found: %s\n", path);
        return 1;
    }
    dos_getcwd(here);
    puts(here);
    draw(here);
    printf("%d folder%s", folders, folders == 1 ? "" : "s");
    if (with_files) {
        printf(", %d file%s", files, files == 1 ? "" : "s");
    }
    putchar('\n');
    return 0;
}
