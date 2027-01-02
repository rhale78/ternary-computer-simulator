/* main.c - TCT: from NAME.TCT to NAME.EXE.

   Three programs do that: TERCET.EXE translates into C, CC.EXE into assembly, ASM.EXE makes the program. This one starts them
   one after the other. It is small, because it stays in memory meanwhile, and ASM needs nearly all there is.

   The C program begins with a line for each file that belongs to it: use "FAST.C" gives  with C:\\T\\FAST.C  in a comment. CC
   translates each into a file of its own, and ASM gets them all. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>

#define MOST_SAID 6561
#define MOST_FILES 20

enum { LOUD, QUIET, OTHERS };             /* start(): whose mistakes the program shows - its own, those of TCT, those of a file in C */

/* What CC and ASM say is only shown when something went wrong, for then the mistake is one of TCT. */
static int start(const char *path, char **argv, int quiet)
{
    static char said[MOST_SAID + 1];
    char piece[243];
    int length = 0;
    int ends[2];
    int handles[3];
    int pid;
    int code;
    int count;
    if (quiet && dos_pipe(ends) == 0) {
        handles[0] = 0;
        handles[1] = ends[1];
        handles[2] = ends[1];
        pid = spawn_with(path, argv, SPAWN_FOREGROUND, handles);
        dos_close(ends[1]);            /* or the end would never come */
        while (pid >= 0 && (count = dos_read(ends[0], piece, sizeof(piece))) > 0) {
            if (length + count < MOST_SAID) {
                memcpy(said + length, piece, count);
                length += count;
            }
        }
        dos_close(ends[0]);
    } else {
        quiet = 0;
        pid = spawn_with(path, argv, SPAWN_FOREGROUND, NULL);
    }
    if (pid < 0) {
        printf("TCT: %s cannot be started: %s\n", path, strerror(pid));
        exit(EXIT_FAILURE);
    }
    code = dos_wait(pid);
    if (quiet == OTHERS) {
        dos_write(1, said, length);
    } else if (quiet && code != 0) {
        dos_write(1, said, length);
        if (length < MOST_SAID) {
            said[length] = 0;
        }
        if (strstr(said, "not enough memory") == NULL) {
            puts("TCT: this is a mistake of TCT itself, not of the program.");
        }
    }
    return code;
}

/* NAME.TCT with another ending */
static void ending(char *to, const char *source, const char *text)
{
    strcpy(to, source);
    strcpy(path_extension(to), text);
}

static char *others[MOST_FILES];
static int other_count;

/* The first lines of the C program. */
static void read_others(const char *c_file)
{
    char line[PATH_MAX + 20];
    FILE *f = fopen(c_file, "r");
    if (f == NULL) {
        return;
    }
    while (fgets(line, sizeof(line), f) && strncmp(line, "/* with ", 8) == 0) {
        char *end = strstr(line, " */");
        if (end && other_count < MOST_FILES) {
            *end = 0;
            others[other_count++] = strdup(line + 8);
        } else {
            printf("TCT: a program takes no more than %d files with functions.\n", MOST_FILES);
            exit(EXIT_FAILURE);
        }
    }
    fclose(f);
}

static int is_assembly(int i)
{
    return stricmp(path_extension(others[i]), ".ASM") == 0;
}

/* The assembly that CC makes of the file: NAME.$$1 beside the program. */
static void part_name(char *to, const char *source, int i)
{
    char text[8];
    sprintf(text, ".$$%d", i + 1);
    ending(to, source, text);
}

static void remove_parts(const char *source)
{
    char path[PATH_MAX + 12];
    for (int i = 0; i < other_count; i++) {
        if (!is_assembly(i)) {
            part_name(path, source, i);
            remove(path);
        }
    }
}

/* Labels of a file that others do not see get its name, so two files can have the same ones. */
static void unit_name(char *to, const char *path)
{
    const char *from = path_name(path);
    int length = 0;
    while (*from && *from != '.' && length < 24) {
        to[length++] = isalnum(*from) && *from < 128 ? tolower(*from) : '_';
        from++;
    }
    to[length] = 0;
}

static int translate_others(const char *source)
{
    char part[PATH_MAX + 12];
    char unit[30];
    char *args[8];
    for (int i = 0; i < other_count; i++) {
        if (is_assembly(i)) {
            continue;
        }
        part_name(part, source, i);
        unit_name(unit, others[i]);
        args[0] = "CC";
        args[1] = "-S";
        args[2] = "-N";
        args[3] = unit;
        args[4] = others[i];
        args[5] = "-o";
        args[6] = part;
        args[7] = NULL;
        if (start("C:\\BIN\\CC.EXE", args, OTHERS) != 0) {
            return EXIT_FAILURE;
        }
    }
    return 0;
}

int main(int argc, char **argv)
{
    char source[PATH_MAX + 5];
    char c_file[PATH_MAX + 5];
    char exe[PATH_MAX + 12];
    char assembly[PATH_MAX + 12];
    char *args[MOST_FILES + 8];
    char *parts[MOST_FILES];
    int count = 0;
    int tests = 0;
    int debug = 0;
    int only_check = 0;
    int keep_text = 0;
    int run = 0;
    int i = 1;
    int code;
    if (help_wanted(argc, argv, "TCT")) {
        return EXIT_SUCCESS;
    }
    for (; i < argc && argv[i][0] == '/'; i++) {
        switch (toupper(argv[i][1])) {
        case 'C': only_check = 1; break;
        case 'S': keep_text = 1; break;
        case 'R': run = 1; break;
        case 'T': run = 1; tests = 1; break;
        case 'D': debug = 1; break;
        default:
            printf("TCT: there is no switch %s. TCT /? shows them all.\n", argv[i]);
            return EXIT_FAILURE;
        }
    }
    if (i >= argc) {
        puts("TCT translates a Tercet program: TCT HELLO.TCT. TCT /? tells more.");
        return EXIT_FAILURE;
    }
    strlcpy(source, argv[i], PATH_MAX);
    if (strrchr(path_name(source), '.') == NULL) {
        strcat(source, ".TCT");
    }
    ending(c_file, source, keep_text ? ".C" : ".$$C");
    ending(assembly, source, ".$$S");
    ending(exe, source, ".EXE");
    if (tests) {                       /* NAME.EXE and its NAME.SYM stay as they are */
        path_folder(source, exe);
        strcat(exe, "TCT$$$.EXE");
    }
    args[0] = "TERCET";
    args[1] = source;
    args[2] = only_check ? NULL : c_file;
    if (debug) {                       /* the same; TIDE wants both and removes them later */
        path_folder(source, exe);
        strcat(exe, "DEBUG$$$.EXE");
    }
    args[3] = tests ? "/T" : debug ? "/D" : NULL;
    args[4] = NULL;
    code = start("C:\\BIN\\TERCET.EXE", args, 0);
    if (code != 0 || only_check) {
        return code;
    }
    read_others(c_file);
    code = translate_others(source);
    if (code == 0) {
        args[count++] = "CC";
        args[count++] = "-S";
        if (other_count) {
            args[count++] = "-N";
            args[count++] = "tercet__";
        }
        args[count++] = c_file;
        args[count++] = "-o";
        args[count++] = assembly;
        args[count] = NULL;
        code = start("C:\\BIN\\CC.EXE", args, QUIET);
    }
    if (!keep_text) {
        remove(c_file);
    }
    if (code == 0) {
        count = 0;
        args[count++] = "ASM";
        args[count++] = assembly;
        for (int k = 0; k < other_count; k++) {
            if (is_assembly(k)) {
                args[count++] = others[k];
            } else {
                parts[k] = malloc(PATH_MAX + 12);
                part_name(parts[k], source, k);
                args[count++] = parts[k];
            }
        }
        args[count++] = "-o";
        args[count++] = exe;
        if (other_count) {
            args[count++] = "-q";      /* only mistakes: two files may have the same name in them */
        }
        args[count] = NULL;
        code = start("C:\\BIN\\ASM.EXE", args, other_count ? OTHERS : QUIET);
    }
    remove(assembly);
    remove_parts(source);
    if (code != 0) {
        return EXIT_FAILURE;
    }
    code = run ? start(exe, argv + i, 0) : EXIT_SUCCESS;
    if (tests) {
        remove(exe);
        ending(assembly, exe, ".SYM");
        remove(assembly);
    }
    return code;
}
