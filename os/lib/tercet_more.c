/* tercet_more.c - functions of Tercet for every day: padding, places, shuffling, sorting by a key, pairs, CSV. */
#include <tercet.h>
#include <string.h>

#define LIST(p) ((struct t_list *)(p))
#define TEXT(p) ((struct t_text *)(p))

int t_random(int from, int to, int line);
int t_sort_by(int list, int keys, struct t_type *type, int sign);

static int one_letter(int text, int usual, const char *what, int line)
{
    if (text == 0) {
        return usual;
    }
    if (TEXT(text)->length != 1) {
        int mark = t_open(line);
        t_puts("one character is needed to ", 27);
        t_puts(what, strlen(what));
        t_puts(", not ", 6);
        t_put_quoted(text);
        t_fail(t_close(mark), line);
    }
    return TEXT(text)->at[0];
}

/* by 0: with blanks */
static int padded(int text, int width, int by, int in_front, int line)
{
    int c = one_letter(by, ' ', "fill a text", line);
    int left = width - TEXT(text)->length;
    int mark;
    if (left <= 0) {
        return text;
    }
    if (width > T_MOST_TEXT) {
        t_failc("a text cannot have so many characters", line);
    }
    mark = t_open(line);
    if (!in_front) {
        t_put(text);
    }
    while (left--) {
        t_putc(c);
    }
    if (in_front) {
        t_put(text);
    }
    return t_close(mark);
}

int t_padded(int text, int width, int by, int line)      { return padded(text, width, by, 0, line); }
int t_padded_left(int text, int width, int by, int line) { return padded(text, width, by, 1, line); }

/* find, when it is a mistake that there is none */
int t_index(int list, int value, struct t_type *type, int line)
{
    int place = t_search(list, value, type);
    if (place < 0) {
        int mark = t_open(line);
        (*type->show)(value, type);
        t_puts(" is not in this list", 20);
        t_kind = T_PLACE;
        t_fail(t_close(mark), line);
    }
    return place;
}

int t_text_index(int text, int what, int line)
{
    int place = t_find(text, what);
    if (place < 0) {
        int mark = t_open(line);
        t_put_quoted(what);
        t_puts(" is not in this text", 20);
        t_kind = T_PLACE;
        t_fail(t_close(mark), line);
    }
    return place;
}

/* Each order is as likely as any other (Fisher and Yates). */
int t_shuffle(int list)
{
    int *at = LIST(list)->at;
    for (int i = LIST(list)->count - 1; i > 0; i--) {
        int j = t_random(0, i, 0);
        int x = at[i];
        at[i] = at[j];
        at[j] = x;
    }
    return 0;
}

int t_sort_keys(int list, int function, struct t_type *type, int line)
{
    int count = LIST(list)->count;
    int keys = t_list_new(count, 1, line);
    for (int i = 0; i < count; i++) {
        int key = (*(int (**)())function)(function, LIST(list)->at[i]);
        LIST(keys)->at[i] = key;
        if (LIST(list)->count != count) {
            t_failc("the list has changed while it was sorted", line);
        }
    }
    t_sort_by(list, keys, type, 1);
    return 0;
}

static int pair(int a, int b)
{
    int two[2];
    two[0] = a;
    two[1] = b;
    return t_tuple_words(1, 2, two);
}

int t_numbered(int list, int line)
{
    int count = LIST(list)->count;
    int pairs = t_list_new(count, 1, line);
    for (int i = 0; i < count; i++) {
        int one = pair(i, LIST(list)->at[i]);
        LIST(pairs)->at[i] = one;
    }
    return pairs;
}

int t_items(int map, int line)
{
    int pairs = t_list_new(0, 1, line);
    for (int i = 0; (i = t_map_next(map, i)) != 0;) {
        t_add(pairs, pair(t_map_key(map, i), t_map_value(map, i)), line);
    }
    return pairs;
}

/* --- tables as text --- the rules of csv.h, with columns of any length */

int t_from_csv(int text, int mark, int line)
{
    struct t_text *t = TEXT(text);
    int between = one_letter(mark, ',', "stand between columns", line);
    int rows = t_list_new(0, 1, line);
    int i = 0;
    while (i < t->length) {
        int row = t_list_new(0, 1, line);
        int more;
        t_add(rows, row, line);
        do {
            int column = t_open(line);
            int quoted = t->at[i] == '"' && i < t->length;
            i += quoted;
            while (i < t->length && (quoted || t->at[i] != between && t->at[i] != '\n')) {
                int c = t->at[i++];
                if (quoted && c == '"') {
                    if (i == t->length || t->at[i] != '"') {
                        quoted = 0;        /* what follows up to the comma belongs to it as well */
                        continue;
                    }
                    i++;
                }
                if (c != '\r') {
                    t_putc(c);
                }
            }
            t_add(row, t_close(column), line);
            more = i < t->length && t->at[i] == between;
            i++;
        } while (more);
    }
    return rows;
}

int t_to_csv(int rows, int mark, int line)
{
    int between = one_letter(mark, ',', "stand between columns", line);
    int whole = t_open(line);
    for (int r = 0; r < LIST(rows)->count; r++) {
        struct t_list *row = LIST(LIST(rows)->at[r]);
        for (int c = 0; c < row->count; c++) {
            struct t_text *t = TEXT(row->at[c]);
            int quotes = 0;
            for (int i = 0; i < t->length; i++) {
                quotes |= t->at[i] == between || t->at[i] == '"' || t->at[i] == '\n' || t->at[i] == '\r';
            }
            if (c) {
                t_putc(between);
            }
            if (!quotes) {
                t_put((int)t);
                continue;
            }
            t_putc('"');
            for (int i = 0; i < t->length; i++) {
                if (t->at[i] == '"') {
                    t_putc('"');
                }
                t_putc(t->at[i]);
            }
            t_putc('"');
        }
        t_putc('\n');
    }
    return t_close(whole);
}
