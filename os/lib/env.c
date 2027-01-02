/* env.c - environment variables, and starting other programs with them. */
#include <stdlib.h>
#include <string.h>
#include <stdarg.h>
#include <dos.h>
#include "internal.h"

#define ENV_STEP 27

static int env_room;                       /* 0 while __environ still points at what the kernel gave us */

static int count_strings(char **list)
{
    int count = 0;
    while (list && list[count]) {
        count++;
    }
    return count;
}

/* The index of a variable, or -1. */
static int env_find(const char *name, int length)
{
    int i;
    for (i = 0; __environ && __environ[i]; i++) {
        if (strnicmp(__environ[i], name, length) == 0 && __environ[i][length] == '=') {
            return i;
        }
    }
    return -1;
}

char *getenv(const char *name)
{
    int length = strlen(name);
    int i = env_find(name, length);
    return i < 0 ? NULL : __environ[i] + length + 1;
}

char *envstring(int index)
{
    return index < count_strings(__environ) ? __environ[index] : NULL;
}

/* Moves the list into memory of our own, with room for one more. */
static int env_grow(int count)
{
    char **list;
    if (count + 1 < env_room) {
        return 1;
    }
    list = malloc((count + ENV_STEP) * sizeof(char *));
    if (list == NULL) {
        return 0;
    }
    if (count) {
        memcpy(list, __environ, count * sizeof(char *));
    }
    list[count] = NULL;
    if (env_room) {
        free(__environ);
    }
    env_room = count + ENV_STEP;
    __environ = list;
    return 1;
}

int setenv(const char *name, const char *value)
{
    int length = strlen(name);
    int count = count_strings(__environ);
    int i = env_find(name, length);
    char *text;
    if (length == 0 || strchr(name, '=')) {
        return errno = E_INVALID;
    }
    if (value == NULL || *value == 0) {    /* remove: the last one fills the gap */
        if (i >= 0) {
            __environ[i] = __environ[count - 1];
            __environ[count - 1] = NULL;
        }
        return 0;
    }
    text = malloc(length + strlen(value) + 2);
    if (text == NULL || !env_grow(count)) {
        return errno = E_NOMEM;
    }
    memcpy(text, name, length);
    text[length] = '=';
    strcpy(text + length + 1, value);
    if (i < 0) {
        __environ[count] = text;
        __environ[count + 1] = NULL;
    } else {
        /* The old text is not freed: somebody may still hold what getenv returned. */
        __environ[i] = text;
    }
    return 0;
}

/* The program was built with a shared library that is not in C:\STORE. STORE looks for it; it has none itself, so this ends. */
static int fetch_libraries(const char *path)
{
    char *words[5];
    int pid;
    words[0] = "STORE";
    words[1] = "GET";
    words[2] = (char *)path;
    words[3] = "/Q";
    words[4] = NULL;
    pid = dos_spawn("C:\\BIN\\STORE.EXE", words, SPAWN_FOREGROUND, NULL);
    return pid > 0 && dos_wait(pid) == 0;
}

/* Builds the list  arguments, marker, environment, NULL  and starts the program with it. __libc_start of the
   new program takes the list apart again. The kernel only copies strings. */
int spawn_with(const char *path, char **argv, int flags, int *handles)
{
    static char mark[2] = { __ENV_MARK, 0 };
    int arguments = count_strings(argv);
    int variables = count_strings(__environ);
    char **list = malloc((arguments + variables + 2) * sizeof(char *));
    int pid;
    if (list == NULL) {
        return errno = E_NOMEM;
    }
    memcpy(list, argv, arguments * sizeof(char *));
    list[arguments] = mark;
    if (variables) {
        memcpy(list + arguments + 1, __environ, variables * sizeof(char *));
    }
    list[arguments + variables + 1] = NULL;
    if (__flush_files) {
        (*__flush_files)();                /* our output so far must come before the output of the child */
    }
    pid = dos_spawn(path, list, flags, handles);
    if (pid == E_LIBRARY && fetch_libraries(path)) {
        pid = dos_spawn(path, list, flags, handles);
    }
    free(list);
    if (pid < 0) {
        errno = pid;
    }
    return pid;
}

int spawnv(int mode, const char *path, char **argv)
{
    int pid = spawn_with(path, argv, mode == P_WAIT ? SPAWN_FOREGROUND : SPAWN_BACKGROUND, NULL);
    return pid < 0 || mode != P_WAIT ? pid : dos_wait(pid);
}

int spawnl(int mode, const char *path, ...)
{
    char *argv[27];
    int count = 0;
    va_list args;
    va_start(args, path);
    while (count < 26 && (argv[count] = va_arg(args, char *))) {
        count++;
    }
    argv[count] = NULL;
    va_end(args);
    return spawnv(mode, path, argv);
}

int system(const char *command)
{
    char *shell = getenv("COMSPEC");
    return spawnl(P_WAIT, shell ? shell : "C:\\COMMAND.EXE", "COMMAND", "/C", command, NULL);
}
