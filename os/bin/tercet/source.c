/* source.c - reads the files of a program. */
#include "tct.h"

char *file_text[MOST_FILES];
char *file_name[MOST_FILES];
int file_count;

int read_source(const char *path, const char *shown)
{
    int handle = dos_open(path, O_READ);
    int size;
    int count = 0;
    int got;
    char *text;
    if (handle < 0) {
        return -1;
    }
    if (file_count == MOST_FILES) {
        fatal("more than %d files", MOST_FILES);
    }
    size = dos_seek(handle, 0, SEEK_END);
    dos_seek(handle, 0, SEEK_SET);
    if (size < 0) {
        size = 0;
    }
    text = get(size + 3);
    while (count < size && (got = dos_read(handle, text + count, size - count)) > 0) {
        count += got;
    }
    dos_close(handle);
    text[count] = '\n';                /* so every line has an end, and the text has a 0 behind that */
    text[count + 1] = 0;
    file_text[file_count] = text;
    file_name[file_count] = copy_text(shown, strlen(shown));
    return file_count++;
}
