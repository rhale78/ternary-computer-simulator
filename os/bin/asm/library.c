/* library.c - LIBC.ASM is large, and a program needs little of it. LIBC.IDX beside it is a sorted list
       name offset length
   of every label, so a missing function is looked up as in a telephone book and only its own .func block is read. */
#include "asm.h"

char library_path[PATH_MAX] = "C:\\LIB\\";

static char *directory;                /* the text of LIBC.IDX, or NULL */
static int size;
static int handle;
static int number;                     /* of the file, for messages */

static char *load_index(const char *path)
{
    char *text;
    int file = dos_open(path, O_READ);
    if (file < 0) {
        return NULL;
    }
    size = dos_seek(file, 0, SEEK_END);
    dos_seek(file, 0, SEEK_SET);
    text = get_memory(size + 2);
    size = dos_read(file, text + 1, size);
    text[0] = '\n';                    /* so that every line has one before it */
    text[size + 1] = '\n';
    dos_close(file);
    return text + 1;
}

/* Finds LIBC.ASM. Without an index it is simply read as one more source. */
int library_open(void)
{
    char path[PATH_MAX];
    path_join(path, library_path, "LIBC.IDX");
    directory = load_index(path);
    path_join(path, library_path, "LIBC.ASM");
    if (directory) {
        handle = dos_open(path, O_READ);
        number = file_number(path);
        return handle >= 0;
    }
    source_start();
    size = read_file(path);
    source_end();
    return size;
}

int library_fetch(struct name *name)
{
    char *low = directory;
    char *high = directory + size;
    int offset;
    int length;
    char *text;
    while (low < high) {
        char *line = low + (high - low) / 2;
        char *a = name->text;
        char *b;
        while (line[-1] != '\n') {
            line--;
        }
        b = line;
        while (*a && *a == *b) {
            a++;
            b++;
        }
        if (*a == 0 && *b == ' ') {
            offset = strtol(b + 1, &b, 10);
            length = strtol(b + 1, &b, 10);
            text = get_memory(length + 1);
            dos_seek(handle, offset, SEEK_SET);
            if (dos_read(handle, text, length) != length) {
                fatal("LIBC.ASM and LIBC.IDX in %s do not belong together.", library_path);
            }
            text[length] = '\n';
            source_start();
            read_text(text, length + 1, number, 0);
            source_end();
            free(text);
            return 1;
        }
        if (*a > *b) {
            while (*line++ != '\n') {
            }
            low = line;
        } else {
            high = line;
        }
    }
    return 0;
}
