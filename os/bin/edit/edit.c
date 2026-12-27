/* edit.c - moving, selecting and typing in the active window. */
#include "edit.h"

int overwrite;
char *clip;
int clip_size;

static int prefix;                     /* 'K' or 'Q' after Ctrl+K or Ctrl+Q, 'P' after Ctrl+P */
static int marks[10];                  /* places set with Ctrl+K and a digit */
static struct doc *mark_docs[10];      /* and the file each belongs to */
static int block_begin;
static struct doc *block_doc;

void marks_moved(struct doc *d, int offset, int remove, int insert)
{
    for (int i = 0; i < 10; i++) {
        if (mark_docs[i] == d) {
            marks[i] = moved_offset(marks[i], offset, remove, insert);
        }
    }
    if (block_doc == d) {
        block_begin = moved_offset(block_begin, offset, remove, insert);
    }
}

void marks_forget(struct doc *d)
{
    for (int i = 0; i < 10; i++) {
        if (mark_docs[i] == d) {
            mark_docs[i] = NULL;
        }
    }
    if (block_doc == d) {
        block_doc = NULL;
    }
}

/* --- moving --- */

void go_to(int offset, int select)
{
    struct view *v = view;
    if (offset < 0) {
        offset = 0;
    }
    if (offset > v->doc->text->length) {
        offset = v->doc->text->length;
    }
    if (!select) {
        v->anchor = -1;
    } else if (v->anchor < 0) {
        v->anchor = v->cursor;
    }
    if (offset != v->cursor) {
        v->doc->typed = -1;
    }
    v->cursor = offset;
    v->goal = -1;
}

void go_line(int line)
{
    go_to(text_line_start(view->doc->text, line), 0);
    view_center(view);
}

/* Up and down keep to the column where the movement began, across shorter lines. */
static void go_vertical(int lines, int select)
{
    struct view *v = view;
    struct text *t = v->doc->text;
    int line;
    int goal;
    view_place(v);
    goal = v->goal < 0 ? v->column : v->goal;
    line = v->line + lines;
    if (line < 0) {
        line = 0;
    }
    if (line > t->lines) {
        line = t->lines;
    }
    go_to(column_to_offset(v, text_line_start(t, line), goal), select);
    v->goal = goal;
}

static void go_page(int direction, int select)
{
    int step = direction * (view->rows - 1);
    view->top += step;
    go_vertical(step, select);
}

static void scroll(int lines)
{
    struct view *v = view;
    int most = v->doc->text->lines + 1 - v->rows;
    v->top += lines;
    if (v->top > most) {
        v->top = most;
    }
    if (v->top < 0) {
        v->top = 0;
    }
    view_place(v);
    if (v->line < v->top) {
        go_vertical(v->top - v->line, 0);
    } else if (v->line >= v->top + v->rows) {
        go_vertical(v->top + v->rows - 1 - v->line, 0);
    }
}

static int word_right(int offset)
{
    struct text *t = view->doc->text;
    if (syntax_word(text_char(t, offset))) {
        while (offset < t->length && syntax_word(text_char(t, offset))) {
            offset++;
        }
    } else if (text_char(t, offset) == '\n') {
        offset++;
    } else {
        int c = text_char(t, offset);
        while (offset < t->length && c != ' ' && c != '\t' && c != '\n' && !syntax_word(c)) {
            c = text_char(t, ++offset);
        }
    }
    while (offset < t->length && (text_char(t, offset) == ' ' || text_char(t, offset) == '\t')) {
        offset++;
    }
    return offset < t->length ? offset : t->length;
}

static int word_left(int offset)
{
    struct text *t = view->doc->text;
    int c;
    if (offset <= 0) {
        return 0;
    }
    c = text_char(t, --offset);
    if (c == '\n') {
        return offset;
    }
    while (offset > 0 && (c == ' ' || c == '\t')) {
        c = text_char(t, --offset);
    }
    if (c == '\n') {
        return offset + 1;
    }
    if (syntax_word(c)) {
        while (offset > 0 && syntax_word(text_char(t, offset - 1))) {
            offset--;
        }
    } else {
        while (offset > 0) {
            c = text_char(t, offset - 1);
            if (c == ' ' || c == '\t' || c == '\n' || syntax_word(c)) {
                break;
            }
            offset--;
        }
    }
    return offset;
}

void word_at(int offset, int *from, int *to)
{
    struct text *t = view->doc->text;
    int start = offset;
    while (start > 0 && syntax_word(text_char(t, start - 1))) {
        start--;
    }
    while (offset < t->length && syntax_word(text_char(t, offset))) {
        offset++;
    }
    *from = start;
    *to = offset;
}

/* Home goes to the first character that is not a blank, and from there to the start of the line. */
static void go_home(int select)
{
    struct view *v = view;
    int count;
    int i = 0;
    view_place(v);
    count = fetch_line(v->doc, v->start);
    while (i < count && (line_text[i] == ' ' || line_text[i] == '\t')) {
        i++;
    }
    go_to(v->cursor == v->start + i || i == count ? v->start : v->start + i, select);
}

/* --- brackets --- */

/* The partner of the bracket at an offset, or -1. Looks at `limit` characters at the most. */
int matching_bracket(struct doc *d, int offset, int limit)
{
    struct text *t = d->text;
    int c = text_char(t, offset);
    int other;
    int depth = 0;
    int forwards = c == '(' || c == '[' || c == '{';
    if (c < '(' || c > '}') {
        return -1;
    }
    switch (c) {
    case '(': other = ')'; break;
    case ')': other = '('; break;
    case '[': other = ']'; break;
    case ']': other = '['; break;
    case '{': other = '}'; break;
    case '}': other = '{'; break;
    default:  return -1;
    }
    if (forwards) {
        while (offset < t->length && limit > 0) {
            int count;
            char *from = text_after(t, offset, &count);
            char *p = from;
            if (count > limit) {
                count = limit;
            }
            limit -= count;
            offset += count;
            while (count > 0) {
                int x = *p++;
                if (x == c) {
                    depth++;
                } else if (x == other && --depth == 0) {
                    return offset - count;
                }
                count--;
            }
        }
    } else {
        offset++;
        while (offset > 0 && limit > 0) {
            int count;
            char *from = text_before(t, offset, &count);
            char *p = from + count;
            int left = count < limit ? count : limit;
            int used = left;
            while (left > 0) {
                int x = *--p;
                if (x == c) {
                    depth++;
                } else if (x == other && --depth == 0) {
                    return offset - used + left - 1;
                }
                left--;
            }
            limit -= used;
            offset -= used;
        }
    }
    return -1;
}

static void go_bracket(int select)
{
    int at = view->cursor;
    int found = matching_bracket(view->doc, at, 193710244);
    if (found < 0) {
        found = matching_bracket(view->doc, at - 1, 193710244);
    }
    if (found < 0) {
        status("There is no bracket here that has a partner.");
    } else {
        go_to(found, select);
        view_center(view);
    }
}

/* --- changing --- */

int delete_selection(void)
{
    int from;
    int to;
    if (!selection(view, &from, &to)) {
        return 1;
    }
    if (!doc_change(view->doc, from, to - from, "", 0)) {
        return 0;
    }
    go_to(from, 0);
    return 1;
}

/* Puts text in the place of the selection. */
int insert_text(const char *s, int count)
{
    int at;
    if (!delete_selection()) {
        return 0;
    }
    at = view->cursor;
    if (!doc_change(view->doc, at, 0, s, count)) {
        return 0;
    }
    view->cursor = at + count;
    view->goal = -1;
    return 1;
}

static void erase(int from, int to)
{
    if (from > to) {
        int swap = from;
        from = to;
        to = swap;
    }
    doc_begin(view->doc);
    if (doc_change(view->doc, from, to - from, "", 0)) {
        go_to(from, 0);
    }
}

/* Deletes for a key that is often held down or pressed many times. Such a run is one step for undo. */
static void erase_more(int from, int to, int key)
{
    static struct doc *last_doc;
    static int last_key;
    static int last_group;
    static int last_position;
    static int last_at;
    struct doc *d = view->doc;
    if (d != last_doc || key != last_key || d->group != last_group || d->position != last_position || view->cursor != last_at) {
        doc_begin(d);
    }
    if (doc_change(d, from, to - from, "", 0)) {
        go_to(from, 0);
    }
    last_doc = d;
    last_key = key;
    last_group = d->group;
    last_position = d->position;
    last_at = view->cursor;
}

int copy_selection(void)
{
    int from;
    int to;
    char *copy;
    if (!selection(view, &from, &to)) {
        return 0;
    }
    copy = malloc(to - from);
    if (copy == NULL) {
        message("Memory", "There is not enough memory to copy this.", "&OK");
        return 0;
    }
    clip_size = text_copy(view->doc->text, from, copy, to - from);
    free(clip);
    clip = copy;
    return 1;
}

void edit_paste(void)
{
    if (clip_size > 0) {
        doc_begin(view->doc);
        insert_text(clip, clip_size);
    }
}

/* Blanks at the start of the line, up to the cursor. They are left in line_text. */
static int indent_of_line(void)
{
    struct view *v = view;
    int i = 0;
    int count;
    view_place(v);
    count = fetch_line(v->doc, v->start);
    if (count > v->cursor - v->start) {
        count = v->cursor - v->start;
    }
    while (i < count && (line_text[i] == ' ' || line_text[i] == '\t')) {
        i++;
    }
    return i;
}

static void new_line(void)
{
    char text[LONGEST + 2];
    int count = 0;
    doc_begin(view->doc);
    if (!delete_selection()) {
        return;
    }
    text[0] = '\n';
    if (options.indent) {
        int before = 0;
        int blanks = indent_of_line();
        if (blanks < LONGEST - options.tab) {
            memcpy(text + 1, line_text, blanks);
            count = blanks;
        }
        before = view->cursor - 1;
        while (before >= view->start && text_char(view->doc->text, before) == ' ') {
            before--;
        }
        if (view->doc->language == LANG_C && before >= view->start && text_char(view->doc->text, before) == '{') {
            memset(text + 1 + count, ' ', options.tab);
            count += options.tab;
        }
    }
    insert_text(text, count + 1);
}

/* A } that is the first character of its line moves to the column of its partner. */
static void align_brace(void)
{
    struct view *v = view;
    int blanks = indent_of_line();
    int at = v->cursor - 1;            /* the } that has just been typed */
    int partner;
    int partner_start;
    int wanted = 0;
    char text[LONGEST + 2];
    if (v->start + blanks != at) {
        return;
    }
    partner = matching_bracket(v->doc, at, 193710244);
    if (partner < 0) {
        return;
    }
    partner_start = text_start(v->doc->text, partner);
    fetch_line(v->doc, partner_start);
    while (partner_start + wanted < partner && (line_text[wanted] == ' ' || line_text[wanted] == '\t')) {
        text[wanted] = line_text[wanted];
        wanted++;
    }
    fetch_line(v->doc, v->start);
    if (wanted != blanks || memcmp(text, line_text, blanks) != 0) {
        int start = v->start;
        if (doc_change(v->doc, start, blanks, text, wanted)) {
            v->cursor = start + wanted + 1;
        }
    }
}

static void type_character(int c)
{
    struct doc *d = view->doc;
    int at = view->cursor;
    char text[1];
    int from;
    int to;
    int selected = selection(view, &from, &to);
    text[0] = c;
    if (d->typed != at || selected || c != ' ' && at > 0 && text_char(d->text, at - 1) == ' ') {
        doc_begin(d);                  /* undo takes back one word at a time */
    }
    if (overwrite && !selected && text_char(d->text, at) != '\n') {
        if (doc_change(d, at, 1, text, 1)) {
            view->cursor = at + 1;
            view->goal = -1;
            d->typed = at + 1;
        }
    } else if (insert_text(text, 1) && c == '}' && options.indent && d->language == LANG_C) {
        align_brace();
    }
}

static void backspace(void)
{
    struct view *v = view;
    int at = v->cursor;
    int count = 1;
    int from;
    int to;
    if (selection(v, &from, &to)) {
        doc_begin(v->doc);
        delete_selection();
        return;
    }
    if (at == 0) {
        return;
    }
    /* In the blanks at the start of a line, back to the tab stop before. */
    if (indent_of_line() == at - v->start && at > v->start && text_char(v->doc->text, at - 1) == ' ') {
        int stop = (v->column - 1) % options.tab + 1;
        while (count < stop && text_char(v->doc->text, at - count - 1) == ' ' && at - count > v->start) {
            count++;
        }
    }
    erase_more(at - count, at, KEY_BACKSPACE);
}

/* --- whole lines --- */

static void delete_line(void)
{
    struct text *t = view->doc->text;
    int start = text_start(t, view->cursor);
    int end = text_end(t, view->cursor);
    erase(start, end < t->length ? end + 1 : end);
}

/* Moves the lines of the selection one tab stop to the right or to the left. */
static void indent_block(int from, int to, int out)
{
    struct doc *d = view->doc;
    struct text *t = d->text;
    int first = text_line_of(t, from);
    int last = text_line_of(t, to);
    int anchor_first = view->anchor < view->cursor;
    char blanks[27];
    int start;
    int end;
    memset(blanks, ' ', options.tab);
    if (last > first && to == text_line_start(t, last)) {
        last--;                        /* the selection ends in front of that line */
    }
    doc_begin(d);
    for (int line = first; line <= last; line++) {
        start = text_line_start(t, line);
        if (out) {
            int count = 0;
            if (text_char(t, start) == '\t') {
                count = 1;
            } else {
                while (count < options.tab && text_char(t, start + count) == ' ') {
                    count++;
                }
            }
            if (count && !doc_change(d, start, count, "", 0)) {
                break;
            }
        } else if (text_char(t, start) != '\n' && !doc_change(d, start, 0, blanks, options.tab)) {
            break;
        }
    }
    start = text_line_start(t, first);
    end = text_end(t, text_line_start(t, last));
    end += end < t->length;
    view->anchor = anchor_first ? start : end;
    view->cursor = anchor_first ? end : start;
}

static void tab_key(int back)
{
    struct view *v = view;
    int from;
    int to;
    char blanks[27];
    int selected = selection(v, &from, &to);
    if (selected && (back || text_line_of(v->doc->text, from) != text_line_of(v->doc->text, to))) {
        indent_block(from, to, back);
        return;
    }
    view_place(v);
    if (back) {
        indent_block(v->start, v->start, 1);
        v->anchor = -1;
        v->cursor = v->start;
        go_home(0);
        return;
    }
    doc_begin(v->doc);
    memset(blanks, ' ', options.tab);
    if (!delete_selection()) {
        return;
    }
    view_place(v);
    insert_text(blanks, options.tab - v->column % options.tab);
}

/* --- keys --- */

static void to_line_end(int select)
{
    go_to(text_end(view->doc->text, view->cursor), select);
}

static void put_mark(int number)
{
    char text[40];
    marks[number] = view->cursor;
    mark_docs[number] = view->doc;
    snprintf(text, sizeof(text), "Mark %d is set. Ctrl+Q %d comes back here.", number, number);
    status(text);
}

/* The second key after Ctrl+K and Ctrl+Q, as in WordStar and the Turbo languages. */
static int prefixed_key(struct event *e)
{
    int first = prefix;
    int key = e->code;
    struct text *t = view->doc->text;
    prefix = 0;
    status("");
    if (first == 'P') {                /* the next key goes into the text as it is */
        char c = e->ctrl && key >= 'A' && key <= 'Z' ? key - 64 : e->ch;
        if (c && c != '\n') {
            doc_begin(view->doc);
            insert_text(&c, 1);
        }
        return 1;
    }
    if (key >= '0' && key <= '9') {
        if (first == 'K') {
            put_mark(key - '0');
        } else if (mark_docs[key - '0'] == view->doc) {
            go_to(marks[key - '0'], 0);
            view_center(view);
        } else {
            status("This mark is not set in this file.");
        }
        return 1;
    }
    if (first == 'K') {
        switch (key) {
        case 'B':
            block_begin = view->cursor;
            block_doc = view->doc;
            status("The block begins here. Go to its end and press Ctrl+K K.");
            break;
        case 'K':
            if (block_doc == view->doc) {
                view->anchor = block_begin;
            } else {
                status("Ctrl+K B sets the beginning of the block first.");
            }
            break;
        case 'C':
            do_command(M_COPY);
            break;
        case 'V':
            do_command(M_PASTE);
            break;
        case 'Y':
            do_command(M_CLEAR);
            break;
        case 'S':
        case 'D':
            do_command(M_SAVE);
            break;
        case 'X':
            do_command(M_SAVE);
            do_command(M_EXIT);
            break;
        case 'Q':
            do_command(M_EXIT);
            break;
        case 'H':
            go_to(view->cursor, 0);
            break;
        case 'I':
            tab_key(0);
            break;
        case 'U':
            tab_key(1);
            break;
        case 'R':
            do_command(M_OPEN);
            break;
        }
        return 1;
    }
    switch (key) {
    case 'F':
        do_command(M_FIND);
        break;
    case 'A':
        do_command(M_CHANGE);
        break;
    case 'Y':
        erase(view->cursor, text_end(t, view->cursor));
        break;
    case 'L':
        do_command(M_UNDO);
        break;
    case 'S':
        go_to(text_start(t, view->cursor), 0);
        break;
    case 'D':
        to_line_end(0);
        break;
    case 'R':
        go_to(0, 0);
        break;
    case 'C':
        go_to(t->length, 0);
        break;
    case 'E':
        go_vertical(view->top - view->line, 0);
        break;
    case 'X':
        go_vertical(view->top + view->rows - 1 - view->line, 0);
        break;
    case 110:                          /* [ and ] */
    case 111:
        go_bracket(0);
        break;
    }
    return 1;
}

static int control_key(struct event *e)
{
    struct text *t = view->doc->text;
    int at = view->cursor;
    switch (e->code) {
    case KEY_LEFT:
        go_to(word_left(at), e->shift);
        return 1;
    case KEY_RIGHT:
        go_to(word_right(at), e->shift);
        return 1;
    case KEY_HOME:
        go_to(0, e->shift);
        return 1;
    case KEY_END:
        go_to(t->length, e->shift);
        return 1;
    case KEY_UP:
    case 'W':
        scroll(-1);
        return 1;
    case KEY_DOWN:
        scroll(1);
        return 1;
    case KEY_PGUP:                     /* sideways, as in DOS */
        view->left = view->left > TEXT_COLS ? view->left - TEXT_COLS : 0;
        go_to(column_to_offset(view, view->start, view->left), e->shift);
        return 1;
    case KEY_PGDN:
        go_to(column_to_offset(view, view->start, view->left + TEXT_COLS), e->shift);
        return 1;
    case KEY_ENTER:                    /* to the start of the next line */
        go_vertical(1, 0);
        go_home(0);
        return 1;
    case KEY_BACKSPACE:
        erase(word_left(at), at);
        return 1;
    case 'T':
    case KEY_DEL:
        erase(at, word_right(at));
        return 1;
    case 'Y':
        delete_line();
        return 1;
    case 'N':
        doc_begin(view->doc);
        if (doc_change(view->doc, at, 0, "\n", 1)) {
            view->cursor = at;
        }
        return 1;
    case 'E':
        go_vertical(-1, 0);
        return 1;
    case 'D':
        go_to(at + 1, 0);
        return 1;
    case 'R':
        go_page(-1, 0);
        return 1;
    case 'H':
        backspace();
        return 1;
    case 'I':
        tab_key(0);
        return 1;
    case 'M':
        new_line();
        return 1;
    case 111:                          /* ] */
        go_bracket(e->shift);
        return 1;
    case 'K':
    case 'Q':
    case 'P':
        prefix = e->code;
        status(prefix == 'K' ? "Ctrl+K: B K block  C copy  V paste  Y delete  S save  X Q leave  0-9 set mark"
             : prefix == 'Q' ? "Ctrl+Q: F find  A change  Y delete to line end  R C start, end  0-9 go to mark"
             : "The next key goes into the text as it is.");
        return 1;
    }
    return 0;
}

int edit_pending(void)
{
    return prefix != 0;
}

int edit_key(struct event *e)
{
    struct text *t = view->doc->text;
    int at = view->cursor;
    int from;
    int to;
    if (prefix) {
        return prefixed_key(e);
    }
    if (e->ctrl && !e->alt) {
        return control_key(e);
    }
    if (e->alt) {
        return 0;
    }
    switch (e->code) {
    case KEY_LEFT:
        go_to(!e->shift && selection(view, &from, &to) ? from : at - 1, e->shift);
        return 1;
    case KEY_RIGHT:
        go_to(!e->shift && selection(view, &from, &to) ? to : at + 1, e->shift);
        return 1;
    case KEY_UP:
        go_vertical(-1, e->shift);
        return 1;
    case KEY_DOWN:
        go_vertical(1, e->shift);
        return 1;
    case KEY_PGUP:
        go_page(-1, e->shift);
        return 1;
    case KEY_PGDN:
        go_page(1, e->shift);
        return 1;
    case KEY_HOME:
        go_home(e->shift);
        return 1;
    case KEY_END:
        to_line_end(e->shift);
        return 1;
    case KEY_INS:
        overwrite = !overwrite;
        return 1;
    case KEY_DEL:
        if (selection(view, &from, &to)) {
            doc_begin(view->doc);
            delete_selection();
        } else if (at < t->length) {
            erase_more(at, at + 1, KEY_DEL);
        }
        return 1;
    case KEY_BACKSPACE:
        backspace();
        return 1;
    case KEY_ENTER:
        new_line();
        return 1;
    case KEY_TAB:
        tab_key(e->shift);
        return 1;
    case KEY_ESC:
        if (!selection(view, &from, &to)) {
            clear_problems();
        }
        go_to(at, 0);
        return 1;
    }
    if (e->ch >= ' ') {
        type_character(e->ch);
        return 1;
    }
    return 0;
}

/* --- mouse --- */

static int dragging;                   /* 1 selecting, 2 vertical bar, 3 horizontal bar, 4 the border */

static int offset_under(struct view *v, int col, int row)
{
    int line = v->top + row - v->row - 1;
    int column = v->left + col - 1;
    if (line < 0) {
        line = 0;
    }
    if (line > v->doc->text->lines) {
        return v->doc->text->length;
    }
    return column_to_offset(v, text_line_start(v->doc->text, line), column < 0 ? 0 : column);
}

static void drag_bar(struct view *v, int row)
{
    int track = v->rows - 2;
    int place = row - v->row - 2;
    if (place < 0) {
        place = 0;
    }
    if (place > track - 1) {
        place = track - 1;
    }
    go_line(place * v->doc->text->lines / (track - 1));
}

static void click_bar(struct view *v, struct event *e)
{
    int place = e->row - v->row - 1;
    int thumb = 1 + v->thumbs / 81;
    if (place == 0) {
        go_vertical(-1, 0);
    } else if (place == v->rows - 1) {
        go_vertical(1, 0);
    } else if (place == thumb) {
        dragging = 2;
    } else {
        go_page(place < thumb ? -1 : 1, 0);
    }
}

static void click_bottom(struct view *v, struct event *e)
{
    int thumb = 2 + v->thumbs % 81;
    int step = e->col == 1 ? -1 : e->col == con.cols - 2 ? 1 : e->col < thumb ? -TEXT_COLS / 2 : e->col > thumb ? TEXT_COLS / 2 : 0;
    int column;
    if (step == 0) {
        dragging = 3;
        return;
    }
    column = v->column + step;
    go_to(column_to_offset(v, v->start, column < 0 ? 0 : column), 0);
}

/* Mouse events in the window v, which is the active one by now. */
void mouse_edit(struct event *e, struct view *v)
{
    int bottom = v->row + v->rows + 1;
    int from;
    int to;
    if (e->kind == E_UP) {
        dragging = 0;
        return;
    }
    if (e->kind == E_WHEEL) {
        scroll(3 * e->wheel);
        return;
    }
    if (e->kind == E_DRAG) {
        if (dragging == 1) {
            if (e->row <= v->row) {
                v->top -= v->top > 0;
            } else if (e->row >= bottom && v->top + v->rows <= v->doc->text->lines) {
                v->top++;
            }
            go_to(offset_under(v, e->col, e->row <= v->row ? v->row + 1 : e->row >= bottom ? bottom - 1 : e->row), 1);
        } else if (dragging == 2) {
            drag_bar(v, e->row);
        } else if (dragging == 3) {
            int place = e->col - 2;
            go_to(column_to_offset(v, v->start, place < 0 ? 0 : place * 200 / 75), 0);
        } else if (dragging == 4) {
            move_border(e->row);
        } else if (e->col == con.cols - 1 && e->row > v->row && e->row < bottom) {
            click_bar(v, e);
        }
        return;
    }
    dragging = 0;
    if (e->row <= v->row) {
        dragging = v == &views[1] ? 4 : 0;
        return;
    }
    if (e->row == bottom) {
        click_bottom(v, e);
        return;
    }
    if (e->col == con.cols - 1) {
        click_bar(v, e);
        return;
    }
    if (e->kind == E_DOUBLE) {
        word_at(offset_under(v, e->col, e->row), &from, &to);
        go_to(from, 0);
        go_to(to, 1);
        return;
    }
    go_to(offset_under(v, e->col, e->row), 0);
    v->anchor = v->cursor;
    dragging = 1;
}
