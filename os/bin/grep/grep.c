/* GREP - prints the lines in which a pattern occurs.   GREP "pattern" [name ...] [/I] [/N] [/C] [/V] [/R]
   Ends with 0 when something was found, 1 when not, 2 after an error. */
#include <stdio.h>
#include <string.h>
#include <tools.h>
#include "grep.h"

static int several;                        /* files, so each gets its name */
static int found_any;
static int failed;

static int is_text(const char *line, int length)
{
    for (int i = 0; i < length; i++) {
        if (line[i] < ' ' && line[i] != '\t' && line[i] != '\r' && line[i] != '\e' && line[i] != '\f') {
            return 0;
        }
    }
    return 1;
}

static void search(FILE *f, const char *title)
{
    int length;
    int number = 0;
    int count = 0;
    char *line;
    while ((line = tool_line(f, &length)) != NULL) {
        if (line[length - 1] == '\n') {
            length--;
        }
        number++;
        if (pattern_found(line, length) == tool_has('V')) {
            continue;
        }
        if (++count == 1 && title && !tool_has('C')) {
            printf("---------- %s\n", title);
        }
        if (tool_has('C')) {
            continue;
        }
        if (!is_text(line, length)) {
            printf("(found in line %d, but this is no text)\n", number);
            length = 0;
            break;
        }
        if (tool_has('N')) {
            printf("[%d]", number);
        }
        fwrite(line, 1, length, stdout);
        putchar('\n');
    }
    if (length < 0) {
        tool_error(title ? title : "GREP", E_NOMEM);
        failed = 1;
    }
    if (tool_has('C') && (count || !tool_has('R'))) {
        if (title) {
            printf("---------- %s: ", title);
        }
        printf("%d\n", count);
    }
    found_any += count;
}

static int visit(const char *path, struct dirent *entry)
{
    FILE *f = fopen(path, "r");
    if (f == NULL) {
        tool_error(path, errno);
        failed = 1;
        return 0;
    }
    search(f, several ? path : NULL);
    fclose(f);
    return 0;
}

int main(int argc, char **argv)
{
    char *pattern = NULL;
    char *wrong;
    int named = 0;
    if (help_wanted(argc, argv, "GREP")) {
        return 0;
    }
    if (tool_switches(argc, argv, "INCVR", "GREP") < 0) {
        return 2;
    }
    for (int i = 1; i < argc; i++) {
        if (argv[i] && pattern == NULL) {
            pattern = argv[i];
            argv[i] = NULL;
        } else if (argv[i]) {
            named++;
            several += path_haswild(argv[i]) || path_isdir(argv[i]);
        }
    }
    several += named > 1 || tool_has('R');
    if (pattern == NULL) {
        fprintf(stderr, "GREP needs a pattern:  GREP \"pattern\" name    Try HELP GREP\n");
        return 2;
    }
    wrong = pattern_read(pattern, tool_has('I'));
    if (wrong) {
        fprintf(stderr, "The pattern %s: %s\n", pattern, wrong);
        return 2;
    }
    if (!named && tool_has('R')) {
        argv[0] = "*";
        named = 1;
    } else {
        argv[0] = NULL;
    }
    for (int i = 0; i < argc; i++) {
        if (argv[i]) {
            int seen = tool_walk(argv[i], tool_has('R'), visit);
            if (seen <= 0) {
                tool_error(argv[i], seen ? seen : E_NOTFOUND);
                failed = 1;
            }
        }
    }
    if (!named) {
        search(stdin, NULL);
    }
    return failed ? 2 : !found_any;
}
