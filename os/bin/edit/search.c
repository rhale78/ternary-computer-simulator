/* search.c - find, change and go to a line. */
#include "edit.h"

char find_text[81];
static char change_text[81];
static int match_case;
static int whole_word;

/* The text we look for, ready to be compared: each character of the file must be one of these two. */
static char lower_text[81];
static char upper_text[81];

static int prepare(void)
{
    int length = strlen(find_text);
    for (int i = 0; i < length; i++) {
        lower_text[i] = match_case ? find_text[i] : tolower(find_text[i]);
        upper_text[i] = match_case ? find_text[i] : toupper(find_text[i]);
    }
    return length;
}

/* Is the text we look for at this offset? */
static int found_at(struct text *t, int offset, int length)
{
    char copy[81];
    int count;
    char *here = text_after(t, offset, &count);
    if (count < length) {              /* it goes over the end of a block */
        if (text_copy(t, offset, copy, length) != length) {
            return 0;
        }
        here = copy;
    }
    for (int i = 0; i < length; i++) {
        int c = *here++;
        if (c != lower_text[i] && c != upper_text[i]) {
            return 0;
        }
    }
    if (whole_word) {
        return !(syntax_word(text_char(t, offset - 1)) && syntax_word(find_text[0]))
            && !(syntax_word(text_char(t, offset + length)) && syntax_word(find_text[length - 1]));
    }
    return 1;
}

/* The next place between `offset` and `end`, or -1. Most characters are passed in a very short loop. */
static int search_forwards(struct text *t, int offset, int end)
{
    int length = prepare();
    int upper = upper_text[0];
    int lower = lower_text[0];
    end = end > t->length - length + 1 ? t->length - length + 1 : end;
    while (offset < end) {
        int count;
        char *from = text_after(t, offset, &count);
        char *p = from;
        char *stop;
        if (count > end - offset) {
            count = end - offset;
        }
        stop = from + count;
        while (p < stop) {
            int c = *p++;
            if (c == lower || c == upper) {
                int at = offset + (p - from) - 1;
                if (found_at(t, at, length)) {
                    return at;
                }
            }
        }
        offset += count;
    }
    return -1;
}

/* The last place that begins before `offset` and not before `end`. */
static int search_backwards(struct text *t, int offset, int end)
{
    int length = prepare();
    int upper = upper_text[0];
    int lower = lower_text[0];
    while (offset > end) {
        int count;
        char *from = text_before(t, offset, &count);
        char *p = from + count;
        while (p > from) {
            int c = *--p;
            if (c == lower || c == upper) {
                int at = offset - count + (p - from);
                if (at >= end && found_at(t, at, length)) {
                    return at;
                }
            }
        }
        offset -= count;
    }
    return -1;
}

static void select_found(int at)
{
    go_to(at, 0);
    go_to(at + strlen(find_text), 1);
    view_center(view);
}

static void not_found(void)
{
    char text[120];
    snprintf(text, sizeof(text), "\"%s\" was not found.", find_text);
    message("Find", text, "&OK");
}

/* Searches from the cursor, and from the other end of the text when nothing comes before the end. */
void find_again(int backwards)
{
    struct text *t = view->doc->text;
    int from;
    int to;
    int at;
    int wrapped = 0;
    if (find_text[0] == 0) {
        find_dialog();
        return;
    }
    if (!selection(view, &from, &to)) {
        from = view->cursor;
        to = view->cursor;
    }
    status("Searching ...");
    if (backwards) {
        at = search_backwards(t, from, 0);
        if (at < 0) {
            wrapped = 1;
            at = search_backwards(t, t->length, from);
        }
    } else {
        at = search_forwards(t, to, t->length);
        if (at < 0) {
            wrapped = 1;
            at = search_forwards(t, 0, to);
        }
    }
    status(at < 0 || !wrapped ? "" : backwards ? "Went on from the end of the text." : "Went on from the start of the text.");
    if (at < 0) {
        not_found();
    } else {
        select_found(at);
    }
}

/* The word at the cursor, or a selection inside one line, is a good first guess. */
static void suggest(void)
{
    int from;
    int to;
    if (!selection(view, &from, &to)) {
        word_at(view->cursor, &from, &to);
    }
    if (to > from && to - from <= 80 && text_end(view->doc->text, from) >= to) {
        find_text[text_copy(view->doc->text, from, find_text, to - from)] = 0;
    }
}

void find_dialog(void)
{
    static struct control controls[] = {
        { D_FIELD, 3, 2, 40, 0, "&Find:", find_text, sizeof(find_text) },
        { D_CHECK, 3, 4, 0, 0, "&Match upper and lower case" },
        { D_CHECK, 3, 5, 0, 0, "&Whole word only" },
        { D_BUTTON, 14, 7, 0, 0, "OK" },
        { D_BUTTON, 25, 7, 0, 0, "Cancel" },
    };
    static struct dialog dialog = { "Find", 53, 9, controls, 5 };
    char old[81];
    strcpy(old, find_text);
    suggest();
    controls[1].value = match_case;
    controls[2].value = whole_word;
    dialog.focus = 0;
    if (dialog_run(&dialog) != 3 || find_text[0] == 0) {
        strcpy(find_text, old);        /* F3 goes on looking for the same as before */
        return;
    }
    match_case = controls[1].value;
    whole_word = controls[2].value;
    view->anchor = -1;
    find_again(0);
}

/* Changes every place that begins between `at` and *end, which moves along. A place whose line would get too
   long stays as it is and is counted in *refused. Returns the number of changes, or -1 - number without memory. */
static int change_range(int at, int *end, int *refused)
{
    struct doc *d = view->doc;
    int length = strlen(find_text);
    int new_length = strlen(change_text);
    int count = 0;
    while ((at = search_forwards(d->text, at, *end)) >= 0) {
        if (new_length > length && doc_too_long(d, at, length, change_text, new_length)) {
            (*refused)++;
            at += length;
            continue;
        }
        if (!doc_change(d, at, length, change_text, new_length)) {
            return -1 - count;
        }
        at += new_length;
        *end += new_length - length;
        count++;
    }
    return count;
}

/* Shows each place and asks. The question stands at the bottom so that it does not hide the text.
   *stopped is set when somebody has seen a place, so that nobody is told there was none. */
static int change_with_questions(int *stopped, int *refused)
{
    struct doc *d = view->doc;
    int length = strlen(find_text);
    int new_length = strlen(change_text);
    int count = 0;
    int start = view->cursor;          /* where the way round ends */
    int at = start;
    int wrapped = 0;
    for (;;) {
        int found = search_forwards(d->text, at, wrapped ? start : d->text->length);
        struct event e;
        if (found < 0) {
            if (wrapped) {
                return count;
            }
            wrapped = 1;
            at = 0;
            continue;
        }
        select_found(found);
        *stopped = 1;
        status("Change this one?  Y yes   N no   A all of them   Esc stop");
        refresh();
        do {
            next_event(&e);
        } while (e.kind != E_KEY || !strchr("YNA", toupper(e.ch)) && e.code != KEY_ESC && e.code != KEY_ENTER && e.code != KEY_SPACE);
        at = found + length;
        if (e.code == KEY_ESC) {
            return count;
        }
        if (toupper(e.ch) == 'A') {    /* what has been decided already is left alone */
            int end = wrapped ? start : d->text->length;
            int more = change_range(found, &end, refused);
            count += more < 0 ? -1 - more : more;
            if (more >= 0 && !wrapped) {
                more = change_range(0, &start, refused);
                count += more < 0 ? -1 - more : more;
            }
            return count;
        }
        if (toupper(e.ch) == 'Y' || e.code == KEY_ENTER) {
            if (doc_too_long(d, found, length, change_text, new_length)) {
                (*refused)++;
                continue;
            }
            if (!doc_change(d, found, length, change_text, new_length)) {
                return count;
            }
            at = found + new_length;
            if (wrapped) {
                start += new_length - length;
            }
            view->cursor = at;
            view->anchor = -1;
            count++;
        }
    }
}

void change_dialog(void)
{
    static struct control controls[] = {
        { D_FIELD, 3, 2, 40, 0, "&Find:     ", find_text, sizeof(find_text) },
        { D_FIELD, 3, 4, 40, 0, "Change &to:", change_text, sizeof(change_text) },
        { D_CHECK, 3, 6, 0, 0, "&Match upper and lower case" },
        { D_CHECK, 3, 7, 0, 0, "&Whole word only" },
        { D_BUTTON, 3, 9, 0, 0, "Find and &ask" },
        { D_BUTTON, 24, 9, 0, 0, "&Change all" },
        { D_BUTTON, 43, 9, 0, 0, "Cancel" },
    };
    static struct dialog dialog = { "Change", 58, 11, controls, 7 };
    char old_find[81];
    char old_change[81];
    char text[81];
    int button;
    int count;
    int stopped = 0;
    int refused = 0;
    strcpy(old_find, find_text);
    strcpy(old_change, change_text);
    suggest();
    controls[2].value = match_case;
    controls[3].value = whole_word;
    dialog.focus = 0;
    button = dialog_run(&dialog);
    if (button < 4 || button > 5 || find_text[0] == 0) {
        strcpy(find_text, old_find);
        strcpy(change_text, old_change);
        return;
    }
    match_case = controls[2].value;
    whole_word = controls[3].value;
    view->anchor = -1;
    doc_begin(view->doc);
    if (button == 5) {
        int end = view->doc->text->length;
        status("Changing ...");
        count = change_range(0, &end, &refused);
        count = count < 0 ? -1 - count : count;
    } else {
        count = change_with_questions(&stopped, &refused);
    }
    view->anchor = -1;
    status("");
    if (count == 0 && refused == 0 && !stopped) {
        not_found();
        return;
    }
    snprintf(text, sizeof(text), count == 1 ? "1 change was made" : "%d changes were made", count);
    if (refused) {
        snprintf(text + strlen(text), sizeof(text) - strlen(text), ", %d %s not: a line can hold 1,000 characters",
                 refused, refused == 1 ? "was" : "were");
    }
    strcat(text, ".");
    status(text);
}

void goto_dialog(void)
{
    static char number[8];
    static struct control controls[] = {
        { D_FIELD, 3, 2, 8, 0, "&Line:", number, sizeof(number) },
        { D_BUTTON, 3, 4, 0, 0, "OK" },
        { D_BUTTON, 12, 4, 0, 0, "Cancel" },
    };
    static struct dialog dialog = { "Go to line", 27, 6, controls, 3 };
    number[0] = 0;
    dialog.focus = 0;
    if (dialog_run(&dialog) == 1 && atoi(number) > 0) {
        go_line(atoi(number) - 1);
    }
}
