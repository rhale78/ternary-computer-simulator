/* FILES1.C - arguments, a file read line by line, a file written */
#include <stdio.h>
#include <string.h>

int main(int argc, char **argv)
{
    FILE *in;
    FILE *out;
    char line[100];
    int lines = 0;
    int longest = 0;

    if (argc < 2) {
        fprintf(stderr, "usage: FILES1 file\n");
        return 1;
    }
    in = fopen(argv[1], "r");
    if (in == NULL) {
        fprintf(stderr, "cannot open %s\n", argv[1]);
        return 2;
    }
    while (fgets(line, sizeof(line), in) != NULL) {
        lines++;
        if ((int)strlen(line) > longest) {
            longest = strlen(line);
        }
    }
    fclose(in);
    printf("%s: %d lines, the longest has %d characters\n", argv[1], lines, longest);
    out = fopen("REPORT.TXT", "w");
    fprintf(out, "%d lines\n", lines);
    fclose(out);
    return 0;
}
