/* inout.c - translates the statements that bring values out and in: PRINT, INPUT, READ and DATA. */
#include "basic.h"

/* --- PRINT --- */

static void print_using(void)
{
    int newline = 1;
    next();
    expression_of(TEXT);
    emit_do(do_using);
    if (!take_sign(';')) {
        need_sign(',');
    }
    while (!at_end()) {
        int type = expression();
        newline = 1;
        if (type == WHOLE) {
            convert(WHOLE, REAL);
        }
        emit_do(type == TEXT ? do_using_text : do_using_real);
        if (!is_sign(';') && !is_sign(',')) {
            break;
        }
        next();
        newline = 0;
    }
    emit_do(do_using_end);
    if (newline) {
        emit_do(do_newline);
    }
}

static void print_items(void)
{
    int newline = 1;
    while (!at_end()) {
        newline = 0;
        if (take_sign(';')) {
            continue;
        }
        if (take_sign(',')) {
            emit_do(do_zone);
            continue;
        }
        newline = 1;
        if (is_word("TAB") || is_word("SPC")) {
            action what = token.name[0] == 'T' ? do_tab : do_spaces;
            next();
            need_sign('(');
            expression_of(WHOLE);
            need_sign(')');
            emit_do(what);
        } else {
            int type = expression();
            emit_do(type == TEXT ? do_print_text : type == REAL ? do_print_real : do_print_whole);
        }
    }
    if (newline) {
        emit_do(do_newline);
    }
}

void print_statement(void)
{
    int to_file;
    next();
    to_file = is_sign('#');
    if (to_file) {
        file_value();
        emit_do(do_channel);
        if (!at_end()) {
            need_sign(',');
        }
    }
    if (is_key(K_USING)) {
        print_using();
    } else {
        print_items();
    }
    if (to_file) {
        emit_do(do_channel_end);
    }
}

/* WRITE #1, a$, b: as INPUT # can read it again, with commas and quotes and without spaces */
void write_statement(void)
{
    int to_file;
    next();
    to_file = is_sign('#');
    if (to_file) {
        file_value();
        emit_do(do_channel);
        if (!at_end()) {
            need_sign(',');
        }
    }
    if (!at_end()) {
        for (;;) {
            int type = expression();
            emit_do(type == TEXT ? do_write_text : type == REAL ? do_write_real : do_write_whole);
            if (!take_sign(',') && !take_sign(';')) {
                break;
            }
            emit_do(do_comma);
        }
    }
    emit_do(do_newline);
    if (to_file) {
        emit_do(do_channel_end);
    }
}

/* --- INPUT and READ --- */

/* Pushes the addresses of a list of variables, then their types - three possible types, so nine of them are the nine
   trits of one number - and how many they are. */
static void places(void)
{
    int types = 0;
    int count = 0;
    int weight = 1;
    do {
        if (count == 9) {
            fail("At most 9 variables fit into one statement");
        }
        types += weight * place();
        weight *= 3;
        count++;
    } while (take_sign(','));
    emit1(O_PUSH, types);
    emit1(O_PUSH, count);
}

/* "question"; or "question", - the comma leaves out the question mark. */
static void question(int mark)
{
    char text[200];
    text[0] = 0;
    take_sign(';');
    if (token.kind == T_STRING) {
        int length = token.length < 190 ? token.length : 190;
        memcpy(text, token.start, length);
        text[length] = 0;
        next();
        if (take_sign(',')) {
            mark = 0;
        } else {
            need_sign(';');
        }
    }
    if (mark) {
        strcat(text, "? ");
    }
    emit1(O_PUSHTEXT, (int)text_from(text, strlen(text)));
}

void input_statement(int line)
{
    int from_file;
    next();
    from_file = is_sign('#');
    if (from_file) {
        file_value();
        need_sign(',');
    } else {
        question(!line);
    }
    if (!line) {
        places();
        emit_do(from_file ? do_file_input : do_input);
        return;
    }
    if (place() != TEXT && !checking) {
        fail("LINE INPUT needs a text variable, such as A$");
    }
    emit_do(from_file ? do_file_line : do_line_input);
}

void read_statement(void)
{
    next();
    emit1(O_PUSH, 0);
    places();
    emit_do(do_read);
}

/* DATA 1, two, "three, four" : the items are collected now; the statement itself does nothing. */
void data_statement(void)
{
    char *p = token.start + 4;
    for (;;) {
        char *start;
        char *end;
        int quoted;
        while (*p == ' ' || *p == '\t') {
            p++;
        }
        quoted = *p == '"';
        if (quoted) {
            start = ++p;
            while (*p && *p != '"') {
                p++;
            }
            end = p;
            p += *p == '"';
            while (*p == ' ') {
                p++;
            }
        } else {
            start = p;
            while (*p && *p != ',' && *p != ':' && *p != '\'') {
                p++;
            }
            end = p;
            while (end > start && (end[-1] == ' ' || end[-1] == '\t')) {
                end--;
            }
        }
        data_add(start, end - start, quoted);
        if (*p != ',') {
            break;
        }
        p++;
    }
    source = p;
    next();
}
