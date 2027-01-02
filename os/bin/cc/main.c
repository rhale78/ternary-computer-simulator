/* main.c - CC.EXE: the command line, one source after the other, and then ASM to make the program. */
#include "cc.h"

#define MOST_SOURCES 27

char library_folder[PATH_MAX] = "C:\\LIB\\";

static char *sources[MOST_SOURCES];
static int count;
static char *definitions[27];
static int definition_count;
static int folder_count;
static char target[PATH_MAX];
static int only_assembly;
int want_checks;
static int sharing = -1;               /* /SHARED 1, /COMPLETE 0; -1: as SET SHARED says */
static char *shared_names;             /* SHARED.IDX: lines  name number offset */
static char *labels;                   /* -N: labels that other files do not see end with this */
static char *files[MOST_SOURCES];      /* what ASM gets */
int parts;                             /* so many of them may be .$$$ files that have to go again */
static int starts;                     /* there is a main */

static void show_usage(void)
{
    puts("CC file.c [more.c ...] [-S] [/B] [/SHARED] [-o name.exe] [-I folder] [-D name=value]");
    puts("CC /? explains it.");
    exit(EXIT_FAILURE);
}

/* name with another extension, in memory of its own */
static char *renamed(const char *name, const char *extension)
{
    char *path = get_memory(strlen(name) + 6);
    strcpy(path, name);
    strcpy(path_extension(path), extension);
    return path;
}

static int is_assembly(const char *name)
{
    return stricmp(path_extension(name), ".ASM") == 0;
}

void remove_parts(void)
{
    for (int i = 0; i < parts; i++) {
        if (files[i] != sources[i]) {
            dos_delete(files[i]);
        }
    }
    parts = 0;
}

/* Somebody who types CC A.C -o A.C must not lose the source. */
static void protect_sources(const char *output)
{
    char full[PATH_MAX];
    char source[PATH_MAX];
    path_full(full, output);
    for (int i = 0; i < count; i++) {
        path_full(source, sources[i]);
        if (stricmp(source, full) == 0) {
            fatal("%s is a source and would be overwritten. Choose another name with -o.", sources[i]);
        }
    }
}

/* The value of a switch: "-I dir" or "-Idir". */
static char *option_value(char **argv, int *i)
{
    char *value = argv[*i] + 2;
    if (*value == 0) {
        value = argv[++*i];
    }
    if (value == NULL) {
        printf("CC: %s needs something behind it.\n", argv[*i - 1]);
        show_usage();
    }
    return value;
}

static void read_options(int argc, char **argv)
{
    for (int i = 1; i < argc; i++) {
        char *a = argv[i];
        if (stricmp(a, "/B") == 0 || stricmp(a, "-B") == 0) {
            want_checks = 1;
            continue;
        }
        if (stricmp(a, "/SHARED") == 0 || stricmp(a, "-SHARED") == 0 || stricmp(a, "/COMPLETE") == 0) {
            sharing = toupper(a[1]) == 'S';
            continue;
        }
        if (a[0] != '-' || a[1] == 0) {
            if (count == MOST_SOURCES) {
                fatal("More than %d files.", MOST_SOURCES);
            }
            sources[count++] = *path_extension(a) ? a : renamed(a, ".C");
            continue;
        }
        switch (toupper(a[1])) {
        case 'S':
            only_assembly = 1;
            break;
        case 'O':
            if (a[1] == 'O' && isdigit(a[2]) && a[3] == 0) {
                printf("CC: %s has no effect, the optimiser is always on here.\n", a);
                break;
            }
            strlcpy(target, option_value(argv, &i), PATH_MAX - 4);
            break;
        case 'I':
            if (folder_count == 8) {
                fatal("More than 8 folders with -I.");
            }
            include_folders[folder_count++] = option_value(argv, &i);
            break;
        case 'N':
            labels = option_value(argv, &i);
            break;
        case 'D':
            if (definition_count == 27) {
                fatal("More than 27 definitions with -D.");
            }
            definitions[definition_count++] = option_value(argv, &i);
            break;
        default:
            printf("CC: unknown switch %s\n", a);
            show_usage();
        }
    }
    include_folders[folder_count] = library_folder;
    if (want_checks && sharing == 1) {
        fatal("/B brings a malloc of its own, and a shared library cannot use it. Leave out /B or /SHARED.");
    }
    if (sharing < 0) {
        char *wish = getenv("SHARED");
        sharing = !want_checks && wish && stricmp(wish, "ON") == 0;
    }
    if (count == 0) {
        show_usage();
    }
}

/* The name of the source in small letters, for labels that must differ between files. */
static void name_unit(const char *path)
{
    char *p = unit;
    const char *from = path_name(path);
    while (*from && *from != '.' && p < unit + sizeof(unit) - 1) {
        *p++ = isalnum(*from) && *from < 128 ? tolower(*from) : '_';
        from++;
    }
    *p = 0;
}

/* The C library would go on with its own function, and only the program would use the new one. ProgramBuilder on the host says the same. Names of the
   other libraries do not count: there it is the same name by chance. */
static void check_shared(struct sym *s)
{
    char line[100];
    for (; s; s = s->next) {
        if (s->defined && !s->is_static && s->name) {
            char *found;
            int length = snprintf(line, sizeof(line), "\n%s ", s->name->text);
            found = strstr(shared_names, line);
            if (found && atoi(found + length) < 2) {       /* 0 and 1: the first library */
                error(s->at, "'%s' is in a shared library, too, which cannot use the one of a program in place of its own. Leave out /SHARED", s->name->text);
            }
        }
    }
}

static void read_shared_names(void)
{
    char path[PATH_MAX];
    int file;
    int size;
    path_join(path, library_folder, "SHARED.IDX");
    file = dos_open(path, O_READ);
    if (file < 0) {
        fatal("There are no shared libraries in %s. Leave out /SHARED.", library_folder);
    }
    size = dos_seek(file, 0, SEEK_END);
    dos_seek(file, 0, SEEK_SET);
    shared_names = get_memory(size + 2);
    shared_names[0] = '\n';
    size = dos_read(file, shared_names + 1, size);
    if (size < 0) {
        fatal("Cannot read %s: %s.", path, strerror(size));
    }
    shared_names[size + 1] = 0;
    dos_close(file);
}

static void compile(const char *source, const char *output)
{
    forget_all();
    types_start();
    build_start();
    declare_start();
    names_start();
    name_unit(source);
    if (labels) {
        strlcpy(unit, labels, sizeof(unit));
    }
    prep_start();
    notes_start();
    declare(name_of("va_list"), S_TYPEDEF, int_pointer, 0);
    for (int i = 0; i < definition_count; i++) {
        define_option(definitions[i]);
    }
    open_output(output);
    if (want_checks) {
        /* The same lines as in heap.h, and one for the header of the .EXE. TernCompiler.cs has them, too. */
        put("\t.equ\t__checked, 1\n\t.equ\tmalloc, __heap_malloc\n\t.equ\tcalloc, __heap_calloc\n"
            "\t.equ\trealloc, __heap_realloc\n\t.equ\tfree, __heap_free\n\t.equ\t_exit, __heap_exit\n");
    }
    prep_file(source);
    parse_file();
    if (shared_names) {
        check_shared(globals);
    }
    if (errors == 0) {
        struct sym *s = name_of("main")->sym;
        starts |= s && s->kind == S_FUNCTION && s->defined && !s->is_static;
        s = name_of("_start")->sym;
        starts |= s && s->kind == S_FUNCTION && s->defined;
        write_data();
    }
    close_input();
    close_output(errors == 0);
}

static int assemble(void)
{
    char *arguments[MOST_SOURCES + 5];
    int n = 0;
    int result;
    arguments[n++] = "ASM";
    for (int i = 0; i < count; i++) {
        arguments[n++] = files[i];
    }
    arguments[n++] = sharing ? "/SHARED" : "/COMPLETE";
    arguments[n++] = "-o";
    arguments[n++] = target;
    arguments[n] = NULL;
    result = spawnv(P_WAIT, "C:\\BIN\\ASM.EXE", arguments);
    if (result < 0) {
        printf("CC: cannot start C:\\BIN\\ASM.EXE: %s.\n", strerror(result));
        return EXIT_FAILURE;
    }
    return result;
}

int main(int argc, char **argv)
{
    asm(".equ __stack, 39366");
    char here;
    int programs = 0;
    int result = 0;
    stack_limit = &here - 39366 + 6561;
    if (help_wanted(argc, argv, "CC")) {
        return 0;
    }
    if (getenv("LIB")) {
        strlcpy(library_folder, getenv("LIB"), sizeof(library_folder));
    }
    tokens_start();
    operators_start();
    read_options(argc, argv);
    if (sharing && !only_assembly) {
        read_shared_names();
    }
    want_notes = !only_assembly;       /* that text is for people */
    for (int i = 0; i < count; i++) {
        programs += !is_assembly(sources[i]);
    }
    decorate = programs > 1 || labels != NULL;
    if (target[0]) {
        protect_sources(target);
    }
    for (int i = 0; i < count; i++) {
        files[i] = sources[i];
        if (is_assembly(sources[i])) {
            starts = 1;                /* ASM will see */
        } else if (!only_assembly) {
            /* Not .ASM: somebody could have written that one by hand. */
            files[i] = renamed(sources[i], ".$$$");
            parts = i + 1;
            dos_temporary(files[i]);
            compile(sources[i], files[i]);
        } else {
            files[i] = target[0] && count == 1 ? target : renamed(sources[i], ".ASM");
            protect_sources(files[i]);
            compile(sources[i], files[i]);
        }
    }
    if (errors) {
        result = EXIT_FAILURE;
    } else if (want_checks && places_off) {
        printf("CC: index checks are switched off in %d place%s.\n", places_off, places_off == 1 ? "" : "s");
    }
    if (only_assembly) {
        return result;
    }
    if (result == 0 && !starts) {
        error((file_number(sources[0]) << 10) + 1, "no function main; a program starts there");
        result = EXIT_FAILURE;
    }
    if (result == 0) {
        if (target[0] == 0) {
            strlcpy(target, renamed(sources[0], ".EXE"), sizeof(target));
        }
        forget_all();
        forget_index();
        result = assemble();
    }
    remove_parts();
    return result;
}
