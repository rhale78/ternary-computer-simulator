/* HEAD - the first lines of a text.   HEAD [name ...] [/count]   or   command | HEAD */
#include <stdio.h>
#include <tools.h>

static int wanted = 10;
static int titles;
static int failed;

static void show(FILE *f)
{
    int length;
    char *line = NULL;
    for (int i = 0; i < wanted && (line = tool_line(f, &length)) != NULL; i++) {
        fwrite(line, 1, length, stdout);
        if (line[length - 1] != '\n') {
            putchar('\n');
        }
    }
    if (line == NULL && wanted > 0 && length < 0) {
        tool_error("HEAD", E_NOMEM);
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
    if (help_wanted(argc, argv, "HEAD")) {
        return 0;
    }
    if (tool_switches(argc, argv, "#", "HEAD") < 0) {
        return 2;
    }
    if (tool_has('#')) {
        wanted = tool_number;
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
