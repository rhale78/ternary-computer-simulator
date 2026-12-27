/* open.c - Enter on a file: programs start, texts open in the editor.

   In DESK every program gets a window of its own and FILES goes on at once: FILES opens a window with dos_winopen(),
   and DESK takes it over. On a whole screen the program takes the place of FILES until it ends. */
#include "files.h"

static int in_window(void)
{
    return con.console > 2;
}

void forget_children(void)
{
    struct procinfo p;
    int me = dos_getpid();
    for (int i = 0; in_window() && dos_procinfo(i, &p) > 0; i++) {
        if (p.parent == me && p.state == PROC_ENDED) {
            dos_wait(p.pid);           /* does not wait any more, it only fetches the exit code */
        }
    }
}

static int start_in_window(const char *path, char **argv, int large)
{
    int window = dos_winopen(large ? 80 : 76, large ? 24 : 19);
    int pid;
    if (window < 0) {
        return window;
    }
    pid = spawn_with(path, argv, SPAWN_ON(window), NULL);
    if (pid < 0) {
        dos_winclose(window);
    }
    while (dos_readkey(KEY_NOWAIT) > 0) {
        /* Reading a program takes a moment. Who presses Enter again meanwhile does not want it twice. */
    }
    return pid;
}

static int start_on_screen(const char *path, char **argv, int wait_for_key)
{
    int result;
    con_close();
    result = spawnv(P_WAIT, path, argv);
    if (wait_for_key && result >= 0) {
        printf("\nPress a key to go back to FILES.");
        fflush(stdout);
        dos_readkey(KEY_WAIT);
    }
    con_open();
    dos_cursor(CURSOR_HIDDEN);
    return result;
}

static void start(const char *path, char **argv, int full_screen)
{
    int result = in_window() ? start_in_window(path, argv, full_screen) : start_on_screen(path, argv, !full_screen);
    list_read(items[chosen].name);     /* the program may have changed something */
    paint_all();
    if (result < 0 && (in_window() || !path_exists(path))) {
        problem(path, result);
    }
}

void edit_item(void)
{
    char editor[PATH_MAX];
    char path[PATH_MAX];
    char *argv[3];
    if (item_count == 0 || items[chosen].folder) {
        return;
    }
    if (path_program("EDIT", editor) <= 0) {
        problem("EDIT", E_NOTFOUND);
        return;
    }
    item_path(path, &items[chosen]);
    argv[0] = "EDIT";
    argv[1] = path;
    argv[2] = NULL;
    start(editor, argv, 1);
}

static void run_item(int batch)
{
    char path[PATH_MAX];
    char *argv[4];
    char *shell = getenv("COMSPEC");
    item_path(path, &items[chosen]);
    argv[0] = path;
    argv[1] = NULL;
    if (batch) {                       /* a batch file is work for the shell */
        argv[0] = "COMMAND";
        argv[1] = "/C";
        argv[2] = path;
        argv[3] = NULL;
        shell = shell ? shell : "C:\\COMMAND.EXE";
    }
    start(batch ? shell : path, argv, 0);
}

/* Is it a text? The first part of it decides. */
static int looks_like_text(const char *path)
{
    char buffer[243];
    int handle = dos_open(path, O_READ);
    int count = handle < 0 ? 0 : dos_read(handle, buffer, sizeof(buffer));
    if (handle >= 0) {
        dos_close(handle);
    }
    for (int i = 0; i < count; i++) {
        if (buffer[i] < 32 && buffer[i] != '\n' && buffer[i] != '\r' && buffer[i] != '\t') {
            return 0;
        }
    }
    return 1;
}

static void open_folder(void)
{
    char old[PATH_MAX];
    char from[17];
    int up = strcmp(items[chosen].name, "..") == 0;
    int result;
    strcpy(old, here);
    strlcpy(from, path_name(here), sizeof(from));
    path_join(here, here, items[chosen].name);
    result = dos_chdir(here);
    if (result < 0) {
        strcpy(here, old);
        problem(items[chosen].name, result);
        return;
    }
    dos_getcwd(here);                  /* the system has worked out what C:\BIN\.. means */
    chosen = 0;
    result = list_read(up ? from : NULL);      /* going up, the bar stands on the folder that we come from */
    paint_all();
    if (result < 0) {
        problem(here, result);
    }
}

void open_item(void)
{
    char path[PATH_MAX];
    const char *extension;
    if (item_count == 0) {
        return;
    }
    if (items[chosen].folder) {
        open_folder();
        return;
    }
    extension = path_extension(items[chosen].name);
    item_path(path, &items[chosen]);
    if (stricmp(extension, ".EXE") == 0 || stricmp(extension, ".BAT") == 0) {
        run_item(stricmp(extension, ".BAT") == 0);
    } else if (looks_like_text(path)) {
        edit_item();
    } else {
        ask("Open", "This is neither a program nor a text.\nF3 shows what can be read of it.", "&OK", 0);
    }
}
