/* main.c - ASM.EXE: the command line, and the order of the work. */
#include "asm.h"

#define MOST_SOURCES 27

int listing;

static char *sources[MOST_SOURCES];
static int count;
static char target[PATH_MAX];
static int quiet;

static void show_usage(void)
{
    puts("ASM file.asm [more.asm ...] [/SHARED] [-o name.exe] [-l name.lst] [-q]");
    puts("ASM /? explains it.");
    exit(EXIT_FAILURE);
}

static char *with_extension(const char *name, const char *extension)
{
    char *path = keep(strlen(name) + 5);
    strcpy(path, name);
    if (*path_extension(path) == 0) {
        strcat(path, extension);
    }
    return path;
}

static char *option_value(char **argv, int *i)
{
    char *value = argv[*i + 1];
    if (value == NULL) {
        printf("ASM: %s needs a file name.\n", argv[*i]);
        show_usage();
    }
    ++*i;
    return value;
}

static char *read_options(int argc, char **argv)
{
    char *list = NULL;
    for (int i = 1; i < argc; i++) {
        char *a = argv[i];
        if (stricmp(a, "/SHARED") == 0 || stricmp(a, "/COMPLETE") == 0) {
            sharing = toupper(a[1]) == 'S';
        } else if (a[0] != '-' || a[1] == 0) {
            if (count == MOST_SOURCES) {
                fatal("More than %d files.", MOST_SOURCES);
            }
            sources[count++] = with_extension(a, ".ASM");
        } else if (stricmp(a, "-o") == 0) {
            char *name = with_extension(option_value(argv, &i), ".EXE");
            if (strlen(name) + 4 >= sizeof(target)) {               /* .SYM may be longer than the extension it replaces */
                printf("ASM: This name is too long: %s\n", name);
                show_usage();
            }
            strcpy(target, name);
        } else if (stricmp(a, "-l") == 0) {
            list = with_extension(option_value(argv, &i), ".LST");
            listing = 1;
        } else if (stricmp(a, "-q") == 0) {
            quiet = 1;
        } else {
            printf("ASM: unknown switch %s\n", a);
            show_usage();
        }
    }
    if (count == 0) {
        show_usage();
    }
    if (target[0] == 0) {
        strlcpy(target, sources[0], sizeof(target) - 4);
        strcpy(path_extension(target), ".EXE");
    }
    return list;
}

/* ASM A.ASM -o A.ASM must not cost anybody the source. */
static void protect_sources(const char *output)
{
    char full[PATH_MAX];
    char source[PATH_MAX];
    path_full(full, output);
    for (int i = 0; i < count; i++) {
        path_full(source, sources[i]);
        if (stricmp(source, full) == 0) {
            fatal("%s is a source and would be overwritten. Choose another name.", sources[i]);
        }
    }
}

static void read_source(const char *path)
{
    source_start();
    if (!read_file(path)) {
        fatal("Cannot open %s.", path);
    }
    source_end();
}

static struct sym *defined(const char *name)
{
    struct sym *s = name_of(name)->sym;
    return s && s->kind != S_UNDEFINED ? s : NULL;
}

int main(int argc, char **argv)
{
    asm(".equ __stack, 19683");
    char path[PATH_MAX];
    char *list;
    struct sym *s;
    int entry = 0;
    if (help_wanted(argc, argv, "ASM")) {
        return 0;
    }
    if (getenv("LIB")) {
        strlcpy(library_path, getenv("LIB"), sizeof(library_path));
    }
    sharing = getenv("SHARED") && stricmp(getenv("SHARED"), "ON") == 0;
    start_reading();
    names_start();
    list = read_options(argc, argv);
    protect_sources(target);
    if (list) {
        protect_sources(list);
    }
    parse_start();
    for (int i = 0; i < count; i++) {
        read_source(sources[i]);
    }
    /* A program that has main and no start of its own gets the C start code. */
    if (!defined("_start") && defined("main")) {
        path_join(path, library_path, sharing ? "SHARED.ASM" : "CRT0.ASM");
        read_source(path);
    }
    library_open();
    if (sharing) {
        shared_open();
        shared_check();
    }
    if (!includes_failed) {
        find_used();
    }
    if (errors || !lay_out()) {
        return EXIT_FAILURE;
    }
    if (data_end == 0) {
        error_at(file_number(sources[0]), 1, "There is nothing in this file that makes a program.");
        return EXIT_FAILURE;
    }
    s = defined("_start");
    if (s && s->kind == S_LABEL) {
        entry = final_address(s->section, s->value);
    } else {
        printf("%s: warning: There is no label _start, so the program starts at its first instruction.\n", sources[0]);
    }
    if (!write_program(target, entry, stack_size)) {
        return EXIT_FAILURE;
    }
    strcpy(path, target);
    strcpy(path_extension(path), ".SYM");
    write_symbols(path);
    keep_output();
    if (list) {
        write_listing(list, target, sources, count);
    }
    if (!quiet) {
        printf("%s: %d trytes\n", target, data_end);
    }
    return errors ? EXIT_FAILURE : 0;
}
