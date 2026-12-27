/* WHICH - what runs when a name is typed.   WHICH name [name ...] [/A] */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>
#include <tools.h>

/* The commands of os/command/run.c. A test compares the two. */
static char *inside[] = {
    "CALL", "CD", "CHDIR", "CLS", "COPY", "DATE", "DEL", "DIR", "ECHO", "ERASE", "EXIT", "FOR", "GOTO", "HELP", "IF",
    "KILL", "MD", "MKDIR", "PATH", "PAUSE", "PROMPT", "RD", "REM", "REN", "RENAME", "RMDIR", "SET", "SHIFT", "TIME",
    "TYPE", "VER", "VOL", NULL
};

static int is_command(const char *name)
{
    for (int i = 0; inside[i]; i++) {
        if (stricmp(name, inside[i]) == 0) {
            return 1;
        }
    }
    return 0;
}

/* A program from CC /B says so in its header, see docs/toolchain/file-formats.md. */
static void show_file(const char *path)
{
    char full[PATH_MAX];
    char header[27];
    int file = dos_open(path, O_READ);
    int checked = file >= 0 && dos_read(file, header, 27) == 27 && header[0] == 'T' && header[1] == 'X' && header[20];
    if (file >= 0) {
        dos_close(file);
    }
    path_full(full, path);
    printf("%s%s\n", full, checked ? " (built with checks)" : "");
}

/* The name in one folder, with each ending the shell knows. */
static int show_in(const char *folder, const char *name)
{
    static char *endings[] = { ".EXE", ".BAT" };
    char path[PATH_MAX];
    int found = 0;
    char *extension = path_extension(name);
    int whole = stricmp(extension, ".EXE") == 0 || stricmp(extension, ".BAT") == 0;
    for (int i = 0; i < (whole ? 1 : 2); i++) {
        path_join(path, folder, name);
        if (!whole) {
            strlcat(path, endings[i], PATH_MAX);
        }
        if (path_exists(path) && !path_isdir(path)) {
            show_file(path);
            found++;
        }
    }
    return found;
}

static int show_all(const char *name)
{
    char folder[PATH_MAX];
    char *path = getenv("PATH");
    int found = 0;
    if (is_command(name)) {
        printf("%s is a command of the shell\n", name);
        found++;
    }
    if (path_name(name) != name) {
        path_folder(name, folder);
        return found + show_in(folder, path_name(name));
    }
    found += show_in(".", name);
    while (path && *path) {
        int length = strcspn(path, ";");
        strlcpy(folder, path, length + 1 < PATH_MAX ? length + 1 : PATH_MAX);
        if (length && !tool_sameplace(folder, ".")) {
            found += show_in(folder, name);
        }
        path += length + (path[length] == ';');
    }
    return found;
}

static int show_first(const char *name)
{
    char path[PATH_MAX];
    if (is_command(name)) {
        printf("%s is a command of the shell\n", name);
        return 1;
    }
    if (!path_program(name, path)) {
        return 0;
    }
    show_file(path);
    return 1;
}

int main(int argc, char **argv)
{
    int named = 0;
    int missing = 0;
    if (help_wanted(argc, argv, "WHICH")) {
        return 0;
    }
    if (tool_switches(argc, argv, "A", "WHICH") < 0) {
        return 2;
    }
    for (int i = 1; i < argc; i++) {
        if (argv[i] == NULL || *argv[i] == 0) {
            continue;
        }
        named = 1;
        strupr(argv[i]);
        if (!(tool_has('A') ? show_all(argv[i]) : show_first(argv[i]))) {
            fflush(stdout);
            fprintf(stderr, "%s is not found here or along PATH\n", argv[i]);
            missing = 1;
        }
    }
    if (!named) {
        fprintf(stderr, "WHICH needs the name of a command. Try HELP WHICH\n");
        return 2;
    }
    return missing;
}
