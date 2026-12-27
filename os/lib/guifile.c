/* guifile.c - what nearly every program with windows needs: read a file, save it, show the page of help. When something
   goes wrong the user is told here, so the program only looks at the result. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>
#include <gui.h>

int __gui_wait_in(int window, struct gui_event *e);
int __gui_above(int window);

static void complain(const char *title, const char *path, int error)
{
    char text[PATH_MAX + 60];
    snprintf(text, sizeof(text), "%s\n%s", path, strerror(error));
    gui_message(title, text, "&OK");
}

char *gui_load(const char *title, const char *path, int most, int *length)
{
    int file = dos_open(path, O_READ);
    int size = file < 0 ? file : dos_seek(file, 0, SEEK_END);
    int done = 0;
    char *text = NULL;
    if (size > most) {
        size = E_NOMEM;
    }
    if (size >= 0) {
        text = malloc(size + 1);
        dos_seek(file, 0, SEEK_SET);
        size = text ? size : E_NOMEM;
    }
    while (size >= 0 && done < size) {
        int part = dos_read(file, text + done, size - done);
        if (part <= 0) {
            size = part < 0 ? part : done;
            break;
        }
        done += part;
    }
    if (file >= 0) {
        dos_close(file);
    }
    if (size < 0) {
        free(text);
        complain(title, path, size);
        return NULL;
    }
    text[done] = 0;
    if (length) {
        *length = done;
    }
    return text;
}

/* The old file stays until the new one is complete. */
int gui_save(const char *title, const char *path, const char *data, int length)
{
    int file = dos_open(path, O_CREATE);
    int result = file < 0 ? file : length ? dos_write(file, data, length) : 0;
    if (result >= 0 && result < length) {
        result = E_DISKFULL;
    }
    if (file >= 0 && result < 0) {
        dos_discard(file);
    } else if (file >= 0) {
        result = dos_close(file);
    }
    if (result < 0) {
        complain(title, path, result);
        return 0;
    }
    return 1;
}

/* --- help ------------------------------------------------------------------------------------------------------------------- */

#define HELP_COLS 78
#define HELP_ROWS 18

static void show_page(int window, const char *text, int top, int rows)
{
    char line[HELP_COLS + 1];
    gui_clear(window, 1, WHITE);
    for (int row = 0; *text && row < top + rows; row++) {
        const char *end = strchr(text, '\n');
        int length = end ? end - text : strlen(text);
        if (row >= top) {
            strlcpy(line, text, length < HELP_COLS ? length + 1 : HELP_COLS);
            gui_draw(window, 1, 2, 2 + (row - top) * GUI_CELL_HEIGHT, line, BLACK);
        }
        text += length + (end != NULL);
    }
}

void gui_help(const char *name)
{
    char path[PATH_MAX];
    struct gui_event e;
    char *text;
    int lines = 0;
    int cols = 30;
    int rows;
    int top = 0;
    int window;
    snprintf(path, sizeof(path), "C:\\HELP\\%s.TXT", name);
    text = gui_load(name, path, 20000, NULL);
    if (text == NULL) {
        return;
    }
    for (char *p = text; *p; lines++) {
        char *end = strchr(p, '\n');
        int length = end ? end - p : strlen(p);
        cols = length > cols ? length : cols;
        p += length + (end != NULL);
    }
    cols = cols >= HELP_COLS ? HELP_COLS : cols + 1;
    rows = lines > HELP_ROWS ? HELP_ROWS : lines;
    window = gui_window(name, cols, rows + 3);
    if (window < 0) {
        free(text);
        return;
    }
    gui_control(window, 2, GUI_BUTTON, (cols - 10) / 2, rows + 1, 10, 1, "&OK");
    gui_control(window, 1, GUI_CANVAS, 0, 0, cols, rows, "");
    if (lines > rows) {
        gui_control(window, 3, GUI_LABEL, 1, rows + 1, 24, 1, "PgUp and PgDn: more");
    }
    show_page(window, text, 0, rows);
    __gui_above(window);
    while (__gui_wait_in(window, &e) > 0 && e.kind != GUI_CLICK && e.kind != GUI_CLOSE) {
        int code = e.kind == GUI_KEY ? KEY_CODE(e.a) : 0;
        int go = top;
        if (code == KEY_ESC || code == KEY_ENTER) {
            break;
        }
        go += code == KEY_DOWN ? 1 : code == KEY_UP ? -1 : code == KEY_PGDN ? rows - 1 : code == KEY_PGUP ? 1 - rows : 0;
        go += e.kind == GUI_MOUSE ? 3 * e.text[1] : 0;
        go = code == KEY_HOME ? 0 : code == KEY_END ? lines : go;
        go = go > lines - rows ? lines - rows : go;
        go = go < 0 ? 0 : go;
        if (go != top) {
            top = go;
            show_page(window, text, top, rows);
        }
    }
    gui_close(window);
    free(text);
}
