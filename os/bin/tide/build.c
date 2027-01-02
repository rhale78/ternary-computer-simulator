/* build.c - see edit.c. Behind it the tests of a program, which are lists of messages, too. */
#include "../edit/build.c"
#include "tide.h"

const char *problem_here(void)
{
    if (problem_count && (panel_focus || view->doc->marked >= 0 && view->doc->marked == view->line)) {
        return problems[problem_at].text;
    }
    return NULL;
}

/* A program with windows wants more than TIDE leaves of the RAM. Since 2026-12-26 it goes to the upper RAM then, so this comes only
   when that is full too, or on a computer without it. The compiler has said so; this says what helps. */
static void about_memory(struct doc *d)
{
    char text[300];
    if (problem_count == 1 && stristr(problems[0].text, "not enough memory")) {
        clear_problems();
        snprintf(text, sizeof(text), "There is not enough memory for this beside TIDE.\nEverything is saved. Close other windows, or leave TIDE\n"
                 "(Alt+X) and type at the prompt: TCT /R %.40s", path_name(d->path));
        status("");
        message("Run", text, "&OK");
    }
}

/* --- tests --- */

#define MOST_TESTS 60
static char *good_tests[MOST_TESTS];
static int good_count;
static char result[82];                /* the last line: "3 tests, 1 failed" */

static int test_said(char *line)
{
    if (strncmp(line, "good: ", 6) == 0) {
        if (good_count < MOST_TESTS && (good_tests[good_count] = strdup(line)) != NULL) {
            good_count++;
        }
    } else {
        strlcpy(result, line, sizeof(result));
    }
    return 1;
}

int problem_good(void)
{
    return problem_count && strncmp(problems[problem_at].text, "good: ", 6) == 0;
}

/* TCT /T: the tests that failed come first in the list, then the good ones. */
void run_tests(void)
{
    struct doc *d = prepare();
    char found[PATH_MAX];
    char *argv[4];
    int col;
    int row;
    int code;
    int failed;
    if (d == NULL) {
        return;
    }
    if (d->language != LANG_TCT) {
        message("Tests", "Only programs in Tercet have tests.", "&OK");
        return;
    }
    clear_problems();
    if (!find_tool(d, found)) {
        return;
    }
    refresh();
    open_box(44, 5, NULL, &col, &row);
    con_text(col + 2, row + 2, "The tests are being translated and run ...", attr[C_DIALOG]);
    con_cursor(0, 0, CURSOR_HIDDEN);
    status("Ctrl+C stops them.");
    argv[0] = "TCT";
    argv[1] = "/T";
    argv[2] = d->path;
    argv[3] = NULL;
    result[0] = 0;
    words_rest();
    other_line = test_said;
    code = run_tool(found, argv);
    other_line = NULL;
    uncover();
    about_memory(d);
    failed = problem_count;
    if (code < 0 && failed == 0) {
        not_started(d, found, code);
    }
    know_program(1);
    for (int i = 0; i < good_count; i++) {
        add_problem(d->path, test_line(good_tests[i] + 6), good_tests[i]);
        free(good_tests[i]);
    }
    good_count = 0;
    if (problem_count) {
        layout();
        problem_at = 0;
        panel_focus = 1;
        view->title = 1;
    }
    if (failed) {
        dos_beep(220, 60);
    }
    status(result[0] ? result : problem_count ? "Enter or F4 goes to the line." : "There are no tests in this program.");
}

/* --- for debug.c --- */

/* Translates the program with TCT /D. Returns it, or NULL when there are messages. */
struct doc *debug_translate(void)
{
    struct doc *d = prepare();
    int good;
    if (d == NULL) {
        return NULL;
    }
    if (d->language != LANG_TCT) {
        message("Debug", "Only programs in Tercet can be debugged here.\nBASIC: TB. Everything else: DEBUG.", "&OK");
        return NULL;
    }
    words_rest();
    extra_switch = "/D";
    good = translate(d);
    extra_switch = NULL;
    about_memory(d);
    return good ? d : NULL;
}

int start_in_window(char *path, int window)
{
    char words[162];
    char *argv[40];
    argv[0] = path;
    argv[1 + split_arguments(argv + 1, 38, words)] = NULL;
    return spawn_with(path, argv, SPAWN_ON(window), NULL);
}

void keep_output(int *page)
{
    memcpy(output, page, sizeof(output));
    has_output = 1;
}

/* ... and now somebody shall see it. */
void show_output(struct doc *d, int code)
{
    memcpy(con_cell(0, 0), output, sizeof(output));
    dos_cursor(CURSOR_HIDDEN);
    show_end(d, code);
}

/* The lines of a text of the program that is looked at: its length and the characters. */
int text_lines(int *text, char **to, int most)
{
    char line[160];
    int length = text[0] > 20000 ? 20000 : text[0];
    char *s = (char *)(text + 1);
    int count = 0;
    int column = 0;
    for (int i = 0; i < length && count < most; i++) {
        if (s[i] == '\n') {
            line[column] = 0;
            to[count] = strdup(line);
            if (to[count] == NULL) {
                break;
            }
            count++;
            column = 0;
        } else if (column < sizeof(line) - 1) {
            line[column++] = s[i];
        }
    }
    return count;
}

/* The lower window with the variables. */
void list_values(int *text)
{
    static char *lines[MOST_PROBLEMS];
    int count = text_lines(text, lines, MOST_PROBLEMS);
    panel_rows = 8;
    panel_title = " Variables  F6 goes here and back ";
    for (int i = 0; i < count; i++) {
        add_problem("", -1, lines[i]);
        free(lines[i]);
    }
    layout();
}

/* What the program said when it failed, "JAR.TCT(12): error: ...", is a message like those of the compiler. */
void find_failure(int code)
{
    char line[82];
    if (code == 0 || !has_output) {
        return;
    }
    for (int row = 0; row < 25; row++) {
        int length = 0;
        for (int i = 0; i < 80; i++) {
            line[i] = (char)output[80 * row + i];
            if (line[i] != ' ' && line[i]) {
                length = i + 1;
            }
        }
        line[length] = 0;
        if (strstr(line, "): error: ")) {
            clear_problems();
            parse_problem(line);
        }
    }
    if (problem_count) {
        layout();
        next_problem(0);
        status("The program has failed here. F1 explains the message.");
    }
}

/* F5 and Ctrl+F5 without breakpoints, as in EDIT. */
void run_ordinary(int command)
{
    last_code = 0;
    words_rest();
    edit_command(command);
    find_failure(last_code);
    about_memory(view->doc);
    last_code = 0;
}
