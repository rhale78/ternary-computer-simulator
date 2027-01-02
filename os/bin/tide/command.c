/* command.c - what the menus do, as far as EDIT does not know it. */
#include "tide.h"

/* F1: the page about the message or the mark at the cursor, about the word of Tercet there, or all words. */
static void explain_word(void)
{
    char word[32];
    char page[16];
    int from;
    int to;
    const char *problem = problem_here();
    const char *about_mistake;
    while (!words_some()) {
    }
    about_mistake = problem ? mistake_page(problem) : mark_page();
    if (problem || about_mistake) {
        help(about_mistake ? about_mistake : "errors");
        return;
    }
    word_at(view->cursor, &from, &to);
    if (from < to && to - from < sizeof(word)) {
        word[text_copy(view->doc->text, from, word, to - from)] = 0;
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
    dos_meminfo(&memory);
    snprintf(text, sizeof(text), "TIDE, the editor for Tercet\n\nThis text:   %d characters, %d lines\nFree memory: %d trytes",
             view->doc->text->length, view->doc->text->lines + 1, memory.free);
    message("About TIDE", text, "&OK");
}

int command_enabled(int command)
{
    return command >= M_BLOCK || command == M_COMPLETE ? !view->doc->readonly : edit_enabled(command);
}

int command_checked(int command)
{
    return command == M_CHECK_LINES ? options.check : command == M_AFTER_POINT ? options.after_point : edit_checked(command);
}

void do_command(int command)
{
    struct event e;
    char path[PATH_MAX];
    if (debug_state && (command == M_NEW || command == M_OPEN || command == M_RUN || command == M_COMPILE || command == M_TESTS || command == M_EXIT)) {
        stop_debugging("The program was ended.");
    }
    switch (command) {
    case M_BUILD_RUN:
        if (debug_state || wants_debugger(view->doc)) {
            debug_go(M_GO);
        } else {
            run_ordinary(command);
        }
        break;
    case M_RUN:
    case M_COMPILE:
        run_ordinary(command);
        break;
    case M_GO:
    case M_STEP:
    case M_OVER:
    case M_TO_CURSOR:
        debug_go(command);
        break;
    case M_END:
        stop_debugging("The program was ended.");
        break;
    case M_BREAK:
        view_place(view);              /* view->line is only right after this */
        toggle_break(view->line);
        break;
    case M_CHANGES:
        toggle_change();
        break;
    case M_NO_BREAKS:
        drop_breaks(NULL);
        break;
    case M_WATCHES:
        show_watches();
        break;
    case M_OUTPUT:
        show_program();
        break;
    case M_NEW:
        drop_breaks(view->doc);
        edit_command(command);
        if (view->doc->path[0] == 0) {
            view->doc->language = LANG_TCT;
        }
        program_forget();
        break;
    case M_OPEN:
        strcpy(path, view->doc->path);
        edit_command(command);
        if (strcmp(path, view->doc->path) != 0) {
            drop_breaks(view->doc);
        }
        program_forget();
        break;
    case M_SECOND:
    case M_SPLIT:
        edit_command(command);
        program_forget();
        break;
    case M_OUTLINE:
        outline();
        break;
    case M_TESTS:
        run_tests();
        break;
    case M_COMPLETE:
        if (!complete(&e, 1)) {
            break;
        }
        kept_event = e;
        break;
    case M_CHECK_LINES:
        options.check = !options.check;
        save_options();
        program_forget();
        repaint();
        break;
    case M_AFTER_POINT:
        options.after_point = !options.after_point;
        save_options();
        break;
    case M_HELP_WORD:
        explain_word();
        break;
    case M_HELP_INDEX:
        help("index");
        break;
    case M_HELP_MISTAKES:
        help("errors");
        break;
    case M_FIRST:
        first_program();
        break;
    case M_HELP_TIDE:
        help("tide");
        break;
    case M_ABOUT:
        about();
        break;
    default:
        if (command >= M_BLOCK) {
            insert_block(command - M_BLOCK);
        } else {
            edit_command(command);
        }
    }
}
