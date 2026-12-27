/* main.c - TERCET: the translator from Tercet to C. TCT.EXE starts it: TERCET NAME.TCT NAME.C, or only the first name to look
   for mistakes. */
#include "tct.h"

int testing;

int main(int argc, char **argv)
{
    char bottom;
    struct node *program;
    asm("        .equ __stack, 59049");
    if (argc < 2 || argc > 4 || argv[1][0] == '/') {
        puts("TERCET is a part of TCT, the compiler for Tercet. TCT /? tells more.");
        return argc == 2 ? EXIT_SUCCESS : EXIT_FAILURE;
    }
    testing = argc == 4 && strcmp(argv[3], "/T") == 0;
    debugging = argc == 4 && strcmp(argv[3], "/D") == 0;
    stack_limit = &bottom - 52488;
    tokens_start();
    if (read_source(argv[1], argv[1]) < 0) {
        printf("TCT: %s cannot be read.\n", argv[1]);
        return EXIT_FAILURE;
    }
    program = parse_file(0);
    /* With mistakes in the grammar the check would find more that are none. */
    if (errors == 0) {
        check_program(program);
    }
    if (errors == 0 && argc >= 3) {
        write_program(program, argv[2]);
        if (errors) {
            remove(argv[2]);
        }
    }
    return errors ? EXIT_FAILURE : EXIT_SUCCESS;
}
