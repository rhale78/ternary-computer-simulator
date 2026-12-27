/* program.c - finding the programs on the disk and starting them in windows. */
#include "desk.h"

#define MOST_PROGRAMS 81
struct program programs[MOST_PROGRAMS];
int program_count;

static const char *folders[] = { "C:\\BIN", "C:\\SAMPLES" };

/* These draw a picture for a whole screen and look best in a large window. */
static const char *large[] = { "EDIT", "MAZE", "SCALE", "TICTAC", NULL };

static int compare_programs(const void *a, const void *b)
{
    return stricmp(((struct program *)a)->name, ((struct program *)b)->name);
}

void list_programs(int folder)
{
    struct find f;
    char pattern[40];
    program_count = 0;
    path_join(pattern, folders[folder], "*.EXE");
    for (int ok = find_first(&f, pattern); ok > 0 && program_count < MOST_PROGRAMS; ok = find_next(&f)) {
        struct program *p = &programs[program_count];
        strlcpy(p->name, f.name, sizeof(p->name));
        *path_extension(p->name) = 0;
        p->folder = folder;
        if (stricmp(p->name, "DESK") != 0) {               /* a desktop does not run in its own window */
            program_count++;
        }
    }
    if (program_count) {
        qsort(programs, program_count, sizeof(struct program), compare_programs);
    }
}

static struct win *start(const char *label, const char *path, char **argv, int cols, int rows, int state)
{
    struct win *w = window_new(label, cols, rows, state);
    int pid;
    if (w == NULL) {
        return NULL;
    }
    pid = spawn_with(path, argv, SPAWN_ON(w->number), NULL);
    if (pid < 0) {
        char text[120];
        window_drop(w);
        snprintf(text, sizeof(text), "%.50s cannot be started:\n%s.", path, strerror(pid));
        message("Problem", text, "&OK", 0);
        return NULL;
    }
    w->child = pid;
    return w;
}

static char *shell(void)
{
    char *path = getenv("COMSPEC");
    return path ? path : "C:\\COMMAND.EXE";
}

struct win *start_terminal(void)
{
    char *argv[2];
    argv[0] = "COMMAND";
    argv[1] = NULL;
    return start("Terminal", shell(), argv, 70, 16, S_NORMAL);      /* 70 columns: PS fits */
}

/* Through the shell, so that pipes, DIR and batch files work as well. */
void start_command(const char *line)
{
    char *argv[4];
    argv[0] = "COMMAND";
    argv[1] = "/C";
    argv[2] = (char *)line;
    argv[3] = NULL;
    start(line, shell(), argv, 76, 19, S_NORMAL);
}

void start_named(const char *name, int state)
{
    char path[PATH_MAX];
    char *argv[2];
    char text[80];
    argv[0] = (char *)name;
    argv[1] = NULL;
    if (path_program(name, path) <= 0) {
        snprintf(text, sizeof(text), "%s is not on the disk.", name);
        message("Problem", text, "&OK", 0);
        return;
    }
    start(name, path, argv, 76, 19, state);
}

/* A sample starts in its own folder, because some of them look for files there. */
void start_program(int index)
{
    char path[PATH_MAX];
    char here[PATH_MAX];
    char name[18];
    char *argv[2];
    int state = S_NORMAL;
    int folder = programs[index].folder;
    strcpy(name, programs[index].name);
    for (int i = 0; large[i]; i++) {
        if (strcmp(name, large[i]) == 0) {
            state = S_LARGE;
        }
    }
    argv[0] = name;
    argv[1] = NULL;
    path_join(path, folders[folder], name);
    strlcat(path, ".EXE", PATH_MAX);
    dos_getcwd(here);
    if (folder == 1) {
        dos_chdir(folders[folder]);
    }
    start(name, path, argv, 76, 19, state);
    dos_chdir(here);
}
