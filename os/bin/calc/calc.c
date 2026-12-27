/* CALC - a calculator that answers in decimal, ternary and base 27.
   CALC expression     or CALC alone, which asks for one after the other until an empty line. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>
#include <expr.h>

#define LINE_SIZE 729                      /* the shell takes 485 characters; a file or a pipe can have more */

static int variables[27];                  /* A..Z, and the last answer in number 26 */

static int look_up(const char *name, int *value)
{
    if (stricmp(name, "ANS") == 0) {
        *value = variables[26];
        return 1;
    }
    if (name[1] == 0 && toupper(name[0]) >= 'A' && toupper(name[0]) <= 'Z') {
        *value = variables[toupper(name[0]) - 'A'];
        return 1;
    }
    return 0;
}

static void show(int value)
{
    char trits[20];
    int low = value - (value >> 9) * 19683;
    printf("  decimal  %d\n", value);
    sprintf(trits, "%018t", value);
    printf("  trits    %.9s %s     0t%t\n", trits, trits + 9, value);
    printf("  base 27  %06z                  0z%z\n", value, value);
    printf("  trytes   high %d, low %d\n", value >> 9, low);
    if (value > 32 && value < 256 && isprint(value)) {
        printf("  letter   %c\n", value);
    }
}

/* Works out one line, "name = expression" or just an expression. Returns 1 when it was right. */
static int answer(char *line)
{
    const char *p = line;
    char *error = NULL;
    int target = 26;
    int value;
    while (isspace(*p)) {
        p++;
    }
    if (toupper(*p) >= 'A' && toupper(*p) <= 'Z') {
        const char *after = p + 1;
        while (isspace(*after)) {
            after++;
        }
        if (*after == '=' && after[1] != '=') {
            target = toupper(*p) - 'A';
            p = after + 1;
        }
    }
    value = expression(&p, &error, look_up);
    if (error == NULL && *p) {
        error = "this does not belong here";
    }
    if (error) {
        printf("  %s\n  %*s^ %s\n", line, (int)(p - line), "", error);
        return 0;
    }
    variables[target] = value;
    variables[26] = value;
    show(value);
    return 1;
}

/* Reads one line. Returns 0 at the end of the input, or -1 for a line that is too long, which is left out as a whole. */
static int read_line(char *line)
{
    int length;
    int c;
    if (fgets(line, LINE_SIZE, stdin) == NULL) {
        return 0;
    }
    length = strlen(line);
    if (length == LINE_SIZE - 1 && line[length - 1] != '\n') {
        c = getchar();
        if (c != '\n' && c != EOF) {
            while (c != '\n' && c != EOF) {
                c = getchar();
            }
            return -1;
        }
    }
    line[strcspn(line, "\r\n")] = 0;
    return 1;
}

static int too_long(void)
{
    printf("  This is too long: CALC takes %d characters\n", LINE_SIZE - 1);
    return 1;
}

int main(int argc, char **argv)
{
    static char line[LINE_SIZE];
    int result;
    if (help_wanted(argc, argv, "CALC")) {
        return 0;
    }
    if (argc > 1) {
        for (int i = 1; i < argc; i++) {
            if (strlen(line) + strlen(argv[i]) + 1 >= LINE_SIZE) {
                return too_long();         /* the value of a part would be a wrong answer */
            }
            strcat(line, argv[i]);
            strcat(line, " ");
        }
        return answer(line) ? 0 : 1;
    }
    puts("Type an expression such as (3 + 0t1T0) * 2 or N = 0z2D. An empty line ends.");
    for (;;) {
        printf("= ");
        result = read_line(line);
        if (result < 0) {
            too_long();
            continue;
        }
        if (result == 0 || line[strspn(line, " ")] == 0) {
            break;
        }
        answer(line);
    }
    return 0;
}
