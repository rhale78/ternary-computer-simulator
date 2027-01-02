/* WC - counts lines, words and characters.   WC [name ...] [/R]   or   command | WC */
#include <stdio.h>
#include <ctype.h>
#include <tools.h>

static int all_lines;
static int all_words;
static int all_characters;
static int files;
static int failed;

static void show(int lines, int words, int characters, const char *name)
{
    printf("%9d %9d %9d  %s\n", lines, words, characters, name);
}

static void count(FILE *f, const char *name)
{
    static char piece[BUFSIZ];
    int lines = 0;
    int words = 0;
    int characters = 0;
    int inside = 0;
    int last = '\n';
    int length;
    while ((length = fread(piece, 1, BUFSIZ, f)) > 0) {
        for (const char *p = piece; p < piece + length; p++) {
            int c = *p;
            if (c > ' ') {                 /* first what is most frequent */
                words += !inside;
                inside = 1;
            } else if (isspace(c)) {
                inside = 0;
                lines += c == '\n';
            } else if (!inside) {
                inside = 1;
                words++;
            }
        }
        characters += length;
        last = piece[length - 1];
    }
    if (last != '\n') {
        lines++;                           /* the last line has no end, but it is one */
    }
    show(lines, words, characters, name);
    all_lines += lines;
    all_words += words;
    all_characters += characters;
    files++;
}

static int visit(const char *path, struct dirent *entry)
{
    FILE *f = fopen(path, "r");
    if (f == NULL) {
        tool_error(path, errno);
        failed = 1;
        return 0;
    }
    count(f, path);
    fclose(f);
    return 0;
}

int main(int argc, char **argv)
{
    int named = 0;
    if (help_wanted(argc, argv, "WC")) {
        return 0;
    }
    if (tool_switches(argc, argv, "R", "WC") < 0) {
        return 2;
    }
    printf("    lines     words     chars\n");
    for (int i = 1; i < argc; i++) {
        if (argv[i]) {
            int found = tool_walk(argv[i], tool_has('R'), visit);
            named = 1;
            if (found <= 0) {
                tool_error(argv[i], found ? found : E_NOTFOUND);
                failed = 1;
            }
        }
    }
    if (!named) {
        count(stdin, "");
    } else if (files > 1) {
        show(all_lines, all_words, all_characters, "in all");
    }
    return failed;
}
