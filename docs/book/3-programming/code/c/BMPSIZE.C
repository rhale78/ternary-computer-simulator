/* BMPSIZE.C - how large is a picture? The head of a .BMP file has the answer. */
#include <stdio.h>
#include <binary.h>

#define HEAD 26

int main(int argc, char **argv)
{
    char head[HEAD];
    int width;
    int height;
    FILE *in;
    int count;

    if (argc < 2 || (in = fopen(argv[1], "r")) == NULL) {
        fprintf(stderr, "usage: BMPSIZE file\n");
        return 1;
    }
    count = fread(head, 1, HEAD, in);
    fclose(in);
    if (count < HEAD || head[0] != 'B' || head[1] != 'M') {
        fprintf(stderr, "this is no .BMP file\n");
        return 2;
    }
    if (!bin_read(&width, head + 18, 4, BIN_SIGNED) || !bin_read(&height, head + 22, 4, BIN_SIGNED)) {
        fprintf(stderr, "no picture is that large\n");
        return 2;
    }
    printf("%d wide, %d high\n", width, height);
    return 0;
}
