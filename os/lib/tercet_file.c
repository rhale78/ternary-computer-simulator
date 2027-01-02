/* tercet_file.c - whole files as texts, and the screen. A mistake with a file is one of the kind `file`. */
#include <tercet.h>
#include <string.h>
#include <dos.h>

static int trouble(int name, int error, int line)
{
    int mark = t_open(line);
    struct t_text *t = (struct t_text *)name;
    char *what = strerror(error);
    t_puts(t->at, t->length);
    t_puts(": ", 2);
    t_puts(what, strlen(what));
    t_kind = T_FILE;
    t_error_code = error;
    return t_fail(t_close(mark), line);
}

static int put_file(int name, int text, int line, int how)
{
    struct t_text *t = (struct t_text *)text;
    int handle = dos_open(((struct t_text *)name)->at, how);
    int count;
    int error = 0;
    if (handle < 0) {
        return trouble(name, handle, line);
    }
    count = dos_write(handle, t->at, t->length);
    if (count < t->length) {
        error = count < 0 ? count : E_DISKFULL;
        dos_discard(handle);                       /* the old file stays */
        return trouble(name, error, line);
    }
    error = dos_close(handle);
    if (error < 0) {
        return trouble(name, error, line);
    }
    return __t_output ? (*__t_output)('f', name, t->at, t->length) : 0;
}

int t_save(int name, int text, int line)       { return put_file(name, text, line, O_CREATE); }
int t_append(int name, int text, int line)     { return put_file(name, text, line, O_APPEND); }

int t_delete(int name, int line)
{
    int error = dos_delete(((struct t_text *)name)->at);
    return error < 0 ? trouble(name, error, line) : 0;
}

/* beep() with a side, and perhaps an envelope */
void t_beep(int hertz, int ms, int side, int steps, int line)
{
    if (dos_note(hertz, ms, side, steps) == E_INVALID) {
        t_failc(hertz < 0 || ms < 0 ? "a tone needs a frequency in hertz and a time in milliseconds"
                                    : "the side goes from -1 to 1, and an envelope has 16 trits", line);
    }
}

/* A colour is 9 * red + 3 * green + blue, each -1, 0 or 1. */
int t_colour(int letters, int ground)
{
    return dos_setcolor(letters + 27 * ground);
}
