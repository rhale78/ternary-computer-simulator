/* pattern.c - . * + ? [] ^ $ | and \.

   A pattern is a row of items, one alternative behind the other, each with FOUND at its end. While a line is read, a list
   holds every item that could take the next character. All ways are followed at once, so a pattern such as a*a*a*b
   costs no more than any other. */
#include "grep.h"
#include <ctype.h>
#include <string.h>

#define MOST  243
#define ROOM  729

enum { ONE, ANY, SET, NOT_IN_SET, LINE_START, LINE_END, FOUND };

struct item {
    char kind;
    char repeat;                           /* 0, or one of * + ? */
    int  value;                            /* the character, or where the set begins in `sets` */
};

static struct item items[MOST];
static int item_count;
static char sets[ROOM];                    /* pairs: from, to. A pair with from > to ends a set */
static int set_length;
static int starts[MOST];                   /* the first item of each alternative */
static int start_count;
static int fold;

static int list[2][MOST];
static int list_count[2];
static int mark[MOST];                     /* the position for which an item is in the list already, + 1 */
static int found;
static int first_upper = -1;               /* what every match begins with, when that is one character; -1 when it is not */
static int first_lower;
static char word[MOST];                    /* the whole pattern when it is only characters, as most are; large ones with /I */
static int word_length;

static void add_item(int kind, int value)
{
    items[item_count].kind = kind;
    items[item_count].repeat = 0;
    items[item_count++].value = value;
}

static void add_range(int from, int to)
{
    sets[set_length++] = from;
    sets[set_length++] = to;
}

/* Reads what stands between [ and ]. Returns the place behind it, or NULL. */
static const char *read_set(const char *p)
{
    int not = *p == '^';
    int first = 1;
    p += not;
    add_item(not ? NOT_IN_SET : SET, set_length);
    while (*p && (*p != ']' || first) && set_length < ROOM - 4) {
        int from;
        int to;
        first = 0;
        if (*p == '\\' && p[1]) {
            p++;
        }
        from = to = *p++;
        if (*p == '-' && p[1] && p[1] != ']') {
            p++;
            if (*p == '\\' && p[1]) {
                p++;
            }
            to = *p++;
        }
        if (from > to) {
            return NULL;
        }
        add_range(from, to);
    }
    add_range(1, 0);
    return *p == ']' ? p + 1 : NULL;
}

char *pattern_read(const char *text, int any_case)
{
    const char *p = text;
    int fresh = 1;                         /* nothing of this alternative has been read */
    fold = any_case;
    starts[start_count++] = 0;
    while (*p) {
        int c = *p++;
        if (item_count > MOST - 4) {
            return "it is too long";
        }
        if (c == '|') {
            add_item(FOUND, 0);
            starts[start_count++] = item_count;
            fresh = 1;
            continue;
        }
        if (c == '^' && fresh) {
            add_item(LINE_START, 0);
            fresh = 0;
            continue;
        }
        fresh = 0;
        if (c == '$' && (*p == 0 || *p == '|')) {
            add_item(LINE_END, 0);
        } else if (c == '*' || c == '+' || c == '?') {
            int last = item_count - 1;
            if (last < starts[start_count - 1] || items[last].kind >= LINE_START || items[last].repeat) {
                return "* + ? have nothing before them to repeat. \\* is a star";
            }
            items[last].repeat = c;
        } else if (c == '.') {
            add_item(ANY, 0);
        } else if (c == '[') {
            p = read_set(p);
            if (p == NULL) {
                return "a set such as [a-z] is not complete. \\[ is a bracket";
            }
        } else {
            if (c == '\\') {
                if (*p == 0) {
                    return "a \\ at the end has nothing to stand for. \\\\ is a backslash";
                }
                c = *p++;
            }
            add_item(ONE, fold ? toupper(c) : c);
        }
    }
    add_item(FOUND, 0);
    if (start_count == 1 && items[0].kind == ONE && (items[0].repeat == 0 || items[0].repeat == '+')) {
        first_upper = items[0].value;
        first_lower = fold ? tolower(first_upper) : first_upper;
        while (items[word_length].kind == ONE && items[word_length].repeat == 0) {
            word[word_length] = items[word_length].value;
            word_length++;
        }
        if (word_length < item_count - 1) {
            word_length = 0;
        }
    }
    return NULL;
}

static int in_set(const char *pair, int c)
{
    for (; pair[0] <= pair[1]; pair += 2) {
        if (c >= pair[0] && c <= pair[1]) {
            return 1;
        }
    }
    return 0;
}

static int takes(const struct item *it, int c)
{
    int inside;
    switch (it->kind) {
    case ONE: return it->value == (fold ? toupper(c) : c);
    case ANY: return 1;
    }
    inside = in_set(sets + it->value, c) || fold && (in_set(sets + it->value, toupper(c)) || in_set(sets + it->value, tolower(c)));
    return inside == (it->kind == SET);
}

/* Item i can be next at this place, and so can those behind it when it may be missing. */
static void enter(int side, int i, int place, int length)
{
    for (;; i++) {
        if (mark[i] == place + 1) {
            return;
        }
        mark[i] = place + 1;
        switch (items[i].kind) {
        case FOUND:
            found = 1;
            return;
        case LINE_START:
            if (place != 0) {
                return;
            }
            break;
        case LINE_END:
            if (place != length) {
                return;
            }
            break;
        default:
            list[side][list_count[side]++] = i;
            if (items[i].repeat != '*' && items[i].repeat != '?') {
                return;
            }
        }
    }
}

/* Where the next character is that the pattern can begin with, or end. */
static const char *first_in(const char *p, const char *end)
{
    if (first_upper == first_lower) {
        p = memchr(p, first_upper, end - p);
        return p ? p : end;
    }
    while (p < end && *p != first_upper && *p != first_lower) {
        p++;
    }
    return p;
}

static int word_found(const char *line, int length)
{
    const char *end = line + length - word_length + 1;     /* it cannot begin here any more */
    for (const char *p = line; p < end && (p = first_in(p, end)) < end; p++) {
        if (fold ? strnicmp(p, word, word_length) == 0 : memcmp(p, word, word_length) == 0) {
            return 1;
        }
    }
    return 0;
}

int pattern_found(const char *line, int length)
{
    int side = 0;
    if (word_length) {
        return word_found(line, length);
    }
    memset(mark, 0, item_count * sizeof(int));
    list_count[0] = 0;
    found = 0;
    for (int place = 0; ; place++) {
        int c;
        if (first_upper >= 0 && list_count[side] == 0) {       /* nothing has begun: on to where something can */
            place = first_in(line + place, line + length) - line;
        }
        for (int i = 0; i < start_count; i++) {
            enter(side, starts[i], place, length);
        }
        if (found || place == length) {
            return found;
        }
        c = line[place];
        list_count[!side] = 0;
        for (int i = 0; i < list_count[side]; i++) {
            int at = list[side][i];
            if (takes(&items[at], c)) {
                if (items[at].repeat == '*' || items[at].repeat == '+') {
                    enter(!side, at, place + 1, length);
                }
                if (items[at].repeat != '*') {
                    enter(!side, at + 1, place + 1, length);
                }
            }
        }
        side = !side;
    }
}
