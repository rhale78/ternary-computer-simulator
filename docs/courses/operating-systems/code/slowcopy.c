/* slowcopy.c - copy a file the slow way: every tryte goes through the program.
   Usage: slowcopy from to */
#include <stdio.h>

int main(int argc, char **argv)
{
    char block[729];
    FILE *in;
    FILE *out;
    int count;
    int total;

    if (argc < 3) {
        printf("usage: slowcopy from to\n");
        return 1;
    }
    in = fopen(argv[1], "rb");
    out = fopen(argv[2], "wb");
    if (in == NULL || out == NULL) {
        printf("cannot open the files\n");
        return 1;
    }
    total = 0;
    while ((count = fread(block, 1, 729, in)) > 0) {
        fwrite(block, 1, count, out);
        total = total + count;
    }
    fclose(in);
    fclose(out);
    printf("%d trytes copied\n", total);
    return 0;
}
