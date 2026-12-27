/* main.c - TCT: from NAME.TCT to NAME.EXE.

   Three programs do that: TERCET.EXE translates into C, CC.EXE into assembly, ASM.EXE makes the program. This one starts them
   one after the other. It is small, because it stays in memory meanwhile, and ASM needs nearly all there is. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>

#define MOST_SAID 6561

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
    if (quiet && code != 0) {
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

int main(int argc, char **argv)
{
    char source[PATH_MAX + 5];
    char c_file[PATH_MAX + 5];
    char exe[PATH_MAX + 12];
    char assembly[PATH_MAX + 12];
    char *args[6];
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
    args[0] = "CC";
    args[1] = "-S";
    args[2] = c_file;
    args[3] = "-o";
    args[4] = assembly;
    args[5] = NULL;
    code = start("C:\\BIN\\CC.EXE", args, 1);
    if (!keep_text) {
        remove(c_file);
    }
    if (code == 0) {
        args[0] = "ASM";
        args[1] = assembly;
        args[2] = "-o";
        args[3] = exe;
        args[4] = NULL;
        code = start("C:\\BIN\\ASM.EXE", args, 1);
    }
    remove(assembly);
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
