/* FC - compares two files.   FC a b [/B] [/I]
   Text is compared by lines: after a difference FC looks for the next place where the files agree again.
   /B compares tryte by tryte, /I ignores the difference between capitals and small letters. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>

#define LOOK_AHEAD 81                      /* how many lines a difference may be long */

struct text {
    char *name;
    char *data;
    int  size;
    char **line;
    int  count;
};

static int ignore_case;

static int load(struct text *t, char *name)
{
    struct dirent entry;
    FILE *f = fopen(name, "r");
    t->name = name;
    if (f == NULL || dos_stat(name, &entry) < 0) {
        perror(name);
        return 0;
    }
    t->data = malloc(entry.size + 1);
    if (t->data == NULL) {
        fprintf(stderr, "%s does not fit into memory\n", name);
        return 0;
    }
    t->size = fread(t->data, 1, entry.size, f);
    t->data[t->size] = 0;
    fclose(f);
    return 1;
}

static int cut_lines(struct text *t)
{
    char *p;
    t->count = 1;
    for (p = t->data; *p; p++) {
        t->count += *p == '\n';
    }
    t->line = malloc(t->count * sizeof(char *));
    if (t->line == NULL) {
        return 0;
    }
    t->count = 0;
    p = t->data;
    while (*p) {
        char *end = p + strcspn(p, "\n");
        t->line[t->count++] = p;
        p = end;
        if (*end) {
            *end = 0;
            p++;
        }
    }
    return 1;
}

static int same_line(struct text *a, int i, struct text *b, int j)
{
    if (i >= a->count || j >= b->count) {
        return i >= a->count && j >= b->count;          /* both at the end count as the same */
    }
    return (ignore_case ? stricmp(a->line[i], b->line[j]) : strcmp(a->line[i], b->line[j])) == 0;
}

/* One agreeing line may be chance (an empty one, a brace), so two in a row are asked for. */
static int agree(struct text *a, int i, struct text *b, int j)
{
    return same_line(a, i, b, j) && same_line(a, i + 1, b, j + 1);
}

/* Finds the nearest place where both go on alike: tries all pairs in the order of their distance. */
static void find_agreement(struct text *a, int *i, struct text *b, int *j)
{
    for (int distance = 1; distance <= 2 * LOOK_AHEAD; distance++) {
        for (int skip = 0; skip <= distance; skip++) {
            if (*i + skip <= a->count && *j + distance - skip <= b->count &&
                agree(a, *i + skip, b, *j + distance - skip)) {
                *i += skip;
                *j += distance - skip;
                return;
            }
        }
    }
    *i = a->count;
    *j = b->count;
}

static void show_part(struct text *t, int from, int to)
{
    printf("***** %s\n", t->name);
    for (int i = from; i < to; i++) {
        printf("%5d: %s\n", i + 1, t->line[i]);
    }
}

static int compare_text(struct text *a, struct text *b)
{
    int i = 0;
    int j = 0;
    int differences = 0;
    while (i < a->count || j < b->count) {
        int from_i = i;
        int from_j = j;
        if (same_line(a, i, b, j)) {
            i++;
            j++;
            continue;
        }
        find_agreement(a, &i, b, &j);
        show_part(a, from_i, i);
        show_part(b, from_j, j);
        puts("*****\n");
        differences++;
    }
    return differences;
}

static int compare_trytes(struct text *a, struct text *b)
{
    int both = a->size < b->size ? a->size : b->size;
    int differences = 0;
    for (int i = 0; i < both; i++) {
        if (a->data[i] != b->data[i]) {
            if (differences++ < 100) {
                printf("%8d: %6d %6d   %09t %09t\n", i, a->data[i], b->data[i], a->data[i], b->data[i]);
            }
        }
    }
    if (differences > 100) {
        printf("... and %d more\n", differences - 100);
    }
    if (a->size != b->size) {
        printf("%s has %d trytes, %s has %d\n", a->name, a->size, b->name, b->size);
        differences++;
    }
    return differences;
}

int main(int argc, char **argv)
{
    static struct text a;
    static struct text b;
    char *names[2];
    int given = 0;
    int by_trytes = 0;
    int differences;
    char *extension;
    if (help_wanted(argc, argv, "FC")) {
        return 0;
    }
    for (int i = 1; i < argc; i++) {
        if (stricmp(argv[i], "/B") == 0) {
            by_trytes = 1;
        } else if (stricmp(argv[i], "/I") == 0) {
            ignore_case = 1;
        } else if (argv[i][0] == '/' && argv[i][1] && argv[i][2] == 0) {
            fprintf(stderr, "FC does not know the switch /%c. Try HELP FC\n", toupper(argv[i][1]));
            return 2;
        } else if (given < 2) {
            names[given++] = argv[i];
        }
    }
    if (given < 2) {
        fprintf(stderr, "FC needs two files. Try HELP FC\n");
        return 2;
    }
    if (!load(&a, names[0]) || !load(&b, names[1])) {
        return 2;
    }
    extension = path_extension(names[0]);
    if (by_trytes || stricmp(extension, ".EXE") == 0) {
        differences = compare_trytes(&a, &b);
    } else {
        if (!cut_lines(&a) || !cut_lines(&b)) {
            fprintf(stderr, "Not enough memory\n");
            return 2;
        }
        differences = compare_text(&a, &b);
    }
    if (differences == 0) {
        puts("The files are the same");
    }
    return differences ? 1 : 0;
}
