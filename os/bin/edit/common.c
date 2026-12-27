/* common.c - the commands that EDIT and TB have in common: changing and searching the text of the active window, the
   options, and printing. */
#include "edit.h"

/* --- printing --- */

#define PAGE_LINES 60

static void print_pages(FILE *f, struct doc *d, int numbers, int headings)
{
    struct datetime now;
    int offset = 0;
    dos_gettime(&now);
    for (int line = 0; line <= d->text->lines && !ferror(f); line++) {
        int count = fetch_line(d, offset);
        int column = 0;
        if (line > 0 && offset == d->text->length) {
            break;                     /* only the end of the last line */
        }
        if (headings && line % PAGE_LINES == 0) {
            fprintf(f, "%s%-40s %04d-%02d-%02d   Page %d\n\n", line ? "\f" : "", doc_name(d),
                    now.year, now.month, now.day, line / PAGE_LINES + 1);
        }
        if (numbers) {
            fprintf(f, "%5d  ", line + 1);
        }
        for (int i = 0; i < count; i++) {
            if (line_text[i] == '\t') {
                do {
                    putc(' ', f);
                } while (++column % options.tab);
            } else {
                putc(line_text[i], f);
                column++;
            }
        }
        putc('\n', f);
        offset += count + 1;
    }
}

void print_dialog(struct doc *d)
{
    static char name[PATH_MAX];
    static struct control controls[] = {
        { D_FIELD, 3, 2, 40, 0, "&File:", name, PATH_MAX },
        { D_CHECK, 3, 4, 0, 0, "&Page headings", NULL, 0, 1 },
        { D_CHECK, 3, 5, 0, 0, "&Line numbers", NULL, 0, 1 },
        { D_BUTTON, 3, 7, 0, 0, "OK" },
        { D_BUTTON, 12, 7, 0, 0, "Cancel" },
    };
    static struct dialog dialog = { "Print to file", 53, 9, controls, 5 };
    char path[PATH_MAX];
    struct dirent entry;
    int failed;
    int existed;
    FILE *f;
    strlcpy(name, d->path[0] ? d->path : "PRINT", PATH_MAX - 4);
    strcpy(path_extension(name), ".PRN");
    dialog.focus = 0;
    if (dialog_run(&dialog) != 3 || name[0] == 0) {
        return;
    }
    full_path(name, path);
    if (used_elsewhere(NULL, path) || dos_stat(path, &entry) < 0 && !name_ok(path) || !confirm_overwrite(path)) {
        return;
    }
    status("Printing ...");
    existed = path_exists(path);
    errno = 0;
    f = fopen(path, "w");
    if (f == NULL) {
        complain(path, errno);
        return;
    }
    print_pages(f, d, controls[2].value, controls[1].value);
    failed = ferror(f);
    if ((fclose(f) < 0) | failed) {
        if (!existed) {
            dos_delete(path);          /* half of the pages are worth nothing */
        }
        status("");
        complain(path, errno < 0 ? errno : E_DISKFULL);
        return;
    }
    status("The pages have been written.");
}

/* --- commands --- */

int text_command_enabled(int command)
{
    int from;
    int to;
    switch (command) {
    case M_UNDO:
        return view->doc->undo != NULL;
    case M_REDO:
        return view->doc->redo != NULL;
    case M_CUT:
    case M_COPY:
    case M_CLEAR:
        return selection(view, &from, &to);
    case M_PASTE:
        return clip_size > 0;
    }
    return 1;
}

int text_command_checked(int command)
{
    return command == M_INDENT ? options.indent : command == M_COLOURS ? options.colours : 0;
}

static void take_back(int cursor, const char *nothing)
{
    if (cursor < 0) {
        status(nothing);
        return;
    }
    go_to(cursor, 0);
    view_center(view);
}

static void change_option(void)
{
    save_options();
    repaint();
}

/* Returns 0 when it is none of these commands. */
int text_command(int command)
{
    struct event bracket;
    switch (command) {
    case M_UNDO:
        take_back(doc_undo(view->doc), "There is nothing to take back.");
        break;
    case M_REDO:
        take_back(doc_redo(view->doc), "There is nothing to do again.");
        break;
    case M_CUT:
        if (copy_selection()) {
            doc_begin(view->doc);
            delete_selection();
        }
        break;
    case M_COPY:
        if (!copy_selection()) {
            status("Select something first: Shift and the arrows, or the mouse.");
        }
        break;
    case M_PASTE:
        edit_paste();
        break;
    case M_CLEAR:
        doc_begin(view->doc);
        delete_selection();
        break;
    case M_SELECT_ALL:
        view->anchor = 0;
        view->cursor = view->doc->text->length;
        break;
    case M_FIND:
        find_dialog();
        break;
    case M_REPEAT:
        find_again(0);
        break;
    case M_CHANGE:
        change_dialog();
        break;
    case M_GOTO:
        goto_dialog();
        break;
    case M_BRACKET:
        memset(&bracket, 0, sizeof(bracket));
        bracket.ctrl = 1;
        bracket.code = 111;
        edit_key(&bracket);
        break;
    case M_OPTIONS:
        options_dialog();
        change_option();
        break;
    case M_TAB:
        tab_dialog();
        change_option();
        break;
    case M_INDENT:
        options.indent = !options.indent;
        change_option();
        break;
    case M_COLOURS:
        options.colours = !options.colours;
        change_option();
        break;
    case M_SCHEME:
        scheme_dialog();
        change_option();
        break;
    default:
        return 0;
    }
    return 1;
}
