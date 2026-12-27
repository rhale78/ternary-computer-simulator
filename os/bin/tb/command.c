/* command.c - what the menus of TB do. */
#include "tb.h"

int leaving;

int used_elsewhere(struct doc *d, const char *path)
{
    if (d == NULL && stricmp(path, program_path) == 0) {
        message("Print", "This is the file with the program. Choose another name.", "&OK");
        return 1;
    }
    return 0;
}

static int save(int ask_name)
{
    char path[PATH_MAX];
    look_at_cursor();
    strcpy(path, program_path);
    if (ask_name || path[0] == 0) {
        if (!save_dialog(path, "Save as") || path[0] == 0) {
            return 0;
        }
        if (*path_extension(path) == 0 && strlen(path) < PATH_MAX - 5) {
            strcat(path, ".BAS");
        }
        if (stricmp(path, program_path) != 0 && !confirm_overwrite(path)) {
            return 0;
        }
    }
    return pieces_save(path);
}

/* Asks before the program is given up; 0: do not go on. */
int keep_program(void)
{
    char text[120];
    int answer;
    if (!pieces_modified()) {
        return 1;
    }
    snprintf(text, sizeof(text), "%s has changes that are not saved.\nSave them now?",
             program_path[0] ? path_name(program_path) : "The program");
    answer = message("Save changes", text, "&Yes|&No|&Cancel");
    return answer == 0 ? save(0) : answer == 1;
}

static void open_program(void)
{
    char path[PATH_MAX];
    path[0] = 0;
    if (!keep_program() || !open_dialog(path, "Open")) {
        return;
    }
    if (path_exists(path) || message("Open", "There is no such file. Begin a new one with this name?", "&Yes|&No") == 0) {
        pieces_open(path);
        view = PROGRAM;
    }
}

static void new_routine(int is_function)
{
    static char name[NAME_ROOM];
    static struct control controls[] = {
        { D_FIELD, 3, 2, 32, 0, "&Name:", name, NAME_ROOM },
        { D_BUTTON, 3, 4, 0, 0, "OK" },
        { D_BUTTON, 12, 4, 0, 0, "Cancel" },
    };
    static struct dialog dialog = { NULL, 48, 6, controls, 3 };
    char header[NAME_ROOM + 10];
    char found[NAME_ROOM];
    int from;
    int to;
    dialog.title = is_function ? "New FUNCTION" : "New SUB";
    word_at(view->cursor, &from, &to);
    name[0] = 0;
    if (to - from < NAME_ROOM && to > from && isalpha(text_char(view->doc->text, from))) {
        name[text_copy(view->doc->text, from, name, to - from)] = 0;
    }
    controls[0].at = strlen(name);
    controls[0].fresh = 1;
    dialog.focus = 0;
    if (dialog_run(&dialog) != 1 || name[0] == 0) {
        return;
    }
    snprintf(header, sizeof(header), "%s %s", is_function ? "FUNCTION" : "SUB", name);
    if (!isalpha(name[0]) || !engine_header(header, found) || strcmp(found, name) != 0) {
        message(dialog.title, "A name has letters and digits and begins with a letter.", "&OK");
        return;
    }
    look_at_cursor();
    from = piece_new(header);
    if (from >= 0) {
        piece_show(from);
        view = PROGRAM;
    }
}

static void other_window(void)
{
    view = view == PROGRAM ? IMMEDIATE : PROGRAM;
    views[0].title = 1;
    views[1].title = 1;
}

/* The word of BASIC under the cursor, or just before it. The index of the help pages knows the page. */
static void explain_word(void)
{
    char word[32];
    char page[16];
    struct text *t = view->doc->text;
    int from;
    int to;
    word_at(view->cursor, &from, &to);
    if (to - from > 0 && to - from < 30) {
        int count = text_copy(t, from, word, to - from);
        if (text_char(t, to) == '$' && word[count - 1] != '$') {
            word[count++] = '$';
        }
        word[count] = 0;
        strupr(word);
        if (help_lookup(word, page)) {
            help(page);
            return;
        }
    }
    help("index");
}

static void about(void)
{
    struct meminfo memory;
    char text[200];
    int lines = 0;
    for (int i = 0; i < piece_count; i++) {
        lines += pieces[i].doc->text->lines;
    }
    dos_meminfo(&memory);
    snprintf(text, sizeof(text), "TB, BASIC with windows, for TernDOS\n\nThis program: %d lines, %d SUBs and FUNCTIONs\nFree memory:  %d trytes",
             lines, piece_count - 1, memory.free);
    message("About TB", text, "&OK");
}

int command_enabled(int command)
{
    switch (command) {
    case M_NEXT_PIECE:
        return piece_count > 1;
    case M_CONTINUE:
    case M_NEXT_STATEMENT:
    case M_CALLS:
        return paused;
    case M_DELETE_WATCH:
        return watch_count > 0;
    }
    return text_command_enabled(command);
}

int command_checked(int command)
{
    return command == M_CHECK_LINES ? options.check : command == M_TIDY ? options.tidy : text_command_checked(command);
}

void do_command(int command)
{
    if (command == M_UNDO || command == M_REDO) {
        forget_check();
    }
    if (command == M_HELP_WORD) {
        explain_word();
        return;
    }
    if (text_command(command)) {
        return;
    }
    switch (command) {
    case M_NEW:
        if (keep_program()) {
            pieces_open("");
            view = PROGRAM;
        }
        break;
    case M_OPEN:
        open_program();
        break;
    case M_SAVE:
        save(0);
        break;
    case M_SAVE_AS:
        save(1);
        break;
    case M_PRINT: {
        struct doc *whole;
        pieces_settle();
        whole = pieces_join();
        if (whole) {
            print_dialog(whole);
            doc_free(whole);
        }
        break;
    }
    case M_EXIT:
        leaving = keep_program();
        break;
    case M_NEW_SUB:
        new_routine(0);
        break;
    case M_NEW_FUNCTION:
        new_routine(1);
        break;
    case M_LIST:
        look_at_cursor();
        pieces_dialog();
        break;
    case M_NEXT_PIECE:
        look_at_cursor();
        pieces_settle();
        piece_show((shown + 1) % piece_count);
        view = PROGRAM;
        break;
    case M_OUTPUT:
        output_look();
        break;
    case M_NEXT_WINDOW:
        other_window();
        break;
    case M_GROW:
        move_border(views[1].row + (view == PROGRAM ? 1 : -1));
        break;
    case M_SHRINK:
        move_border(views[1].row - (view == PROGRAM ? 1 : -1));
        break;
    case M_START:
        session_start(GO);
        break;
    case M_CONTINUE:
        session_go(GO);
        break;
    case M_CHECK:
        look_at_cursor();
        if (session_translate(1)) {
            status("There is no mistake in the form of this program.");
        }
        break;
    case M_STEP:
        session_go(GO_STEP);
        break;
    case M_OVER:
        session_go(GO_OVER);
        break;
    case M_TO_CURSOR:
        session_go(GO_TO);
        break;
    case M_BREAKPOINT:
        toggle_breakpoint();
        break;
    case M_NO_BREAKPOINTS:
        clear_breakpoints();
        break;
    case M_NEXT_STATEMENT:
        next_statement();
        break;
    case M_ADD_WATCH:
        watch_dialog();
        break;
    case M_DELETE_WATCH:
        unwatch_dialog();
        break;
    case M_CALLS:
        calls_box();
        break;
    case M_CHECK_LINES:
        options.check = !options.check;
        save_options();
        break;
    case M_TIDY:
        options.tidy = !options.tidy;
        save_options();
        break;
    case M_HELP:
    case M_HELP_INDEX:
        help("index");
        break;
    case M_HELP_KEYS:
        help("keys");
        break;
    case M_HELP_TB:
        help("tb");
        break;
    case M_ABOUT:
        about();
        break;
    }
}
