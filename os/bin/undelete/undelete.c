/* UNDELETE - brings deleted files back.   UNDELETE [name ...] [/L] [/A]

   Deleting only turns the sign of a file's first letter and of its chain in the allocation table, and the kernel can
   turn it back as long as nothing else was written there. */
#include <stdio.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>

static int only_list;
static int all;
static int seen;
static int back;
static int failed;

static int ask_yes(void)
{
    int c;
    printf("  Bring it back (Y/N)? ");
    fflush(stdout);
    do {
        if (isatty(stdin->handle)) {
            int key = dos_readkey(KEY_WAIT);
            c = toupper(KEY_CHAR(key));
        } else {
            c = toupper(getc(stdin));
        }
    } while (c != 'Y' && c != 'N' && c != KEY_ESC && c != EOF);
    puts(c == 'Y' ? "Y" : "N");
    return c == 'Y';
}

static void restore(const char *folder, const char *name, int number)
{
    char path[PATH_MAX];
    int result;
    path_join(path, folder, name);
    result = dos_undelete(path, number);
    if (result >= 0) {
        back++;
        return;
    }
    failed = 1;
    if (result == E_EXISTS) {
        printf("  %s exists. Give that one another name first.\n", name);
    } else {
        printf("  %s: %s\n", name, strerror(result));
    }
}

/* Newest or oldest does not matter: with two of the same name the second one finds the name taken. */
static void look(const char *argument)
{
    char folder[PATH_MAX];
    char path[PATH_MAX];
    struct dirent e;
    char *pattern = "*";
    int ask = !all;
    int number = 0;
    path_full(path, argument);
    if (path_isdir(path)) {
        strcpy(folder, path);
    } else {
        path_folder(path, folder);
        pattern = path_name(path);
        ask = ask && path_haswild(pattern);        /* who types the whole name wants the file */
    }
    if (toupper(path[0]) != 'C') {
        puts("UNDELETE works on drive C only");
        failed = 1;
        return;
    }
    if (!path_isdir(folder)) {
        printf("Directory not found: %s\n", folder);
        failed = 1;
        return;
    }
    while ((number = dos_deleted(folder, number, &e)) > 0) {
        char name[17];
        entry_name(&e, name);
        if (!path_match(pattern, name)) {
            continue;
        }
        seen++;
        printf("%-16s %9d  %04d-%02d-%02d %02d:%02d", name, e.size, e.date / 10000, e.date / 100 % 100, e.date % 100,
               e.time / 10000, e.time / 100 % 100);
        if (e.reserved[0] != 1) {
            puts("  overwritten");
        } else if (only_list) {
            putchar('\n');
        } else if (!ask) {
            putchar('\n');
            restore(folder, name, number);
        } else if (ask_yes()) {
            restore(folder, name, number);
        }
    }
    if (number < 0) {
        printf("%s: %s\n", folder, strerror(number));
        failed = 1;
    }
}

int main(int argc, char **argv)
{
    int names = 0;
    if (help_wanted(argc, argv, "UNDELETE")) {
        return 0;
    }
    for (int i = 1; i < argc; i++) {
        if (argv[i][0] != '/') {
            names++;
        } else if (stricmp(argv[i], "/L") == 0 || stricmp(argv[i], "/LIST") == 0) {
            only_list = 1;
        } else if (stricmp(argv[i], "/A") == 0 || stricmp(argv[i], "/ALL") == 0) {
            all = 1;
        } else {
            fprintf(stderr, "UNDELETE does not know the switch %s. Try HELP UNDELETE\n", argv[i]);
            return 1;
        }
    }
    if (names == 0) {
        look(".");
    }
    for (int i = 1; i < argc; i++) {
        if (argv[i][0] != '/') {
            look(argv[i]);
        }
    }
    if (seen == 0 && !failed) {
        puts("There is no deleted file");
        return 1;
    }
    if (seen && !only_list) {
        printf("%d file%s back\n", back, back == 1 ? " is" : "s are");
    }
    return failed;
}
