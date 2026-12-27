/* help.c - the answer to /? : every command has a text file in C:\HELP. */
#include <dos.h>
#include <stdio.h>
#include <string.h>

int help_wanted(int argc, char **argv, const char *name)
{
    char path[PATH_MAX];
    char line[90];
    FILE *f;
    int i = 1;
    while (i < argc && strcmp(argv[i], "/?") != 0) {
        i++;
    }
    if (i >= argc) {
        return 0;
    }
    snprintf(path, sizeof(path), "C:\\HELP\\%s.TXT", name);
    f = fopen(path, "r");
    if (f == NULL) {
        printf("There is no help file %s\n", path);
        return 1;
    }
    while (fgets(line, sizeof(line), f)) {
        fputs(line, stdout);
    }
    fclose(f);
    return 1;
}
