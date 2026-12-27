/* command.c - what the menus do. */
#include "edit.h"

int leaving;

/* --- files and windows --- */

/* Frees files that no window shows any more. */
static void drop_unseen(void)
{
    for (int i = 0; i < 2; i++) {
        if (docs[i] && views[0].doc != docs[i] && views[1].doc != docs[i]) {
            doc_free(docs[i]);
            docs[i] = NULL;
        }
    }
}

static int seen_twice(struct doc *d)
{
    return views[0].doc == d && views[1].doc == d;
}

/* Two windows with different texts must never stand for the same file. */
int used_elsewhere(struct doc *d, const char *path)
{
    char text[240];
    for (int i = 0; i < 2; i++) {
        if (docs[i] && docs[i] != d && stricmp(docs[i]->path, path) == 0) {
            snprintf(text, sizeof(text), "%.70s\nis open in %s window. Choose another name.", path, d ? "the other" : "a");
            message("Save", text, "&OK");
            return 1;
        }
    }
    return 0;
}

int save_doc(struct doc *d, int ask_name)
{
    char path[PATH_MAX];
    strcpy(path, d->path);
    if (ask_name || path[0] == 0) {
        char old[PATH_MAX];
        strcpy(old, path);
        if (!save_dialog(path, "Save as") || path[0] == 0) {
            return 0;
        }
        if (stricmp(old, path) != 0 && (used_elsewhere(d, path) || !confirm_overwrite(path))) {
            return 0;
        }
    }
    if (!doc_save(d, path)) {
        return 0;
    }
    view->title = 1;
    repaint();
    return 1;
}

int keep_changes(struct doc *d)
{
    char text[200];
    int answer;
    if (d == NULL || !doc_modified(d)) {
        return 1;
    }
    snprintf(text, sizeof(text), "%s has changes that are not saved.\nSave them now?", doc_name(d));
    answer = message("Save changes", text, "&Yes|&No|&Cancel");
    if (answer == 0) {
        return save_doc(d, 0);
    }
    return answer == 1;
}

/* Puts a file into a window. An empty path gives an empty text; so does a name that does not exist yet. */
int open_file(struct view *v, const char *path)
{
    struct doc *d;
    struct dirent entry;
    int place;
    int fresh = 0;
    for (int i = 0; i < 2; i++) {
        if (docs[i] && path[0] && stricmp(docs[i]->path, path) == 0) {
            if (v->doc && v->doc != docs[i] && !seen_twice(v->doc) && !keep_changes(v->doc)) {
                return 0;
            }
            view_show(v, docs[i]);
            drop_unseen();
            layout();
            return 1;
        }
    }
    if (v->doc && !seen_twice(v->doc) && !keep_changes(v->doc)) {
        return 0;
    }
    d = doc_new();
    if (d == NULL) {
        return complain(path, E_NOMEM);
    }
    if (path[0]) {
        if (dos_stat(path, &entry) < 0) {
            char folder[PATH_MAX];
            path_folder(path, folder);
            if (!path_isdir(folder)) {
                doc_free(d);
                return complain(folder, E_NOTFOUND);
            }
            if (!name_ok(path)) {
                doc_free(d);
                return 0;
            }
            doc_set_path(d, path);
            fresh = 1;
        } else if (!doc_load(d, path)) {
            doc_free(d);
            return 0;
        }
    }
    v->doc = NULL;
    drop_unseen();
    place = docs[0] ? 1 : 0;
    docs[place] = d;
    view_show(v, d);
    layout();
    if (d->readonly) {
        message("Read-only file", "This file is write-protected. You can read it and change it here,\nbut EDIT will ask again before it writes to it.", "&OK");
    } else {
        status(fresh ? "This is a new file." : d->crlf ? "The lines end with CR LF. EDIT will write them the same way." : "");
    }
    return 1;
}

static void split(void)
{
    if (views[1].doc) {                /* back to one window: the active one stays */
        struct view *other = view == &views[0] ? &views[1] : &views[0];
        if (!seen_twice(other->doc) && !keep_changes(other->doc)) {
            return;
        }
        if (view == &views[1]) {
            views[0] = views[1];
            view = &views[0];
        }
        views[1].doc = NULL;
        drop_unseen();
    } else {
        int cursor = view->cursor;
        view_show(&views[1], view->doc);
        views[1].cursor = cursor;
        views[1].top = views[0].top;
    }
    layout();
}

static void second_file(void)
{
    char path[PATH_MAX];
    struct view *other = view == &views[0] ? &views[1] : &views[0];
    path[0] = 0;
    if (open_dialog(path, "Second file") && open_file(other, path)) {
        view = other;
        repaint();
    }
}

static void next_window(void)
{
    if (panel_focus) {
        panel_focus = 0;
    } else if (view == &views[0] && views[1].doc) {
        view = &views[1];
    } else {
        view = &views[0];
        panel_focus = problem_count > 0;
        if (views[1].doc == NULL && !panel_focus) {
            status("There is only one window. The View menu can split it.");
        }
    }
    views[0].title = 1;
    views[1].title = 1;
    panel_paint();
}

/* Makes the active window one row higher or lower. */
static void resize(int step)
{
    if (views[1].doc == NULL) {
        status("There is only one window. The View menu can split it.");
    } else {
        move_border(views[1].row + (view == &views[0] ? step : -step));
    }
}

static void arguments_dialog(void)
{
    static char text[162];
    static struct control controls[] = {
        { D_FIELD, 3, 2, 44, 0, "&Arguments:", text, sizeof(text) },
        { D_TEXT, 3, 4, 0, 0, "main() finds them in argv[1], argv[2] and so on." },
        { D_BUTTON, 3, 6, 0, 0, "OK" },
        { D_BUTTON, 12, 6, 0, 0, "Cancel" },
    };
    static struct dialog dialog = { "Program arguments", 62, 8, controls, 4 };
    strcpy(text, program_arguments);
    dialog.focus = 0;
    if (dialog_run(&dialog) == 2) {
        strcpy(program_arguments, text);
    }
}

static void about(void)
{
    struct meminfo memory;
    char text[200];
    dos_meminfo(&memory);
    snprintf(text, sizeof(text), "EDIT, the editor of TernDOS\n\nThis text:   %d characters, %d lines\nFree memory: %d trytes",
             view->doc->text->length, view->doc->text->lines + 1, memory.free);
    message("About EDIT", text, "&OK");
}

/* --- commands --- */

int command_enabled(int command)
{
    switch (command) {
    case M_NEXT_ERROR:
        return problem_count > 0;
    case M_NEXT_WINDOW:
        return views[1].doc != NULL || problem_count > 0;
    }
    return text_command_enabled(command);
}

int command_checked(int command)
{
    return command == M_SPLIT ? views[1].doc != NULL : text_command_checked(command);
}

void do_command(int command)
{
    char path[PATH_MAX];
    if (text_command(command)) {
        return;
    }
    switch (command) {
    case M_NEW:
        open_file(view, "");
        break;
    case M_OPEN:
        path[0] = 0;
        if (open_dialog(path, "Open")) {
            if (path_exists(path) || message("Open", "There is no such file. Begin a new one with this name?", "&Yes|&No") == 0) {
                open_file(view, path);
            }
        }
        break;
    case M_SAVE:
        save_doc(view->doc, 0);
        break;
    case M_SAVE_AS:
        save_doc(view->doc, 1);
        break;
    case M_PRINT:
        print_dialog(view->doc);
        break;
    case M_EXIT:
        leaving = keep_changes(docs[0]) && keep_changes(docs[1]);
        break;
    case M_NEXT_ERROR:
        next_problem(1);
        break;
    case M_SPLIT:
        split();
        break;
    case M_SECOND:
        second_file();
        break;
    case M_OUTPUT:
        output_screen();
        break;
    case M_NEXT_WINDOW:
        next_window();
        break;
    case M_GROW:
        resize(1);
        break;
    case M_SHRINK:
        resize(-1);
        break;
    case M_COMPILE:
        compile();
        break;
    case M_RUN:
        run_program(0);
        break;
    case M_BUILD_RUN:
        run_program(1);
        break;
    case M_ARGUMENTS:
        arguments_dialog();
        break;
    case M_HELP:
        help("contents");
        break;
    case M_HELP_KEYS:
        help("keys");
        break;
    case M_HELP_C:
        help("c");
        break;
    case M_HELP_ASM:
        help("asm");
        break;
    case M_HELP_CALLS:
        help("calls");
        break;
    case M_HELP_WORD:
        help_word();
        break;
    case M_ABOUT:
        about();
        break;
    }
}
