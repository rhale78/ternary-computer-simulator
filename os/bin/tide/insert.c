/* insert.c - blocks that are written complete, with their end, and the first program of somebody who begins. */
#include "tide.h"

/* What is between two bars is selected afterwards: writing replaces it. A deeper line has four blanks. */
static const char *const blocks_of[] = {
    "if |condition|\n    \nend if",
    "if |condition|\n    \nelse\n    \nend if",
    "for |item| in things\n    say item\nend for",
    "for |i| in 1..10\n    say i\nend for",
    "while |condition|\n    \nend while",
    "match |value|\n    1 then say \"one\"\n    2, 3 then say \"some\"\n    else say \"many\"\nend match",
    "fun |name|(a: int) -> int\n    return a\nend fun",
    "class |Name|\n    let title: text\n    var count = 0\n    new(title)\n\n    fun show_it()\n        say title, count\n    end fun\nend class",
    "on change(|value|) from old\n    say old, \"->\", value\nend on",
    "once |condition|\n    say \"now\"\nend once",
    "every |1| s\n    say clock.second\nend every",
    "try\n    |fail| \"wrong\"\ncatch e\n    say e\nend try",
    "test \"|name|\"\n    assert 1 + 1 = 2\nend test",
    "window |Main| \"Counter\" size 30 by 8\n    var count = 0\n    label shown at 2, 1 \"Count: {count}\"\n    button more at 2, 3 \"&More\"\n"
        "    on more.clicked do count += 1\nend window\n\nshow Main()"
};

/* Writes the block at the cursor, with the blanks of its line. In a line with something in it, it comes below. */
void insert_block(int which)
{
    static char text[1500];            /* the longest block, and 80 blanks in each of its lines */
    char blanks[82];
    int from = -1;
    int to = -1;
    int count = 0;
    int width;
    int length;
    int at;
    int remove = 0;
    view_place(view);
    length = fetch_line(view->doc, view->start);
    line_text[length] = 0;
    width = strspn(line_text, " \t");
    at = view->start + length;
    if (width == length) {                                 /* an empty line: its blanks up to the cursor count */
        width = view->cursor - view->start;
        remove = length;
        at = view->start;
    }
    width = width > 80 ? 80 : width;
    memcpy(blanks, line_text, width);
    if (!remove && length) {
        text[count++] = '\n';
    }
    memcpy(text + count, blanks, width);
    count += width;
    for (const char *s = blocks_of[which]; *s; s++) {
        if (*s == '|') {
            *(from < 0 ? &from : &to) = at + count;
        } else {
            text[count++] = *s;
        }
        if (*s == '\n' && s[1] != '\n') {
            if (count + width + strlen(s) > sizeof(text)) {
                width = 0;                                 /* a longer block than those above: better without blanks than not at all */
            }
            memcpy(text + count, blanks, width);
            count += width;
        }
    }
    doc_begin(view->doc);
    if (doc_change(view->doc, at, remove, text, count)) {
        go_to(from, 0);
        go_to(to, 1);
    }
}

/* The lesson: a program with remarks that say what to do next. */
void first_program(void)
{
    int length;
    char *text;
    while (!words_some()) {
    }
    text = lesson(&length);
    if (text == NULL) {
        help("lesson");                 /* the file is not there, and help() says so */
        return;
    }
    do_command(M_NEW);
    if (view->doc->path[0] == 0 && view->doc->text->length == 0) {
        doc_begin(view->doc);
        doc_change(view->doc, 0, 0, text, length);
        go_to(0, 0);
    }
}
