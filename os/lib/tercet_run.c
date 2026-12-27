/* tercet_run.c - run(command): another program, its exit code and what it writes. */
#include <tercet.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>

static int trouble(int error, int line)
{
    int mark = t_open(line);
    char *what = strerror(error);
    t_puts("run: ", 5);
    t_puts(what, strlen(what));
    t_kind = T_FILE;
    t_error_code = error;
    return t_fail(t_close(mark), line);
}

/* The input stands in a file: a pipe would hold only a part of it, and we want to read what the program writes meanwhile. */
static int input_file(int input, char *path)
{
    struct t_text *t = (struct t_text *)input;
    int handle;
    int count;
    if (input == 0) {
        return dos_open("NUL", O_READ);
    }
    for (int i = 0; ; i++) {               /* two programs at the same time need two names */
        char *folder = getenv("TEMP");
        struct dirent entry;
        path_join(path, folder ? folder : "C:\\", "RUN$");
        itoa(dos_getpid() + i, path + strlen(path), 10);
        strcat(path, ".$$$");
        if (dos_stat(path, &entry) < 0) {
            break;
        }
    }
    handle = dos_open(path, O_CREATE);
    if (handle < 0) {
        return handle;
    }
    dos_temporary(path);
    count = dos_write(handle, t->at, t->length);
    dos_close(handle);
    if (count < t->length) {
        return count < 0 ? count : E_DISKFULL;
    }
    return dos_open(path, O_READ);
}

int t_run(int command, int input, int line)
{
    char path[PATH_MAX + 20];
    char part[243];
    char *shell = getenv("COMSPEC");
    char *argv[4];
    int handles[3];
    int pipe[2];
    int result[2];
    int pid;
    int count;
    int mark;
    path[0] = 0;
    handles[0] = input_file(input, path);
    if (handles[0] < 0) {
        if (path[0]) {
            dos_delete(path);
        }
        trouble(handles[0], line);
    }
    count = dos_pipe(pipe);
    if (count < 0) {
        dos_close(handles[0]);
        trouble(count, line);
    }
    handles[1] = pipe[1];
    handles[2] = pipe[1];
    argv[0] = "COMMAND";
    argv[1] = "/C";
    argv[2] = ((struct t_text *)command)->at;
    argv[3] = NULL;
    pid = spawn_with(shell ? shell : "C:\\COMMAND.EXE", argv, SPAWN_FOREGROUND, handles);
    dos_close(handles[0]);
    dos_close(pipe[1]);                    /* or the pipe would never end */
    mark = t_open(line);
    if (pid >= 0) {
        while ((count = dos_read(pipe[0], part, sizeof(part))) > 0) {
            t_puts(part, count);
        }
    }
    dos_close(pipe[0]);
    result[0] = pid < 0 ? pid : dos_wait(pid);
    if (path[0]) {
        dos_delete(path);
    }
    result[1] = t_close(mark);
    if (pid < 0) {
        trouble(pid, line);
    }
    return t_tuple_words(1, 2, result);
}
