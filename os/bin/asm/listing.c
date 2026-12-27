/* listing.c - ASM -l: the sources again, with the address and the trytes in front of every line. The trytes are read
   back from the finished program, so what the listing shows is what runs. */
#include "asm.h"

#define MOST_TRYTES 4

static char *image;
static struct spot *next[2];           /* the sources are listed in the order they were read, like the spots */

static int end_of_spot(int s, struct spot *spot)
{
    struct spot *after = (struct spot *)spots[s].items + spots[s].count;
    return final_address(s, spot + 1 < after ? spot[1].at : section_size(s));
}

/* Prints "address trytes" for the line, or blanks. */
static void print_code(FILE *out, int file, int line)
{
    int shown = 0;
    for (int s = 0; s < 2 && !shown; s++) {
        struct spot *spot = next[s];
        struct spot *after = (struct spot *)spots[s].items + spots[s].count;
        int address;
        int length;
        while (spot < after && (spot->file < file || spot->file == file && spot->line < line)) {
            spot++;                    /* made by a macro or an include */
        }
        next[s] = spot;
        if (spot >= after || spot->file != file || spot->line != line) {
            continue;
        }
        address = final_address(s, spot->at);
        length = end_of_spot(s, spot) - address;
        if (length <= 0) {
            continue;                  /* the function is not used */
        }
        fprintf(out, "%06d", address);
        while (shown < MOST_TRYTES && shown < length) {
            fprintf(out, " %5d", image[address + shown]);
            shown++;
        }
        fprintf(out, length > MOST_TRYTES ? "+" : " ");
        next[s] = spot + 1;
    }
    if (shown == 0) {
        fprintf(out, "%7s", "");
    }
    fprintf(out, "%*s", 6 * (MOST_TRYTES - shown), "");
}

void write_listing(const char *path, const char *program, char **sources, int count)
{
    static char text[365];
    FILE *in;
    FILE *out = fopen(path, "w");
    int handle = dos_open(program, O_READ);
    if (out == NULL) {
        fatal("Cannot write %s.", path);
    }
    image = get_memory(data_end + 1);
    dos_seek(handle, 27, SEEK_SET);
    dos_read(handle, image, data_end);
    dos_close(handle);
    for (int s = 0; s < 2; s++) {
        next[s] = (struct spot *)spots[s].items;
    }
    for (int i = 0; i < count; i++) {
        int number = file_number(sources[i]);
        int line = 0;
        int starts = 1;
        in = fopen(sources[i], "r");
        if (in == NULL) {
            continue;
        }
        fprintf(out, "%s\n\n", sources[i]);
        while (fgets(text, sizeof(text), in)) {
            if (starts) {
                print_code(out, number, ++line);
                fprintf(out, "%5d  ", line);
            }
            fputs(text, out);
            starts = text[strlen(text) - 1] == '\n';       /* or a long line goes on */
        }
        fprintf(out, "\n");
        fclose(in);
    }
    if (fflush(out) != 0 || ferror(out)) {
        int error = errno;
        if (dos_discard(out->handle) < 0) {
            dos_delete(path);          /* there is no way back */
        }
        fatal("Cannot write %s: %s.", path, strerror(error));
    }
    fclose(out);
}
