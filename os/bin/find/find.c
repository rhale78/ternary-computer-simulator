/* FIND - prints the lines that contain a text.   FIND "text" [name ...] [/I] [/N] [/C] [/V]
   Ends with 0 when something was found, else 1, so a batch file can test it with IF ERRORLEVEL. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>

static char *wanted;
static int ignore_case;
static int numbers;
static int only_count;
static int inverted;
static int found_any;

static char *line;                         /* grows with the longest line */
static int room;

/* Reads a whole line, however long. Returns its length, 0 at the end of the file, or -1 without memory for it. */
static int read_line(FILE *f)
{
    int length = 0;
    int c;
    while ((c = getc(f)) != EOF) {
        if (length + 1 >= room) {
            char *larger = realloc(line, 3 * room + 729);
            if (larger == NULL) {
                return -1;
            }
            line = larger;
            room = 3 * room + 729;
        }
        line[length++] = c;
        if (c == '\n') {
            break;
        }
    }
    if (length) {
        line[length] = 0;
    }
    return length;
}

static void search(FILE *f, const char *title)
{
    int length;
    int number = 0;
    int count = 0;
    if (title && !only_count) {
        printf("---------- %s\n", title);
    }
    while ((length = read_line(f)) > 0) {
        int found = (ignore_case ? stristr(line, wanted) : strstr(line, wanted)) != NULL;
        number++;
        if (found == inverted) {
            continue;
        }
        count++;
        if (only_count) {
            continue;
        }
        if (numbers) {
            printf("[%d]", number);
        }
        fputs(line, stdout);
        if (line[0] && line[strlen(line) - 1] != '\n') {
            putchar('\n');
        }
    }
    if (length < 0) {
        fprintf(stderr, "Line %d is too long for the free memory. The rest was not searched\n", number + 1);
    }
    if (only_count) {
        if (title) {
            printf("---------- %s: ", title);
        }
        printf("%d\n", count);
    }
    found_any += count;
}

static int search_files(const char *pattern)
{
    static struct find f;
    int seen = 0;
    for (int ok = find_first(&f, pattern); ok > 0; ok = find_next(&f)) {
        FILE *file;
        if (__trit(f.entry.attr, 0) == 1) {
            continue;
        }
        seen++;
        file = fopen(f.path, "r");
        if (file == NULL) {
            perror(f.path);
            continue;
        }
        search(file, f.path);
        fclose(file);
    }
    return seen;
}

/* "/I", "/I/N" : sets the switches in a word. Returns 0 when it is an ordinary word, -1 for an unknown switch. */
static int take_switches(const char *word)
{
    for (const char *p = word; *p; p += 2) {
        if (*p != '/' || !isalpha(p[1])) {
            return 0;
        }
    }
    for (; *word; word += 2) {
        switch (toupper(word[1])) {
        case 'I': ignore_case = 1; break;
        case 'N': numbers = 1; break;
        case 'C': only_count = 1; break;
        case 'V': inverted = 1; break;
        default:
            fprintf(stderr, "FIND does not know the switch /%c. Try HELP FIND\n", toupper(word[1]));
            return -1;
        }
    }
    return 1;
}

int main(int argc, char **argv)
{
    int files = 0;
    if (help_wanted(argc, argv, "FIND")) {
        return 0;
    }
    for (int i = 1; i < argc; i++) {
        int switches = *argv[i] ? take_switches(argv[i]) : 0;
        if (switches < 0) {
            return 2;
        }
        if (switches) {
            argv[i] = NULL;                /* done with this one */
        }
    }
    for (int i = 1; i < argc; i++) {
        if (argv[i] == NULL) {
            continue;
        }
        if (wanted == NULL) {
            wanted = argv[i];
        } else {
            files++;
            if (search_files(argv[i]) == 0) {
                fprintf(stderr, "File not found: %s\n", argv[i]);
            }
        }
    }
    if (wanted == NULL) {
        fprintf(stderr, "FIND needs a text to look for:  FIND \"text\" name    Try HELP FIND\n");
        return 2;
    }
    if (files == 0) {
        search(stdin, NULL);
    }
    return found_any ? 0 : 1;
}
