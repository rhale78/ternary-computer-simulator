/* SORT - sorts lines.   SORT [/R] [/N] [/U] [/+column] [name]   or   command | SORT */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>

static int backwards;
static int by_number;
static int unique;
static int column = 1;

/* The part of a line that counts. Lines that are too short sort first. */
static char *key_of(char *line)
{
    for (int i = 1; i < column && *line; i++) {
        line++;
    }
    return line;
}

static int compare(const void *a, const void *b)
{
    char *x = key_of(*(char **)a);
    char *y = key_of(*(char **)b);
    int order;
    if (by_number) {
        order = atoi(x) <=> atoi(y);
    } else {
        order = stricmp(x, y);
    }
    return backwards ? -order : order;
}

/* "/R", "/R/U", "/+9" : sets the switches in a word. Returns 0 for an ordinary word, -1 for an unknown switch. */
static int take_switches(const char *word)
{
    if (*word != '/' || strchr(word + 1, '\\')) {
        return 0;
    }
    while (*word == '/') {
        int letter = toupper(word[1]);
        char *end = (char *)word + 2;
        switch (letter) {
        case 'R': backwards = 1; break;
        case 'N': by_number = 1; break;
        case 'U': unique = 1; break;
        case '+': column = strtol(word + 2, &end, 10); break;
        default:  end = NULL;
        }
        if (end == NULL || *end && *end != '/') {
            if (isalpha(letter) && (word[2] == 0 || word[2] == '/')) {
                fprintf(stderr, "SORT does not know the switch /%c. Try HELP SORT\n", letter);
                return -1;
            }
            return 0;                      /* a path such as /T/LIST.TXT */
        }
        word = end;
    }
    return 1;
}

/* Reads everything into one block of memory that grows by a factor of three. */
static char *read_all(FILE *f, int *length)
{
    int room = 6561;
    int used = 0;
    char *text = malloc(room);
    while (text) {
        int count = fread(text + used, 1, room - used - 1, f);
        if (count == 0) {
            break;
        }
        used += count;
        if (used == room - 1) {
            char *larger = realloc(text, room * 3);
            if (larger == NULL) {
                free(text);
                return NULL;
            }
            text = larger;
            room *= 3;
        }
    }
    *length = used;
    return text;
}

/* Cuts the text into lines and returns a list of pointers to them. */
static char **cut_lines(char *text, int length, int *count)
{
    int lines = 0;
    char **list;
    char *p;
    text[length] = 0;
    for (p = text; *p; p++) {
        lines += *p == '\n';
    }
    list = malloc((lines + 1) * sizeof(char *));
    if (list == NULL) {
        return NULL;
    }
    lines = 0;
    p = text;
    while (p < text + length) {
        char *end = strchr(p, '\n');
        list[lines++] = p;
        if (end == NULL) {
            break;
        }
        *end = 0;
        if (end > p && end[-1] == '\r') {
            end[-1] = 0;
        }
        p = end + 1;
    }
    *count = lines;
    return list;
}

int main(int argc, char **argv)
{
    char *name = NULL;
    FILE *f = stdin;
    char *text;
    char **lines;
    int length;
    int count;
    if (help_wanted(argc, argv, "SORT")) {
        return 0;
    }
    for (int i = 1; i < argc; i++) {
        int switches = take_switches(argv[i]);
        if (switches < 0) {
            return 2;
        }
        if (switches == 0 && name) {
            fprintf(stderr, "SORT takes only one file. TYPE A.TXT B.TXT | SORT sorts several together\n");
            return 2;
        }
        if (switches == 0) {
            name = argv[i];
        }
    }
    if (name) {
        f = fopen(name, "r");
        if (f == NULL) {
            perror(name);
            return 1;
        }
    }
    text = read_all(f, &length);
    lines = text ? cut_lines(text, length, &count) : NULL;
    if (lines == NULL) {
        fprintf(stderr, "SORT: the text does not fit into memory\n");
        return 1;
    }
    qsort(lines, count, sizeof(char *), compare);
    for (int i = 0; i < count; i++) {
        if (!unique || i == 0 || compare(&lines[i - 1], &lines[i]) != 0) {
            puts(lines[i]);
        }
    }
    return 0;
}
