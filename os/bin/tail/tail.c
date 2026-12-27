/* TAIL - the last lines of a text.   TAIL [name ...] [/count] [/+line]   or   command | TAIL
   /+line shows everything from that line on. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <tools.h>

struct line { char *text; int length; };

static int wanted = 10;
static int from;                           /* the line to begin with, 0 when the last ones are wanted */
static struct line *kept;                  /* the last lines, in a circle */
static int titles;
static int failed;

static void put(const char *text, int length)
{
    fwrite(text, 1, length, stdout);
    if (text[length - 1] != '\n') {
        putchar('\n');
    }
}

static int show_from(FILE *f)
{
    int length;
    char *text;
    for (int number = 1; (text = tool_line(f, &length)) != NULL; number++) {
        if (number >= from) {
            put(text, length);
        }
    }
    return length;
}

static int show_last(FILE *f)
{
    int count = 0;
    int length;
    char *text;
    while ((text = tool_line(f, &length)) != NULL && wanted > 0) {
        struct line *place = &kept[count++ % wanted];
        free(place->text);
        place->text = malloc(length);
        if (place->text == NULL) {
            length = -1;
            break;
        }
        memcpy(place->text, text, length);
        place->length = length;
    }
    for (int i = count > wanted ? count - wanted : 0; i < count && length >= 0; i++) {
        put(kept[i % wanted].text, kept[i % wanted].length);
    }
    for (int i = 0; i < wanted; i++) {
        free(kept[i].text);
        kept[i].text = NULL;
    }
    return length;
}

static void show(FILE *f)
{
    if ((from ? show_from(f) : show_last(f)) < 0) {
        tool_error("TAIL", E_NOMEM);
        failed = 1;
    }
}

static int visit(const char *path, struct dirent *entry)
{
    FILE *f = fopen(path, "r");
    if (f == NULL) {
        tool_error(path, errno);
        failed = 1;
        return 0;
    }
    if (titles) {
        printf("---------- %s\n", path);
    }
    show(f);
    fclose(f);
    return 0;
}

int main(int argc, char **argv)
{
    int named = 0;
    if (help_wanted(argc, argv, "TAIL")) {
        return 0;
    }
    if (tool_switches(argc, argv, "#+", "TAIL") < 0) {
        return 2;
    }
    if (tool_has('+')) {
        from = tool_number > 0 ? tool_number : 1;
    } else if (tool_has('#')) {
        wanted = tool_number;
    }
    if (!from) {
        kept = calloc(wanted + 1, sizeof(struct line));
        if (kept == NULL) {
            tool_error("TAIL", E_NOMEM);
            return 1;
        }
    }
    for (int i = 1; i < argc; i++) {
        if (argv[i]) {
            named++;
            titles += path_haswild(argv[i]) || path_isdir(argv[i]);
        }
    }
    titles += named > 1;
    for (int i = 1; i < argc; i++) {
        if (argv[i]) {
            int found = tool_walk(argv[i], 0, visit);
            if (found <= 0) {
                tool_error(argv[i], found ? found : E_NOTFOUND);
                failed = 1;
            }
        }
    }
    if (!named) {
        show(stdin);
    }
    return failed;
}
