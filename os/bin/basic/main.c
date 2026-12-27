/* main.c - BASIC for TernDOS.
       BASIC FILE.BAS a b   runs a program, a b is COMMAND$; the exit code is 0, or 1 after an error
       BASIC /C FILE.BAS    only looks for mistakes and shows them as the C compiler does
       BASIC                the prompt */
#include "basic.h"
#include <conio.h>
#include <limits.h>

#define LINE_SIZE 243
#define EVERYTHING 193000000           /* larger than every line number */

static enum { AT_PROMPT, TRANSLATING, RUNNING } phase;

static int trace_wanted;               /* TRON was typed at the prompt */
static int lost;                       /* something could not be written to the disk */

static char *command;                  /* the line from the prompt */
static char *rest;                     /* what follows the word in it, for file names without quotes */

/* --- errors --- */

static void complain(const char *text)
{
    fprintf(stderr, "%s", text);
}

static void show_error(void)
{
    int line = phase == TRANSLATING ? compile_line : phase == RUNNING ? line_of(now) : -1;
    char *text = line >= 0 ? lines[line].text : phase == AT_PROMPT ? NULL : command;
    char number[14];
    screen_text();
    if (column) {
        outs("\n");
    }
    out_flush();
    number[0] = 0;
    if (line >= 0) {
        whole_text(lines[line].number ? lines[line].number : line + 1, number);
        complain("Line ");
        complain(number);
        complain(": ");
        strcat(number, " ");
        if (lines[line].number == 0) {
            number[0] = 0;             /* the file shows none either */
        }
    }
    complain(last_message());
    complain("\n");
    if (line >= 0) {
        complain(number);
        complain(text);
        complain("\n");
    }
    if (phase == TRANSLATING && text && token.start >= text && token.start <= text + strlen(text)
        && token.kind != T_END) {
        fprintf(stderr, "%*s", strlen(number), "");
        for (; text < token.start; text++) {
            putc(*text == '\t' ? '\t' : ' ', stderr);
        }
        complain("^\n");
    }
    fflush(stderr);
    column = 0;
}

/* --- running --- */

static void forget_variables(void)
{
    music_stop();
    files_close();
    free_values();
    names_clear();
    machine_reset();
}

static void translate(void)
{
    phase = TRANSLATING;
    forget_variables();
    trace_on = trace_wanted;
    tracing = trace_wanted;
    for (int i = 0; i < line_count && !tracing; i++) {
        tracing = stristr(lines[i].text, "TRON") != NULL;
    }
    compile_program();
}

static void start_program(int line)
{
    translate();
    random_seed(1);
    machine.pc = &code[line < 0 ? 1 : lines[line].code];
    phase = RUNNING;
    run();
}

/* CHAIN: the other program takes the place of this one and finds the variables in COMMON. */
static void start_chain(void)
{
    commons_keep();
    int first;
    phase = AT_PROMPT;
    program_load(chain_name, at_prompt);
    files_stay = 1;                    /* the open files change hands, too */
    translate();
    files_stay = 0;
    commons_give();
    random_seed(1);
    phase = AT_PROMPT;
    first = chain_start();
    machine.pc = &code[first < 0 ? 1 : lines[first].code];
    phase = RUNNING;
    run();
}

static void continue_program(void)
{
    if (!can_continue) {
        fail("There is nothing to go on with");
    }
    phase = RUNNING;
    run();
}

static void close_all(void)
{
    if (files_close() < 0) {
        fail("The file could not be written to its end. Is the disk full?");
    }
}

/* What to do when a program has ended in one way or the other. Returns 1 when BASIC should end, too. */
static int finish(int how, struct machine *before)
{
    files_stay = 0;                    /* a mistake in the program behind a CHAIN has left it so */
    int line = phase == RUNNING ? line_of(now) : -1;
    if (how != 1 && attempt(out_flush)) {          /* even the last words may be too much for a full disk */
        how = 1;
    }
    if (how == 1 || how == STOPPED || line >= 0 || before == NULL) {
        music_quiet();
    }
    if (how != STOPPED && (line >= 0 || before == NULL)) {
        if (how == 1) {
            files_close();
        } else if (attempt(close_all)) {
            phase = AT_PROMPT;         /* it is not the fault of a line */
            how = 1;
        }
    }
    if (how == 1) {
        show_error();
    } else {
        screen_text();
        if (how == STOPPED) {
            if (column) {
                outs("\n");
            }
            if (line >= 0) {
                char number[14];
                whole_text(lines[line].number ? lines[line].number : line + 1, number);
                outs("Stopped in line ");
                outs(number);
                outs("\n");
                can_continue = 1;
                phase = AT_PROMPT;
                return 0;
            }
            outs("Stopped\n");
        }
    }
    if (line >= 0) {
        can_continue = 0;              /* the program itself has come to an end */
    }
    if (before && can_continue) {      /* a line at the prompt ends; the stopped program is still there */
        machine = *before;
    } else {
        machine_reset();
    }
    phase = AT_PROMPT;
    lost = how == 1;
    return how == LEAVING;
}

static int run_file(const char *name)
{
    static const char *file;
    int how;
    file = name;
    phase = AT_PROMPT;
    how = setjmp(way_out);
    if (how == 0) {
        program_load(file, 0);
        start_program(-1);
    }
    while (how == CHAINING) {
        how = attempt(start_chain);
    }
    finish(how, NULL);
    files_close();
    keys_forget();
    return lost || how == STOPPED;
}

/* Prints a mistake as file(line): error: text, which EDIT understands. */
static int check_file(const char *name)
{
    phase = AT_PROMPT;
    if (setjmp(way_out) == 0) {
        program_load(name, 0);
        translate();
        if (warn_line >= 0) {
            printf("%s(%d): warning: POKE and OUT reach into the running machine. A wrong place can stop it\n", name,
                   lines[warn_line].row);
        }
        return 0;
    }
    printf("%s(%d): error: %s\n", name, phase == TRANSLATING && line_count ? lines[compile_line].row : 1, last_message());
    return 1;
}

/* --- commands of the prompt --- */

/* A name in quotes or just the rest of the line. */
static const char *file_argument(void)
{
    static char name[PATH_MAX];
    char *p = rest;
    p += strspn(p, " ");
    if (*p == '"') {
        p++;
        strlcpy(name, p, sizeof(name));
        name[strcspn(name, "\"")] = 0;
    } else {
        strlcpy(name, p, sizeof(name));
        for (int i = strlen(name); i > 0 && name[i - 1] == ' '; i--) {
            name[i - 1] = 0;
        }
    }
    return name;
}

/* "", "20", "20-50", "20-" or "-50" */
static void range(int *from, int *to)
{
    *from = 0;
    *to = EVERYTHING;
    if (token.kind == T_WHOLE) {
        *from = token.whole;
        *to = token.whole;
        next();
    }
    if (take_sign('-')) {
        *to = EVERYTHING;
        if (token.kind == T_WHOLE) {
            *to = token.whole;
            next();
        }
    }
    if (token.kind != T_END) {
        fail("I expected line numbers here, such as 10-50");
    }
}

/* EDIT "NAME" or EDIT NAME.BAS: this program takes the place of the one in memory, as with LOAD. A name that is not
   there yet begins a new program. */
static void take_program(const char *name)
{
    char path[PATH_MAX];
    strlcpy(path, name, PATH_MAX - 5);
    if (*path_extension(path) == 0) {
        strcat(path, ".BAS");
    }
    if (path_exists(path)) {
        program_load(path, 1);
    } else {
        program_clear();
        strcpy(program_name, path);
    }
    forget_variables();
}

/* What EDIT gives back after F7 and F5 on our program. We have the memory that a second BASIC would need. */
#define EDIT_CHECK 80
#define EDIT_RUN   81

static void edit(void)
{
    char editor[PATH_MAX];
    char file[PATH_MAX];
    char line[14];
    int temporary;
    int result;
    if (!path_program("EDIT", editor)) {
        fail("I cannot find EDIT.EXE");
    }
    if (token.kind != T_WHOLE && token.kind != T_END) {
        take_program(file_argument());
    }
    temporary = program_name[0] == 0;
    strcpy(file, temporary ? "NONAME.BAS" : program_name);
    if (temporary && path_exists(file)) {
        fail("There is a file NONAME.BAS here. SAVE the program under a name first");
    }
    if (changed || temporary) {
        program_save(file);
    }
    sprintf(line, "+%d", token.kind == T_WHOLE && program_find(token.whole) >= 0 ? program_find(token.whole) + 1 : 1);
    out_flush();
    result = spawnl(P_WAIT, editor, "EDIT", "/B", file, line, NULL);
    if (result < 0) {
        failf("I cannot start EDIT: %s", strerror(result));
    }
    dos_clear();
    column = 0;
    if (path_exists(file)) {           /* a new file that was left without saving is not there */
        program_load(file, 1);
    }
    if (temporary) {
        dos_delete(file);
        program_name[0] = 0;
        changed = line_count > 0;
    }
    if (result == EDIT_RUN) {
        start_program(-1);
    } else if (result == EDIT_CHECK) {
        translate();
        outs("BASIC has found no mistakes.\n");
    }
}

/* Returns 1 when the line was a command. */
static int do_command(void)
{
    int from;
    int to;
    int key = token.key;
    if (token.kind == T_NAME && (strcmp(token.name, "BYE") == 0 || strcmp(token.name, "QUIT") == 0)) {
        leave(LEAVING);
    }
    if (token.kind == T_NAME && strcmp(token.name, "HELP") == 0 && *source == 0) {
        show_page("C:\\HELP\\BASIC.TXT");
        return 1;
    }
    if (token.kind != T_KEY) {
        return 0;
    }
    rest = source;
    switch (key) {
    case K_RUN:
        next();
        if (token.kind == T_WHOLE) {
            from = program_find(token.whole);
            if (from < 0) {
                failf("There is no line %d", token.whole);
            }
            start_program(from);
            return 1;
        }
        if (token.kind != T_END) {
            program_load(file_argument(), 1);
        }
        start_program(-1);
        return 1;
    case K_CONT:
        continue_program();
        return 1;
    case K_NEW:
        program_clear();
        forget_variables();
        default_types_clear();
        trace_wanted = 0;
        return 1;
    case K_LOAD:
        program_load(file_argument(), 1);
        forget_variables();
        return 1;
    case K_SAVE:
        program_save(rest[strspn(rest, " ")] ? file_argument() : program_name);
        return 1;
    case K_FILES:
        show_files(rest[strspn(rest, " ")] ? file_argument() : "*.BAS");
        return 1;
    case K_LIST:
    case K_DELETE:
        next();
        range(&from, &to);
        if (key == K_LIST) {
            program_list(from, to);
        } else if (from == 0 && to == EVERYTHING) {
            fail("DELETE needs line numbers. NEW removes the whole program");
        } else {
            program_delete(from, to);
        }
        return 1;
    case K_RENUM:
        next();
        from = 10;
        to = 10;
        if (token.kind == T_WHOLE) {
            from = token.whole;
            next();
            if (take_sign(',') && token.kind == T_WHOLE) {
                to = token.whole;
                next();
            }
        }
        if (token.kind != T_END) {
            fail("RENUM takes the first number and the step, such as RENUM 100, 10");
        }
        program_renumber(from, to);
        return 1;
    case K_EDIT:
        next();
        edit();
        return 1;
    case K_TRON:
        trace_wanted = 1;
        compiled = 0;                  /* the code has to be made again */
        can_continue = 0;
        return 1;
    case K_TROFF:
        trace_wanted = 0;
        trace_on = 0;
        return 1;
    }
    return 0;
}

static int is_statement;               /* the line was not a command, but translated and run */

static void direct_line(void)
{
    int start;
    rest = command;
    phase = AT_PROMPT;
    token_begin(command);
    if (do_command()) {
        return;
    }
    if (!can_continue) {
        machine_reset();
    }
    is_statement = 1;
    phase = TRANSLATING;
    start = compile_direct(command);
    machine.pc = &code[start];
    phase = RUNNING;
    run();
}

static void number_line(void)
{
    char *p = command + strspn(command, " ");
    int number;
    phase = AT_PROMPT;
    number = line_number(&p);
    program_enter(number, p);
}

static void prompt(void)
{
    static char line[LINE_SIZE];
    int silent = 0;
    int how;
    command = line;
    outs("BASIC for TernDOS. HELP shows the words, SYSTEM leaves.\n");
    for (;;) {
        struct machine before;
        int cells;
        int known;
        if (!silent) {
            outs("Ok\n");
        }
        silent = 1;
        how = setjmp(way_out);
        if (how == 1) {                /* what we print goes to a full disk */
            lost = 1;
            break;
        }
        if (how) {                     /* Ctrl+C at the prompt */
            outs("^C\n");
            silent = 0;
            continue;
        }
        lost = 0;
        if (!read_line(line, LINE_SIZE, 1)) {
            break;                     /* Ctrl+Z, or the end of a file with commands */
        }
        if (line[strspn(line, " ")] == 0) {
            continue;
        }
        if (isdigit(line[strspn(line, " ")])) {
            how = attempt(number_line);
        } else {
            before = machine;
            cells = cells_mark();
            known = name_count;
            is_statement = 0;
            how = attempt(direct_line);
            while (how == CHAINING) {
                how = attempt(start_chain);
            }
            if (is_statement && name_count == known && cells_mark() > cells) {
                release_cells(cells);
            }
            silent = 0;
        }
        if (how && finish(how, &before)) {
            lost = 0;
            break;
        }
        silent &= how != 1;
    }
    if (files_close() < 0) {
        complain("The file could not be written to its end. Is the disk full?\n");
        lost = 1;
    }
    forget_variables();
}

int main(int argc, char **argv)
{
    int check = argc > 2 && stricmp(argv[1], "/C") == 0;
    int result = 0;
    asm(".equ __stack, 26244");
    asm(".equ __trusted, 1");              /* INP, OUT, PEEK and POKE reach everywhere */
    if (help_wanted(argc, argv, "BASIC")) {
        return 0;
    }
    for (int i = 2; i < argc && !check; i++) {             /* COMMAND$ */
        strlcat(command_words, argv[i], sizeof(command_words));
        if (i < argc - 1) {
            strlcat(command_words, " ", sizeof(command_words));
        }
    }
    if (check) {
        return check_file(argv[2]);
    }
    dos_breakmode(0);                  /* Ctrl+C comes to us as a key */
    screen_begin();
    if (argc > 1) {
        result = run_file(argv[1]);
    } else {
        at_prompt = 1;
        prompt();
        result = lost;
    }
    if (attempt(screen_text)) {
        result = 1;
    }
    dos_breakmode(1);
    return result;
}
