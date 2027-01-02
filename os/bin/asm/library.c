/* library.c - LIBC.ASM is large, and a program needs little of it. LIBC.IDX beside it is a sorted list
       name offset length
   of every label, so a missing function is looked up as in a telephone book and only its own .func block is read. */
#include "asm.h"

char library_path[PATH_MAX] = "C:\\LIB\\";

static char *directory;                /* the text of LIBC.IDX, or NULL */
static int directory_size;
static int handle;
static int number;                     /* of the file, for messages */

char *load_index(const char *path, int *length)
{
    char *text;
    int size;
    int file = dos_open(path, O_READ);
    if (file < 0) {
        return NULL;
    }
    size = dos_seek(file, 0, SEEK_END);
    dos_seek(file, 0, SEEK_SET);
    text = get_memory(size + 2);
    size = dos_read(file, text + 1, size);
    if (size < 0) {
        fatal("Cannot read %s: %s.", path, strerror(size));
    }
    text[0] = '\n';                    /* so that every line has one before it */
    text[size + 1] = '\n';
    *length = size;
    dos_close(file);
    return text + 1;
}

/* Finds LIBC.ASM. Without an index it is simply read as one more source. */
int library_open(void)
{
    char path[PATH_MAX];
    int size;
    path_join(path, library_path, "LIBC.IDX");
    directory = load_index(path, &directory_size);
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

char *find_line(char *index, int size, struct name *name)
{
    char *low = index;
    char *high = index + size;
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
            return b + 1;
        }
        if (*a > *b) {
            while (*line++ != '\n') {
            }
            low = line;
        } else {
            high = line;
        }
    }
    return NULL;
}

int library_fetch(struct name *name)
{
    int offset;
    int length;
    char *text;
    char *line = find_line(directory, directory_size, name);
    if (line == NULL) {
        return 0;
    }
    offset = strtol(line, &line, 10);
    length = strtol(line + 1, &line, 10);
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
