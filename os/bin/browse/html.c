/* html.c - a page becomes lines. There is no tree of the page in memory: one walk through the source writes the lines.
   A table is walked through twice, because its columns need to know how wide their cells are.

   token        the next piece of the source: a text or a tag
   flow         words become lines: margins, lists, styles
   tables       cells are laid out in a side room, and then put beside each other
   fields       what the user can change; their values stay in the source until then */
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <stdio.h>
#include "page.h"

#define MOST_TEXT  200000              /* trytes of laid out text */
#define MOST_LINES 10000
#define MOST_SPOTS 3000
#define WIDEST     132                 /* letters in a line */
#define SIDE_TEXT  15000               /* for one row of a table */
#define SIDE_LINES 1200
#define MOST_COLS  16                  /* of a table. One with more just flows */
#define CELL_MOST  3000                /* and so does one with this much text in a cell, */
#define ROW_MOST   5000                /* or in a row */
#define LISTS      8
#define NARROW     12                  /* a cell with less than this has no margins */
#define SEE        243                 /* so many tokens between two looks at the keyboard */
#define FIELD_COLS 40
#define MOST_OPTIONS 243

/* --- tokens ------------------------------------------------------------------------------------------------------------ */

enum { T_OTHER, T_A, T_B, T_I, T_CODE, T_PRE, T_BR, T_HR, T_P, T_BLOCK, T_HEAD1, T_HEAD2, T_UL, T_OL, T_LI, T_QUOTE, T_DT, T_DD,
       T_IMG, T_TABLE, T_TR, T_CELL, T_HEADCELL, T_GROUP, T_CAPTION, T_FORM, T_INPUT, T_BUTTON, T_OPTION, T_META, T_BASE, T_FRAME,
       T_BODY,
       T_SKIP, T_TITLE, T_SELECT, T_AREA };      /* from T_SKIP on: what is inside belongs to the tag */

/* Known by the first five letters, packed into a number, and by the length: that tells all of these from each other. */
struct tag { const char *name; int what; };
static const struct tag tags[] = {
    { "a", T_A }, { "b", T_B }, { "strong", T_B }, { "i", T_I }, { "em", T_I }, { "u", T_I }, { "cite", T_I }, { "dfn", T_I },
    { "var", T_I }, { "ins", T_I }, { "mark", T_B }, { "code", T_CODE }, { "tt", T_CODE }, { "kbd", T_CODE }, { "samp", T_CODE },
    { "pre", T_PRE }, { "listing", T_PRE }, { "br", T_BR }, { "hr", T_HR }, { "p", T_P }, { "div", T_BLOCK }, { "center", T_BLOCK },
    { "section", T_BLOCK }, { "article", T_BLOCK }, { "header", T_BLOCK }, { "footer", T_BLOCK }, { "main", T_BLOCK },
    { "nav", T_BLOCK }, { "aside", T_BLOCK }, { "address", T_BLOCK }, { "figure", T_BLOCK }, { "figcaption", T_BLOCK },
    { "fieldset", T_BLOCK }, { "legend", T_BLOCK }, { "details", T_BLOCK }, { "summary", T_BLOCK }, { "hgroup", T_BLOCK },
    { "frameset", T_BLOCK }, { "noframes", T_BLOCK }, { "optgroup", T_BLOCK }, { "h1", T_HEAD1 }, { "h2", T_HEAD1 },
    { "h3", T_HEAD2 }, { "h4", T_HEAD2 }, { "h5", T_HEAD2 }, { "h6", T_HEAD2 }, { "ul", T_UL }, { "dir", T_UL }, { "menu", T_UL },
    { "ol", T_OL }, { "li", T_LI }, { "blockquote", T_QUOTE }, { "dl", T_P }, { "dt", T_DT }, { "dd", T_DD }, { "img", T_IMG },
    { "table", T_TABLE }, { "tr", T_TR }, { "td", T_CELL }, { "th", T_HEADCELL }, { "thead", T_GROUP }, { "tbody", T_GROUP },
    { "tfoot", T_GROUP }, { "caption", T_CAPTION }, { "form", T_FORM }, { "input", T_INPUT }, { "button", T_BUTTON },
    { "option", T_OPTION }, { "meta", T_META }, { "base", T_BASE }, { "frame", T_FRAME }, { "iframe", T_FRAME },
    { "body", T_BODY }, { "script", T_SKIP }, { "style", T_SKIP }, { "svg", T_SKIP }, { "template", T_SKIP }, { "title", T_TITLE },
    { "select", T_SELECT }, { "textarea", T_AREA },
};
#define TAGS  (sizeof(tags) / sizeof(struct tag))
#define BOXES 243
static struct { int key; char length; char what; } boxes[BOXES];

enum { K_END, K_TEXT, K_TAG };
struct token {
    int kind;
    int at;                            /* where it begins */
    int next;                          /* and where the next one does */
    int what;                          /* of a tag */
    int closing;                       /* </... */
    int from;                          /* what is inside of those from T_SKIP on */
    int to;
};

static const char *s;                  /* the source */

static char code_of[128];              /* a and A are 1, z 26, 0 27 ... and what cannot be in a name 0 */

static void fill_boxes(void)
{
    for (int c = '0'; c <= '9'; c++) {
        code_of[c] = c - '0' + 27;
    }
    for (int c = 'a'; c <= 'z'; c++) {
        code_of[c] = c - 'a' + 1;
        code_of[c - 32] = c - 'a' + 1;
    }
    for (int i = 0; i < TAGS; i++) {
        int length = strlen(tags[i].name);
        int key = 0;
        int b;
        for (int k = 0; k < length && k < 5; k++) {
            key = key * 40 + code_of[tags[i].name[k]];
        }
        b = key % BOXES;
        while (boxes[b].length) {
            b = b == BOXES - 1 ? 0 : b + 1;
        }
        boxes[b].key = key;
        boxes[b].length = length;
        boxes[b].what = tags[i].what;
    }
}

/* Which tag begins with this name. *after is set behind the name. */
static int what_is(const char *name, const char *end, const char **after)
{
    const char *p = name;
    int key = 0;
    int length;
    int b;
    int c;
    while (p < end && (c = *p) > ' ' && c != '>' && c != '/') {
        if (p - name < 5) {
            key = key * 40 + (c < 128 ? code_of[c] : 0);
        }
        p++;
    }
    *after = p;
    length = p - name;
    b = key % BOXES;
    while (boxes[b].length) {
        if (boxes[b].key == key && boxes[b].length == length) {
            return boxes[b].what;
        }
        b = b == BOXES - 1 ? 0 : b + 1;
    }
    return T_OTHER;
}

/* Behind the > of the tag that begins at `at`. A quote counts only behind a = */
static int tag_end(int at, int end)
{
    int after = 0;                     /* the last thing was a = */
    while (at < end) {
        int c = s[at++];
        if (c == '>') {
            return at;
        }
        if (after && (c == '"' || c == '\'')) {
            const char *q = memchr(s + at, c, end - at);
            if (q == NULL) {
                return end;
            }
            at = q - s + 1;
            after = 0;
        } else if (c > ' ') {
            after = c == '=';
        }
    }
    return end;
}

/* Where </name begins, for the tag at `tag`, or the end. */
static int find_close(int at, int end, int tag)
{
    int length = 0;
    const char *name = s + tag + 1;
    while (tag + 1 + length < end && isalnum(name[length])) {
        length++;
    }
    while (at < end) {
        const char *p = memchr(s + at, '<', end - at);
        if (p == NULL) {
            break;
        }
        at = p - s;
        if (at + 2 + length <= end && p[1] == '/' && strnicmp(p + 2, name, length) == 0) {
            return at;
        }
        at++;
    }
    return end;
}

static void token(struct token *t, int at, int end)
{
    int name;
    t->at = at;
    if (at >= end) {
        t->kind = K_END;
        t->next = end;
        return;
    }
    t->kind = K_TEXT;
    if (s[at] == '<' && at + 1 < end) {
        int c = s[at + 1];
        if (c == '!' || c == '?') {
            t->kind = K_TAG;
            t->what = T_OTHER;
            t->closing = 0;
            if (c == '!' && at + 3 < end && s[at + 2] == '-' && s[at + 3] == '-') {
                at += 2;               /* <!--> and <!---> are comments, too */
                while (at < end) {
                    const char *p = memchr(s + at, '>', end - at);
                    if (p == NULL) {
                        at = end;
                        break;
                    }
                    at = p - s + 1;
                    if (p[-1] == '-' && p[-2] == '-') {
                        break;
                    }
                }
                t->next = at;
            } else {
                const char *p = memchr(s + at, '>', end - at);
                t->next = p ? p - s + 1 : end;
            }
            return;
        }
        name = at + 1 + (c == '/');
        if (name < end && (c = s[name]) > 0 && c < 128 && code_of[c] > 0 && code_of[c] < 27) {
            const char *after;
            t->kind = K_TAG;
            t->closing = name > at + 1;
            t->what = what_is(s + name, s + end, &after);
            t->next = after < s + end && *after == '>' ? after - s + 1 : tag_end(after - s, end);
            if (t->what >= T_SKIP && !t->closing) {
                t->from = t->next;
                t->to = find_close(t->next, end, at);
                t->next = t->to;
            }
            return;
        }
        if (c == '/') {                /* </> and the like are nothing */
            const char *p = memchr(s + at, '>', end - at);
            t->kind = K_TAG;
            t->what = T_OTHER;
            t->closing = 1;
            t->next = p ? p - s + 1 : end;
            return;
        }
    }
    {
        const char *p = at + 1 < end ? memchr(s + at + 1, '<', end - at - 1) : NULL;
        t->next = p ? p - s : end;
    }
}

/* --- attributes -------------------------------------------------------------------------------------------------------- */

#define TAG_MOST 5000                  /* so far we look into a tag */

/* The value of an attribute, as letters with a 0, or -1. */
static int value_of(int at, int end, const char *name, char *to, int size)
{
    int wanted = strlen(name);
    int length = 0;
    end = tag_end(at + 1, at + TAG_MOST < end ? at + TAG_MOST : end);
    if (end > at && s[end - 1] == '>') {
        end--;
    }
    *to = 0;
    at++;
    while (at < end && s[at] > ' ' && s[at] != '/') {
        at++;                          /* the name of the tag */
    }
    while (at < end) {
        int from;
        int count;
        int found;
        while (at < end && (s[at] <= ' ' || s[at] == '/')) {
            at++;
        }
        from = at;
        while (at < end && s[at] > ' ' && s[at] != '=' && s[at] != '/') {
            at++;
        }
        count = at - from;
        found = count == wanted && strnicmp(s + from, name, wanted) == 0;
        while (at < end && s[at] <= ' ') {
            at++;
        }
        if (at < end && s[at] == '=') {
            int stop;
            at++;
            while (at < end && s[at] <= ' ') {
                at++;
            }
            if (at < end && (s[at] == '"' || s[at] == '\'')) {
                const char *q = memchr(s + at + 1, s[at], end - at - 1);
                stop = q ? q - s : end;
                at++;
            } else {
                stop = at;
                while (stop < end && s[stop] > ' ') {
                    stop++;
                }
            }
            while (found && at < stop && length < size - 1) {
                int c = s[at++];
                if (c == '&') {
                    int e = entity(s, &at, stop, 1);
                    c = e ? e : c;
                }
                if (c > 0) {
                    to[length++] = c;
                }
            }
            at = stop + 1;
        } else if (count == 0) {
            at++;                      /* a letter that cannot be there */
        }
        if (found) {
            to[length] = 0;
            return length;
        }
    }
    return -1;
}

int tag_value(struct page *p, int at, const char *name, char *to, int size)
{
    s = p->source;
    return value_of(at, p->size, name, to, size);
}

static int value_is(int at, int end, const char *name, const char *wanted)
{
    char text[21];
    return value_of(at, end, name, text, sizeof(text)) >= 0 && stricmp(text, wanted) == 0;
}

/* A number between two others, or `usual` when there is none. */
static int number_of(int at, int end, const char *name, int least, int most, int usual)
{
    char text[6];
    int n;
    if (value_of(at, end, name, text, sizeof(text)) <= 0) {
        return usual;
    }
    n = isdigit(text[0]) ? atoi(text) : usual;
    return n < least ? least : n > most ? most : n;
}

/* The text between two places without tags, blanks as in a flow. */
static int inner_text(int from, int to, char *text, int size)
{
    int length = 0;
    int blank = 0;
    while (from < to) {
        struct token t;
        token(&t, from, to);
        from = t.next;
        if (t.kind != K_TEXT) {
            continue;
        }
        for (int i = t.at; i < t.next && length < size - 1;) {
            int c = s[i++];
            if (c == '&') {
                int e = entity(s, &i, t.next, 0);
                c = e ? e : c;
            }
            c = known_letter(c);
            if (c == ' ') {
                blank = length > 0;
            } else if (c) {
                if (blank && length < size - 2) {
                    text[length++] = ' ';
                }
                blank = 0;
                text[length++] = c;
            }
        }
        if (length >= size - 1) {
            break;
        }
    }
    text[length] = 0;
    return length;
}

/* What stands for a picture: its text, or its name when nobody has written a text, or `named` and the text is empty. */
static int picture_text(int at, int end, char *to, int size, int named)
{
    char *name = to;
    int length = value_of(at, end, "alt", to + 1, size - 2);
    if (length < 0 || length == 0 && named) {
        char src[200];
        if (value_of(at, end, "src", src, sizeof(src)) <= 0 || strnicmp(src, "data:", 5) == 0) {
            strcpy(src, "picture");
        }
        src[strcspn(src, "?#")] = 0;
        name = strrchr(src, '/');
        strlcpy(to + 1, name && name[1] ? name + 1 : src, size - 2);
    }
    clean_text(to + 1);
    if (strspn(to + 1, " ") == strlen(to + 1)) {
        to[0] = 0;                     /* 2026-12-26: was left as it lay on the stack, and could be the code of a spot */
        return 0;
    }
    to[0] = '[';
    strcat(to, "]");
    return strlen(to);
}

/* --- the room for lines ------------------------------------------------------------------------------------------------ */

struct sink {
    char *text;
    int used;
    int room;
    struct line *lines;
    int count;
    int most;
    int full;
};

static struct page *pg;                /* that is laid out now */
static struct sink whole;
static struct sink side;               /* the cells of one row */
static int stopped;

/* Twice the room, when there is memory. Others need some, too. */
static void *more_room(void *old, int *room, int most, int size)
{
    struct meminfo m;
    void *new;
    int next = *room * 2 < most ? *room * 2 : most;
    if (*room >= most || *room == 0) {           /* 0: there was not even memory for the first */
        return NULL;
    }
    dos_meminfo(&m);
    if (m.largest < next * size + 30000) {
        return NULL;
    }
    new = realloc(old, next * size);
    if (new) {
        *room = next;
    }
    return new;
}

static void put(struct sink *k, int c)
{
    if (k->used >= k->room) {
        char *more = k == &whole ? more_room(k->text, &k->room, MOST_TEXT, 1) : NULL;
        if (more == NULL) {
            k->full = 1;
            return;
        }
        k->text = more;
    }
    k->text[k->used++] = c;
}

static void put_line(struct sink *k, int at)
{
    if (k->count >= k->most) {
        struct line *more = k == &whole ? more_room(k->lines, &k->most, MOST_LINES, sizeof(struct line)) : NULL;
        if (more == NULL) {
            k->full = 1;
            return;
        }
        k->lines = more;
    }
    k->lines[k->count].start = k->used;
    k->lines[k->count++].at = at;
}

/* --- spots --- */

static struct spot *before;            /* those of the last layout, for what the user has typed */
static int before_count;
static int first_state(int kind, int at);

/* Its number, or -1: there are too many. */
static int new_spot(int kind, int at, int form)
{
    struct spot *n;
    if (pg->spot_count >= pg->spot_room) {
        struct spot *more = more_room(pg->spots, &pg->spot_room, MOST_SPOTS, sizeof(struct spot));
        if (more == NULL) {
            if (!has_flag(pg->flags, P_SPOTS)) {
                pg->flags += P_SPOTS;
            }
            return -1;
        }
        pg->spots = more;
    }
    n = &pg->spots[pg->spot_count];
    memset(n, 0, sizeof(struct spot));
    n->kind = kind;
    n->at = at;
    n->line = -1;
    n->form = form;
    if (pg->spot_count < before_count && before[pg->spot_count].at == at) {
        n->on = before[pg->spot_count].on;
        n->typed = before[pg->spot_count].typed;
        before[pg->spot_count].typed = NULL;
    } else {
        n->on = first_state(kind, at);
    }
    return pg->spot_count++;
}

/* --- the flow ---------------------------------------------------------------------------------------------------------- */

struct flow {
    struct sink *out;
    int width;
    int left;                          /* the margin */
    int col;                           /* letters in the open line, or -1: the next word begins a new one */
    int blank;                         /* empty lines before it */
    int gap;                           /* blanks before the next word */
    int in_cell;
    /* the word that is being read */
    char word[3 * WIDEST + 9];
    int used;
    int letters;
    int word_at;
    int first_style;
    int first_spot;
    int word_style;
    int word_spot;
    /* what the open line has at its end */
    int line_style;
    int line_spot;
    /* what the tags want */
    int style;
    int bold;
    int thin;
    int fixed;
    int head;                          /* 0, S_HEAD1 or S_HEAD2 */
    int pre;
    int note;
    int spot;                          /* or -1 */
    int link;                          /* where the tag of a link is that has no letter yet, or -1 */
    int button;                        /* inside a button */
    int form;
    int lists;
    int quotes;
    char ordered[LISTS];
    int number[LISTS];
    char marker[8];                    /* of an item, before its first word */
};

static struct flow flows[2];           /* the page, and a cell. A cell has no cells: its tables flow */

static void set_style(struct flow *f)
{
    f->style = f->note ? S_NOTE : f->head ? f->head : f->fixed || f->pre ? S_FIXED : f->bold ? S_BOLD : f->thin ? S_THIN : S_TEXT;
}

static void set_margin(struct flow *f)
{
    int left = 4 * f->lists + 3 * f->quotes;
    f->left = f->width < NARROW ? 0 : left < f->width / 2 ? left : f->width / 2;
}

static void begin_flow(struct flow *f, struct sink *out, int width)
{
    memset(f, 0, sizeof(struct flow));
    f->out = out;
    f->width = width;
    f->col = -1;
    f->spot = -1;
    f->link = -1;
    f->form = -1;
}

static void open_line(struct flow *f)
{
    struct sink *out = f->out;
    int count = out->count > 0 ? f->blank : 0;
    int pad = f->left;
    int length = f->width < NARROW ? 0 : strlen(f->marker);
    f->blank = 0;
    while (count-- > 0 && !out->full) {
        put_line(out, f->word_at);
    }
    put_line(out, f->word_at);
    f->line_style = S_TEXT;
    f->line_spot = -1;
    f->col = 0;
    if (length) {
        pad = f->left - 1 - length > 0 ? f->left - 1 - length : 0;
    }
    while (f->col < pad) {
        put(out, ' ');
        f->col++;
    }
    if (length) {
        for (int i = 0; i < length; i++) {
            put(out, f->marker[i]);
        }
        put(out, ' ');
        f->col += length + 1;
        f->marker[0] = 0;
    }
}

/* The word goes into the line, or into the next one. */
static void end_word(struct flow *f)
{
    struct sink *out = f->out;
    if (f->letters == 0) {
        return;
    }
    if (f->col >= 0 && f->col + f->gap + f->letters > f->width) {
        f->col = -1;
        f->gap = 0;
    }
    if (f->col < 0) {
        open_line(f);
        if (f->col + f->letters > f->width) {
            open_line(f);              /* a long number of an item has its line for itself */
        }
        if (!f->pre || f->col + f->gap + f->letters > f->width) {
            f->gap = 0;
        }
    }
    if (f->gap > 0 && f->line_spot >= 0 && f->line_spot != f->first_spot) {
        put(out, NO_SPOT);
        f->line_spot = -1;
    }
    f->col += f->gap + f->letters;
    while (f->gap > 0) {
        put(out, ' ');
        f->gap--;
    }
    if (f->first_style != f->line_style) {
        put(out, STYLE_CODE(f->first_style));
    }
    if (f->first_spot != f->line_spot) {
        put(out, f->first_spot < 0 ? NO_SPOT : SPOT_CODE(f->first_spot));
    }
    if (out->used + f->used < out->room) {
        memcpy(out->text + out->used, f->word, f->used);
        out->used += f->used;
    } else {
        for (int i = 0; i < f->used; i++) {
            put(out, f->word[i]);
        }
    }
    f->line_style = f->word_style;
    f->line_spot = f->word_spot;
    f->used = 0;
    f->letters = 0;
}

/* A letter that can be seen, or a blank where no line may end. `at` is its place in the source. */
static void add(struct flow *f, int c, int at)
{
    if (f->link >= 0) {
        f->spot = new_spot(SPOT_LINK, f->link, -1);
        f->link = -1;
    }
    if (f->letters == 0) {
        f->word_at = at;
        f->first_style = f->style;
        f->first_spot = f->spot;
        f->word_style = f->style;
        f->word_spot = f->spot;
    } else {
        if (f->letters >= f->width - f->left) {
            end_word(f);
            f->col = -1;
            add(f, c, at);
            return;
        }
        if (f->style != f->word_style) {
            f->word_style = f->style;
            f->word[f->used++] = STYLE_CODE(f->style);
        }
        if (f->spot != f->word_spot) {
            f->word_spot = f->spot;
            f->word[f->used++] = f->spot < 0 ? NO_SPOT : SPOT_CODE(f->spot);
        }
    }
    f->word[f->used++] = c;
    f->letters++;
}

static void add_text(struct flow *f, const char *text, int at)
{
    while (*text) {
        if (*text == ' ' && !f->button) {
            end_word(f);
            f->gap = f->gap ? f->gap : 1;
        } else {
            add(f, *text, at);
        }
        text++;
    }
}

/* The line ends here, with at least so many empty ones before the next. */
static void end_line(struct flow *f, int blank)
{
    end_word(f);
    f->col = -1;
    f->gap = 0;
    f->blank = f->blank > blank ? f->blank : blank;
}

static void text(struct flow *f, int from, int to, int entities)
{
    while (from < to) {
        int at = from;
        int c = s[from++];
        if (c == '&' && entities) {
            int e = entity(s, &from, to, 0);
            c = e ? e : c;
            if (c == 160) {
                add(f, ' ', at);
                continue;
            }
        } else if (c <= ' ') {
            if (f->pre && c != '\r') {
                end_word(f);
                if (c == '\n') {
                    if (f->col < 0) {
                        f->word_at = at;
                        open_line(f);
                    }
                    f->col = -1;
                    f->gap = 0;
                    if (f->out->full) {
                        return;
                    }
                } else if (c == '\t') {
                    f->gap += 8 - ((f->col < 0 ? 0 : f->col) + f->gap) % 8;
                } else if (c == ' ') {
                    f->gap++;
                }
            } else if (c == ' ' || c == '\n' || c == '\t' || c == '\r' || c == 12) {
                end_word(f);
                f->gap = 1;
                if (f->out->full) {
                    return;
                }
            }
            continue;
        }
        if (c > 126) {
            c = known_letter(c);
            if (c == 0) {
                continue;
            }
        } else if (c < ' ') {
            continue;                  /* &#7; */
        }
        add(f, c, at);
        /* The rest of an ordinary word goes the short way: most of a page is made of such letters. */
        {
            const char *p = s + from;
            const char *stop = s + to;
            char *w = f->word + f->used;
            int room = f->width - f->left - f->letters;
            char *first = w;
            stop = stop - p > room ? p + room : stop;
            while (p < stop && (c = *p) > ' ' && c < 127 && c != '&') {
                *w++ = c;
                p++;
            }
            f->used += w - first;
            f->letters += w - first;
            from += w - first;
        }
    }
}

/* --- fields ------------------------------------------------------------------------------------------------------------ */

static int input_kind(int at, int end)
{
    char type[12];
    if (value_of(at, end, "type", type, sizeof(type)) <= 0) {
        return SPOT_FIELD;
    }
    return stricmp(type, "password") == 0 ? SPOT_SECRET : stricmp(type, "checkbox") == 0 ? SPOT_CHECK : stricmp(type, "radio") == 0 ? SPOT_RADIO
        : stricmp(type, "submit") == 0 || stricmp(type, "image") == 0 ? SPOT_BUTTON : stricmp(type, "reset") == 0 ? SPOT_RESET
        : stricmp(type, "hidden") == 0 ? SPOT_HIDDEN : stricmp(type, "button") == 0 || stricmp(type, "file") == 0 ? -1 : SPOT_FIELD;
}

/* The options of the list at `at`, one after the other: where the tag of number `option` is, or -1. */
static int find_option(int at, int option, struct token *t)
{
    struct token list;
    int number = 0;
    int from;
    token(&list, at, pg->size);
    from = list.from;
    while (number < MOST_OPTIONS) {
        token(t, from, list.to);
        if (t->kind == K_END) {
            return -1;
        }
        from = t->next;
        if (t->kind == K_TAG && t->what == T_OPTION && !t->closing && number++ == option) {
            struct token end = *t;     /* the text goes on until the next option */
            t->from = t->next;
            do {
                t->to = end.next;
                token(&end, end.next, list.to);
            } while (end.kind != K_END && !(end.kind == K_TAG && end.what == T_OPTION));
            return t->at;
        }
    }
    return -1;
}

int choice_option(struct page *p, int spot, int option, char *text, int text_size, char *value, int value_size)
{
    struct token t;
    s = p->source;
    pg = p;
    if (find_option(p->spots[spot].at, option, &t) < 0) {
        return 0;
    }
    if (text) {
        inner_text(t.from, t.to, text, text_size);
    }
    if (value && value_of(t.at, p->size, "value", value, value_size) < 0) {
        inner_text(t.from, t.to, value, value_size);
    }
    return 1;
}

/* How many options there are, how wide the longest is, and which one is chosen at first. */
static void look_at_options(int at, int *width, int *first)
{
    struct token list;
    struct token t;
    char text[FIELD_COLS + 1];
    int number = -1;
    int began = 0;
    *width = 1;
    *first = 0;
    token(&list, at, pg->size);
    t.next = list.from;
    while (number < MOST_OPTIONS) {
        int length;
        token(&t, t.next, list.to);
        if (t.kind == K_END || t.kind == K_TAG && t.what == T_OPTION && !t.closing) {
            if (number >= 0) {
                length = inner_text(began, t.at, text, sizeof(text));
                *width = length > *width ? length : *width;
            }
            if (t.kind == K_END) {
                break;
            }
            number++;
            began = t.next;
            if (number < MOST_OPTIONS && value_of(t.at, t.next, "selected", text, 4) >= 0) {
                *first = number;
            }
        }
    }
}

static int first_state(int kind, int at)
{
    char text[4];
    int width;
    int first = 0;
    if (kind == SPOT_CHECK || kind == SPOT_RADIO) {
        return value_of(at, pg->size, "checked", text, sizeof(text)) >= 0;
    }
    if (kind == SPOT_CHOICE) {
        look_at_options(at, &width, &first);
    }
    return first;
}

/* How wide it will be, for a cell that wants to know */
static int control_width(struct token *t, int end)
{
    char text[FIELD_COLS + 1];
    int width;
    int first;
    int kind;
    if (t->what == T_AREA) {
        return number_of(t->at, end, "cols", 4, FIELD_COLS, 20) + 2;
    }
    if (t->what == T_SELECT) {
        look_at_options(t->at, &width, &first);
        return width + 4;
    }
    kind = input_kind(t->at, end);
    if (kind == SPOT_CHECK || kind == SPOT_RADIO) {
        return 3;
    }
    if (kind == SPOT_BUTTON || kind == SPOT_RESET) {
        width = value_of(t->at, end, "value", text, sizeof(text));
        return 4 + (width > 0 ? width : 6);
    }
    return kind < 0 || kind == SPOT_HIDDEN ? 0 : number_of(t->at, end, "size", 1, FIELD_COLS, 20) + 2;
}

static void control(struct flow *f, struct token *t, int end)
{
    int kind = t->what == T_AREA ? SPOT_FIELD : t->what == T_SELECT ? SPOT_CHOICE : input_kind(t->at, end);
    int old = f->spot;
    int width;
    int spot;
    char label[FIELD_COLS + 1];
    if (kind < 0) {
        return;                        /* a file cannot be sent, and a button without a script does nothing */
    }
    spot = new_spot(kind, t->at, f->form);
    if (spot < 0 || kind == SPOT_HIDDEN) {
        return;
    }
    f->spot = spot;
    f->link = -1;
    if (kind == SPOT_BUTTON || kind == SPOT_RESET) {
        if (value_of(t->at, end, "value", label, sizeof(label)) <= 0) {
            strcpy(label, kind == SPOT_RESET ? "Reset" : "Submit");
        }
        clean_text(label);
        f->button = 1;
        add_text(f, "[ ", t->at);
        add_text(f, label, t->at);
        add_text(f, " ]", t->at);
        f->button = 0;
    } else {
        width = control_width(t, end);
        if (width > f->width - f->left) {
            width = f->width - f->left;
        }
        width = width < 3 ? 3 : width;
        pg->spots[spot].width = width;
        if (f->letters + width > f->width - f->left) {
            end_word(f);
        }
        for (int i = 0; i < width; i++) {
            add(f, ' ', t->at);
        }
    }
    f->spot = old;
}

/* --- pictures ---------------------------------------------------------------------------------------------------------- */

#define CELL_WIDE 6                    /* pixels of a canvas in a letter, as GUI_CELL_WIDTH */
#define CELL_HIGH 14
#define HIGHEST   980                  /* 70 lines */
#define SPY       3                    /* what is not larger than this in one direction is not there to be seen */

/* A size in pixels, or 0: there is none that we can use */
static int size_in(int at, int end, const char *name)
{
    char text[8];
    int length = value_of(at, end, name, text, sizeof(text));
    int n = 0;
    if (length <= 0 || !isdigit(text[0])) {
        return 0;
    }
    for (int i = 0; isdigit(text[i]); i++) {
        n = 10 * n + text[i] - '0';
    }
    return strchr(text, '%') ? 0 : n > 9841 ? 9841 : n;
}

/* How large it will be in `cols` letters: 1, or 0 when nobody knows yet, or -1 when it is not to be shown. */
static int picture_size(int at, int end, int cols, int *wide, int *high)
{
    int w = size_in(at, end, "width");
    int h = size_in(at, end, "height");
    int own_w;
    int own_h;
    if ((w == 0 || h == 0) && pg->size_of && pg->size_of(at, &own_w, &own_h)) {
        if (w == 0 && h == 0) {
            w = own_w;
            h = own_h;
        } else if (h == 0) {
            h = (own_h * w + own_w / 2) / own_w;
        } else {
            w = (own_w * h + own_h / 2) / own_h;
        }
    } else if (w == 0 || h == 0) {
        return w && w <= SPY || h && h <= SPY ? -1 : 0;
    }
    if (w <= SPY || h <= SPY) {
        return -1;
    }
    if (w > cols * CELL_WIDE) {        /* smaller, with the same shape */
        h = (h * cols * CELL_WIDE + w / 2) / w;
        w = cols * CELL_WIDE;
    }
    if (h > HIGHEST) {
        w = (w * HIGHEST + h / 2) / h;
        h = HIGHEST;
    }
    *wide = w < 1 ? 1 : w;
    *high = h < 1 ? 1 : h;
    return 1;
}

/* Letters that a cell needs for it. alt has 100. */
static int picture_width(int at, int end, char *alt)
{
    int wide;
    int high;
    int known = pg->pictures == PICTURES_DOTS ? picture_size(at, end, WIDEST, &wide, &high) : 0;
    return known < 0 ? 0 : known ? (wide + CELL_WIDE - 1) / CELL_WIDE : picture_text(at, end, alt, 100, pg->pictures == PICTURES_DOTS);
}

/* The place for a picture. Its lines have only a blank with the number of the spot: whoever draws them knows the rest from
   the spot. The first line has the text, as far as it fits. */
static void keep_place(struct flow *f, int spot, const char *alt, int at)
{
    struct spot *n = &pg->spots[spot];
    int cols = (n->wide + CELL_WIDE - 1) / CELL_WIDE;
    if (n->rows == 1) {                /* as high as a line: it may stand between words */
        if (f->letters + cols > f->width - f->left) {
            end_word(f);
        }
        for (int i = 0; i < cols; i++) {
            add(f, ' ', at);
        }
        return;
    }
    end_line(f, 0);
    for (int row = 0; row < n->rows && !f->out->full; row++) {
        if (row == 0 && cols > 2) {
            for (int i = 0; i < cols - 1 && alt[i]; i++) {
                add(f, alt[i], at);
            }
        }
        if (f->letters == 0) {
            add(f, ' ', at);
        }
        end_line(f, 0);
    }
}

static void picture(struct flow *f, int at, int end)
{
    char alt[100];
    int dots = pg->pictures == PICTURES_DOTS && !f->button;
    int old = f->spot;
    int link = f->link;
    int inside = link >= 0 ? link + 1 : old >= 0 && pg->spots[old].kind == SPOT_LINK ? pg->spots[old].at + 1 : 0;
    int wide = 0;
    int high = 0;
    int known = dots ? picture_size(at, end, f->width - f->left, &wide, &high) : 0;
    int length = picture_text(at, end, alt, sizeof(alt), dots);
    int spot = -1;
    if (!dots && length == 0) {
        return;
    }
    if (dots || pg->pictures == PICTURES_TEXT && inside == 0 && old < 0 && !f->button) {
        spot = new_spot(SPOT_PICTURE, at, -1);
    }
    if (known < 0 || length == 0 && known == 0) {
        return;                        /* the spot stays without a line: what the user has written is found by the number of the spot */
    }
    if (spot < 0) {                    /* there is no room for one more */
        if (length > 0) {
            add_text(f, alt, at);
        }
        return;
    }
    pg->spots[spot].link = inside;
    f->spot = spot;
    f->link = -1;
    if (known) {
        pg->spots[spot].wide = wide;
        pg->spots[spot].high = high;
        pg->spots[spot].rows = (high + CELL_HIGH - 1) / CELL_HIGH;
        alt[length > 1 ? length - 1 : 0] = 0;                  /* without its brackets: it has a frame */
        keep_place(f, spot, length > 1 ? alt + 1 : "", at);
    } else {
        add_text(f, alt, at);
    }
    f->spot = old;
    f->link = link;
}

/* --- tables ------------------------------------------------------------------------------------------------------------ */

struct table {
    int cols;
    int rows;
    int wide[MOST_COLS];               /* letters without any wrapping */
    int word[MOST_COLS];               /* the longest word */
    int width[MOST_COLS];              /* what the column gets */
    int busy[MOST_COLS];               /* so many rows more a cell from above reaches down */
};
static struct table table;

/* The next column that no cell from above has taken. */
static int free_column(struct table *t, int col)
{
    while (col < MOST_COLS && t->busy[col] > 0) {
        col++;
    }
    return col;
}

static void take_columns(struct table *t, int col, int span, int rows)
{
    for (int i = col; i < col + span && i < MOST_COLS; i++) {
        t->busy[i] = rows;
    }
}

static void next_row(struct table *t)
{
    for (int i = 0; i < MOST_COLS; i++) {
        t->busy[i] -= t->busy[i] > 0;
    }
}

/* How wide the columns become. First come those whose longest word needs more than an equal share, then those that are
   content with less; the others get equal parts of the rest. */
static void share(struct table *t, int width)
{
    int left = t->cols;
    for (int content = 0; content < 2; content++) {
        for (int again = 1; again && left > 0;) {
            again = 0;
            for (int i = 0; i < t->cols && left > 0; i++) {
                int equal = width / left;
                if (t->width[i] == 0 && (content ? t->wide[i] <= equal : t->word[i] > equal)) {
                    t->width[i] = content ? t->wide[i] : t->word[i];
                    width -= t->width[i];
                    left--;
                    again = 1;
                }
            }
        }
    }
    for (int i = 0; i < t->cols; i++) {
        if (t->width[i] == 0) {
            t->width[i] = width / left;
            width -= t->width[i];
            left--;
        }
    }
}

/* Looks at the table whose tag ends at `at`. 1 when it can be shown with columns in this width. */
static int look_at_table(struct table *t, int at, int end, int width)
{
    struct token k;
    int col = -1;                      /* -1: not in a cell */
    int next = 0;
    int span = 1;
    int letters = 0;                   /* in this line of the cell, */
    int word = 0;                      /* in this word, */
    int in_cell = 0;
    int in_row = 0;                    /* and in the row */
    int least = 0;
    char alt[100];
    memset(t, 0, sizeof(struct table));
    for (k.next = at;;) {
        int ends = 0;                  /* the cell */
        int breaks = 0;                /* the line in it */
        token(&k, k.next, end);
        if (k.kind == K_TEXT) {
            for (int i = k.at; col >= 0 && i < k.next;) {
                int c = s[i++];
                if (c <= ' ') {
                    letters += word > 0;
                    word = 0;
                    continue;
                }
                if (c == '&') {
                    entity(s, &i, k.next, 0);
                }
                word++;
                letters++;
                if (++in_cell > CELL_MOST) {
                    return 0;
                }
                if (span == 1 && word > t->word[col]) {
                    t->word[col] = word;
                }
                if (span == 1 && letters > t->wide[col]) {
                    t->wide[col] = letters;
                }
            }
            continue;
        }
        if (k.kind == K_TAG) {
            switch (k.what) {
            case T_TABLE:
                if (!k.closing) {
                    return 0;          /* the outer one only arranges the page */
                }
                ends = 1;
                break;
            case T_CELL:
            case T_HEADCELL:
            case T_TR:
            case T_GROUP:
            case T_CAPTION:
                ends = 1;
                break;
            case T_IMG:
                word = k.closing ? 0 : picture_width(k.at, k.next, alt);
                letters += word;
                break;
            case T_INPUT:
            case T_SELECT:
            case T_AREA:
                word = k.closing ? 0 : control_width(&k, end);
                letters += word;
                break;
            case T_BUTTON:
                letters += 2;
                word += 2;
                break;
            case T_LI:
            case T_DD:
                letters += 4;
            case T_BR:
            case T_P:
            case T_BLOCK:
            case T_HEAD1:
            case T_HEAD2:
            case T_HR:
            case T_PRE:
            case T_QUOTE:
            case T_UL:
            case T_OL:
            case T_DT:
                breaks = 1;
            }
        }
        if (col >= 0 && span == 1) {
            t->word[col] = t->word[col] > word ? t->word[col] : word;
            t->wide[col] = t->wide[col] > letters ? t->wide[col] : letters;
        }
        if (breaks) {
            letters = k.what == T_LI || k.what == T_DD ? 4 : 0;
            word = 0;
        }
        if (ends || k.kind == K_END) {
            in_row += in_cell;
            if (in_row > ROW_MOST) {
                return 0;
            }
            letters = word = in_cell = 0;
            col = -1;
        }
        if (k.kind == K_END || k.what == T_TABLE) {
            break;
        }
        if (k.what == T_TR) {
            if (!k.closing) {
                next_row(t);
                t->rows++;
                in_row = 0;
                next = 0;
            }
        } else if ((k.what == T_CELL || k.what == T_HEADCELL) && !k.closing) {
            col = free_column(t, next);
            span = number_of(k.at, k.next, "colspan", 1, 100, 1);
            if (col + span > MOST_COLS) {
                return 0;
            }
            next = col + span;
            t->cols = t->cols > next ? t->cols : next;
            take_columns(t, col, span, number_of(k.at, k.next, "rowspan", 1, 1000, 1));
            t->rows += t->rows == 0;
        }
    }
    if (t->cols == 0) {
        return 1;
    }
    for (int i = 0; i < t->cols; i++) {
        t->word[i] = t->word[i] < 1 ? 1 : t->word[i] > 30 ? 30 : t->word[i];
        t->wide[i] = t->wide[i] < t->word[i] ? t->word[i] : t->wide[i];
        least += t->word[i];
    }
    width -= 2 * (t->cols - 1);
    if (least > width) {
        return 0;
    }
    share(t, width);
    return 1;
}

static int run(struct flow *f, int at, int end);
static void show_early(struct page *p);

struct cell { int col; int first; int count; };

/* The cells beside each other as lines of the page. */
static void join_cells(struct flow *f, struct cell *cells, int count, int at)
{
    int high = 0;
    struct sink *out = f->out;
    for (int i = 0; i < count; i++) {
        high = cells[i].count > high ? cells[i].count : high;
    }
    for (int row = 0; row < high && !out->full; row++) {
        int col = 0;
        int x = f->left;
        int c = 0;
        f->word_at = at;
        open_line(f);
        col = f->col;
        for (int i = 0; i < count; i++) {
            int n = cells[i].first + row;
            int from;
            int to;
            int style = S_TEXT;
            int spot = 0;
            while (c < cells[i].col) {
                x += table.width[c++] + 2;
            }
            if (row >= cells[i].count) {
                continue;
            }
            from = side.lines[n].start;
            to = n + 1 < side.count ? side.lines[n + 1].start : side.used;
            if (from == to) {
                continue;
            }
            while (col < x) {
                put(out, ' ');
                col++;
            }
            while (from < to) {
                int letter = side.text[from++];
                put(out, letter);
                if (letter >= 0) {
                    col++;
                } else if (letter <= NO_SPOT) {
                    spot = letter != NO_SPOT;
                } else {
                    style = STYLE_OF(letter);
                }
            }
            if (spot) {
                put(out, NO_SPOT);
            }
            if (style != S_TEXT) {
                put(out, STYLE_CODE(S_TEXT));
            }
        }
        f->col = -1;
    }
}

/* From behind the tag of a table to behind its end. */
static int show_table(struct flow *f, int at, int end)
{
    struct token k;
    struct cell cells[MOST_COLS];
    struct flow *inner = &flows[1];
    int count = 0;
    int next = 0;
    int row_at = at;
    end_line(f, table.rows > 1);
    memset(table.busy, 0, sizeof(table.busy));
    side.used = side.count = side.full = 0;
    for (k.next = at;;) {
        int ends;
        token(&k, k.next, end);
        if (k.kind == K_TEXT) {
            text(f, k.at, k.next, 1);  /* it does not belong there, but it should not be lost */
            continue;
        }
        ends = k.kind == K_END || k.what == T_TABLE || k.what == T_TR || k.what == T_GROUP || k.what == T_CAPTION;
        if (ends && count > 0) {
            end_line(f, 0);
            join_cells(f, cells, count, row_at);
            if (side.full && !has_flag(pg->flags, P_CUT)) {
                pg->flags += P_CUT;
            }
            side.used = side.count = side.full = 0;
            count = 0;
        }
        if (k.kind == K_END || k.what == T_TABLE || f->out->full || stopped) {
            break;
        }
        if (k.what == T_TR && !k.closing) {
            next_row(&table);
            next = 0;
            row_at = k.at;
        } else if (k.what == T_CAPTION && !k.closing) {
            end_line(f, 0);
            f->in_cell = 1;
            k.next = run(f, k.next, end);
            f->in_cell = 0;
            end_line(f, 0);
        } else if (k.what == T_FORM) {
            f->form = k.closing ? -1 : k.at;
        } else if ((k.what == T_CELL || k.what == T_HEADCELL) && !k.closing) {
            int col = free_column(&table, next);
            int span = number_of(k.at, k.next, "colspan", 1, 100, 1);
            int width = 2 * (span - 1);
            next = col + span;
            if (next > table.cols || count == MOST_COLS) {
                break;                 /* cannot be: we have counted them */
            }
            take_columns(&table, col, span, number_of(k.at, k.next, "rowspan", 1, 1000, 1));
            for (int i = col; i < next; i++) {
                width += table.width[i];
            }
            begin_flow(inner, &side, width);
            inner->form = f->form;
            inner->in_cell = 1;
            inner->bold = k.what == T_HEADCELL;
            set_style(inner);
            cells[count].col = col;
            cells[count].first = side.count;
            k.next = run(inner, k.next, end);
            end_line(inner, 0);
            cells[count].count = side.count - cells[count].first;
            count++;
            f->form = inner->form;
        }
    }
    end_line(f, table.rows > 1);
    return k.next;
}

/* --- the page ---------------------------------------------------------------------------------------------------------- */

static void onward(struct flow *f, int at, int end)
{
    char content[200];
    char *url;
    for (int i = 0; i < pg->spot_count; i++) {
        if (pg->spots[i].kind == SPOT_ONWARD) {
            return;
        }
    }
    if (!value_is(at, end, "http-equiv", "refresh") || value_of(at, end, "content", content, sizeof(content)) <= 0) {
        return;
    }
    url = stristr(content, "url");
    if (url == NULL || url[3 + strspn(url + 3, " ")] != '=') {
        return;
    }
    url = strchr(url, '=') + 1;
    url += strspn(url, " '\"");
    url[strcspn(url, "'\"")] = 0;
    clean_text(url);
    end_line(f, 1);
    f->note++;
    set_style(f);
    f->spot = new_spot(SPOT_ONWARD, at, -1);
    add_text(f, "This page wants to lead on to ", at);
    add_text(f, url, at);
    f->note--;
    set_style(f);
    f->spot = -1;
    end_line(f, 1);
}

static void frame(struct flow *f, int at, int end)
{
    char name[61];
    int old = f->spot;
    if (value_of(at, end, "src", name, sizeof(name)) <= 0) {
        return;
    }
    if (value_of(at, end, "title", name, sizeof(name)) <= 0 && value_of(at, end, "name", name, sizeof(name)) <= 0) {
        value_of(at, end, "src", name, sizeof(name));
    }
    clean_text(name);
    end_line(f, 0);
    f->spot = new_spot(SPOT_FRAME, at, -1);
    add_text(f, "[Frame: ", at);
    add_text(f, name, at);
    add_text(f, "]", at);
    f->spot = old;
    end_line(f, 0);
}

static void rule(struct flow *f, int at)
{
    end_line(f, 0);
    f->word_at = at;
    open_line(f);
    while (f->col < f->width) {
        put(f->out, '\u{2500}');
        f->col++;
    }
    f->col = -1;
}

static void count_down(int *counter)
{
    *counter -= *counter > 0;
}

static void list(struct flow *f, struct token *t)
{
    end_line(f, f->lists == 0);
    f->marker[0] = 0;
    if (t->closing) {
        count_down(&f->lists);
        f->blank = f->lists == 0;
    } else {
        if (f->lists < LISTS) {
            f->ordered[f->lists] = t->what == T_OL;
            f->number[f->lists] = number_of(t->at, t->next, "start", 0, 9999, 1);
        }
        f->lists++;
    }
    set_margin(f);
}

static void item(struct flow *f, struct token *t)
{
    int level = f->lists < LISTS ? f->lists - 1 : LISTS - 1;
    end_line(f, 0);
    if (t->closing) {
        return;
    }
    if (level >= 0 && f->ordered[level]) {
        sprintf(f->marker, "%d.", f->number[level] % 100000);
        f->number[level]++;
    } else {
        strcpy(f->marker, "\u{2022}");
    }
}

/* One tag. Returns where to go on. */
static int do_tag(struct flow *f, struct token *t, int end)
{
    int open = !t->closing;
    char name[FIELD_MOST];
    switch (t->what) {
    case T_A:
        f->link = -1;
        if (!f->button) {
            f->spot = -1;
        }
        if (open && !f->button && value_of(t->at, t->next, "href", name, 4) >= 0) {
            f->link = t->at;
        }
        return t->next;
    case T_B:
        f->bold = open ? f->bold + 1 : f->bold - (f->bold > 0);
        break;
    case T_I:
        f->thin = open ? f->thin + 1 : f->thin - (f->thin > 0);
        break;
    case T_CODE:
        f->fixed = open ? f->fixed + 1 : f->fixed - (f->fixed > 0);
        break;
    case T_PRE:
        end_line(f, 1);
        f->pre = open;
        if (open && t->next < end && s[t->next] == '\r') {
            t->next++;
        }
        if (open && t->next < end && s[t->next] == '\n') {
            t->next++;
        }
        break;
    case T_BR:
        end_word(f);
        if (f->col < 0 && f->blank < 2 && f->out->count > 0) {
            f->blank++;
        }
        end_line(f, 0);
        return t->next;
    case T_HR:
        rule(f, t->at);
        return t->next;
    case T_P:
        end_line(f, 1);
        return t->next;
    case T_BLOCK:
    case T_DT:
    case T_TR:
        end_line(f, 0);
        return t->next;
    case T_DD:
        end_line(f, 0);
        if (open) {
            strcpy(f->marker, "   ");
        }
        return t->next;
    case T_HEAD1:
    case T_HEAD2:
        end_line(f, 1);
        f->head = !open ? 0 : t->what == T_HEAD1 ? S_HEAD1 : S_HEAD2;
        break;
    case T_UL:
    case T_OL:
        list(f, t);
        return t->next;
    case T_LI:
        item(f, t);
        return t->next;
    case T_QUOTE:
        end_line(f, 1);
        f->quotes = open ? f->quotes + 1 : f->quotes - (f->quotes > 0);
        set_margin(f);
        return t->next;
    case T_IMG:
        if (open) {
            picture(f, t->at, t->next);
        }
        return t->next;
    case T_CELL:
    case T_HEADCELL:
        end_word(f);                   /* a table that only flows */
        f->gap = 1;
        return t->next;
    case T_TABLE:
        if (open && !f->in_cell && side.text && look_at_table(&table, t->next, end, f->width - f->left)) {
            return show_table(f, t->next, end);
        }
        end_line(f, 0);
        return t->next;
    case T_FORM:
        end_line(f, 0);
        f->form = open ? t->at : -1;
        return t->next;
    case T_INPUT:
    case T_SELECT:
    case T_AREA:
        if (open) {
            control(f, t, t->next);
        }
        return t->next;
    case T_BUTTON:
        if (f->button) {
            add_text(f, " ]", t->at);
            f->button = 0;
            f->spot = -1;
        }
        if (open) {
            end_word(f);
            f->link = -1;
            f->spot = value_is(t->at, t->next, "type", "button") ? -1
                : new_spot(value_is(t->at, t->next, "type", "reset") ? SPOT_RESET : SPOT_BUTTON, t->at, f->form);
            f->button = 1;
            add_text(f, "[ ", t->at);
        }
        return t->next;
    case T_META:
        if (open && f->out == &whole) {
            onward(f, t->at, t->next);
        }
        return t->next;
    case T_BASE:
        if (pg->base < 0 && value_of(t->at, t->next, "href", name, 4) >= 0) {
            pg->base = t->at;
        }
        return t->next;
    case T_FRAME:
        if (open) {
            frame(f, t->at, t->next);
        }
        return t->next;
    case T_TITLE:
        if (open && pg->title[0] == 0) {
            inner_text(t->from, t->to, pg->title, TITLE_MOST);
        }
        return t->next;
    default:
        return t->next;
    }
    set_style(f);
    return t->next;
}

/* Lays out a part of the source. A cell ends where the next one begins, or its row, or its table: returns where that is. */
static int run(struct flow *f, int at, int end)
{
    static int seen;
    struct token t;
    while (!f->out->full && !stopped) {
        if (pg->early && whole.count > pg->early && f->out == &whole) {
            show_early(pg);
        }
        token(&t, at, end);
        if (t.kind == K_END) {
            break;
        }
        if (++seen >= SEE) {
            seen = 0;
            stopped = ui_stop();
        }
        if (t.kind == K_TEXT) {
            text(f, t.at, t.next, 1);
        } else {
            if (f->in_cell && (t.what == T_CELL || t.what == T_HEADCELL || t.what == T_TR || t.what == T_GROUP || t.what == T_CAPTION
                || t.what == T_TABLE && t.closing)) {
                return t.at;
            }
            t.next = do_tag(f, &t, end);
        }
        at = t.next;
    }
    if (f->in_cell && f->out->full) {              /* go on behind the cell */
        while (at < end) {
            token(&t, at, end);
            if (t.kind == K_TAG && (t.what == T_CELL || t.what == T_HEADCELL || t.what == T_TR || t.what == T_GROUP || t.what == T_TABLE)) {
                return t.at;
            }
            at = t.next;
        }
    }
    return at;
}

/* --- all of it --- */

int has_flag(int flags, int flag)
{
    return flags / flag % 3 == 1;
}

static void add_note(struct flow *f, const char *note)
{
    end_line(f, 1);
    f->note = 1;
    set_style(f);
    add_text(f, note, pg->size);
    end_line(f, 0);
}

static void add_notes(struct flow *f)
{
    f->spot = -1;
    f->link = -1;
    f->lists = 0;
    f->quotes = 0;
    f->pre = 0;
    f->button = 0;
    f->marker[0] = 0;
    set_margin(f);
    if (has_flag(pg->flags, P_CUT)) {
        add_note(f, "[The page goes on, but it is too long for this computer.]");
    }
    if (has_flag(pg->flags, P_STOPPED)) {
        add_note(f, "[You have stopped it here: the rest is missing.]");
    }
    if (has_flag(pg->flags, P_BROKEN)) {
        add_note(f, "[The connection has broken off: the rest is missing.]");
    }
    if (has_flag(pg->flags, P_SPOTS)) {
        add_note(f, "[The page has more links than this computer can keep.]");
    }
}

/* Where the spots are in the end, from this line on */
int page_spot(const struct page *p, int code)
{
    return IS_SPOT(code) && SPOT_OF(code) < p->spot_count ? SPOT_OF(code) : -1;
}

static void find_spots(struct page *p, int line)
{
    for (int i = line; i < p->count; i++) {
        const char *t = p->text + p->lines[i].start;
        const char *end = p->text + page_end(p, i);
        const char *from = t;
        int codes = 0;
        while (t < end) {
            int c = *t++;
            if (c < 0) {
                codes++;
                int spot = page_spot(p, c);
                if (spot >= 0 && p->spots[spot].line < 0) {
                    p->spots[spot].line = i;
                    p->spots[spot].col = t - from - codes;
                }
            }
        }
    }
}

/* What is there so far can be looked at while the rest is laid out. */
static void show_early(struct page *p)
{
    p->text = whole.text;
    p->used = whole.used;
    p->lines = whole.lines;
    p->count = whole.count - 1;        /* the last line may still grow */
    p->used = whole.lines[p->count].start;
    find_spots(p, 0);
    ui_early();
    p->early = 0;
}

static int cached = -1;                /* the field whose value is in `cache` */
static char cache[FIELD_MOST + 1];

void page_layout(struct page *p, int width)
{
    struct flow *f = &flows[0];
    int full;
    pg = p;
    s = p->source;
    width = width > WIDEST ? WIDEST : width < 10 ? 10 : width;
    if (code_of['a'] == 0) {
        fill_boxes();
    }
    cached = -1;
    stopped = 0;
    before = p->spots;
    before_count = p->spot_count;
    p->spots = malloc(81 * sizeof(struct spot));
    p->spot_room = p->spots ? 81 : 0;
    p->spot_count = 0;
    p->base = -1;
    p->title[0] = 0;
    p->flags -= has_flag(p->flags, P_SPOTS) * P_SPOTS;
    free(p->text);
    free(p->lines);
    p->text = NULL;                    /* nobody finds the old lines while the new ones are made */
    p->lines = NULL;
    p->count = p->used = 0;
    memset(&whole, 0, sizeof(whole));
    whole.room = 6561;
    whole.text = malloc(whole.room);
    whole.most = 243;
    whole.lines = malloc(whole.most * sizeof(struct line));
    side.text = p->plain ? NULL : malloc(SIDE_TEXT);
    side.lines = side.text ? malloc(SIDE_LINES * sizeof(struct line)) : NULL;
    side.room = SIDE_TEXT;
    side.most = SIDE_LINES;
    if (side.lines == NULL) {
        free(side.text);
        side.text = NULL;              /* tables flow then */
    }
    if (whole.text == NULL || whole.lines == NULL || p->spots == NULL) {
        free(whole.text);
        free(whole.lines);
        whole.text = NULL;
        whole.lines = NULL;
        whole.room = whole.most = 0;
        whole.full = 1;
    }
    begin_flow(f, &whole, width);
    if (p->plain) {
        f->pre = 1;
        set_style(f);
        text(f, 0, p->size, 0);
    } else {
        run(f, 0, p->size);
    }
    end_line(f, 0);
    if (stopped && !has_flag(p->flags, P_STOPPED)) {
        p->flags += P_STOPPED;
    }
    full = whole.full;
    if (full && !has_flag(p->flags, P_CUT)) {
        p->flags += P_CUT;
    }
    if (full && whole.lines) {         /* the last lines make room for the notes */
        whole.full = 0;
        if (whole.count > 20) {
            whole.count -= 20;
            whole.used = whole.lines[whole.count].start;
        }
    }
    add_notes(f);
    free(side.text);
    free(side.lines);
    side.text = NULL;
    side.lines = NULL;
    for (int i = 0; i < before_count; i++) {
        free(before[i].typed);
    }
    free(before);
    before = NULL;
    before_count = 0;
    p->text = whole.text;
    p->used = whole.used;
    p->room = whole.room;
    p->lines = whole.lines;
    p->count = whole.count;
    p->most = whole.most;
    for (int i = 0; i < p->spot_count; i++) {      /* show_early() may have seen them in lines that were cut off since */
        p->spots[i].line = -1;
    }
    find_spots(p, 0);
}

void page_free(struct page *p)
{
    for (int i = 0; i < p->spot_count; i++) {
        free(p->spots[i].typed);
    }
    free(p->spots);
    free(p->text);
    free(p->lines);
    p->spots = NULL;
    p->text = NULL;
    p->lines = NULL;
    p->spot_count = p->spot_room = p->count = p->most = p->used = p->room = 0;
    cached = -1;
}

int page_end(struct page *p, int line)
{
    return line + 1 < p->count ? p->lines[line + 1].start : p->used;
}

int page_line_at(struct page *p, int at)
{
    int low = 0;
    int high = p->count - 1;
    while (low < high) {
        int middle = (low + high + 1) / 2;
        if (p->lines[middle].at <= at) {
            low = middle;
        } else {
            high = middle - 1;
        }
    }
    return low;
}

int page_part(struct page *p, const char *part)
{
    struct token t;
    char name[PART_MOST];
    s = p->source;
    if (p->plain || *part == 0) {
        return -1;
    }
    for (t.next = 0;;) {
        token(&t, t.next, p->size);
        if (t.kind == K_END) {
            return -1;
        }
        if (t.kind == K_TAG && !t.closing && t.next - t.at > 6
            && (value_of(t.at, t.next, "id", name, PART_MOST) > 0 && strcmp(name, part) == 0
                || t.what == T_A && value_of(t.at, t.next, "name", name, PART_MOST) > 0 && strcmp(name, part) == 0)) {
            break;
        }
    }
    /* The line with the next text shows it. */
    for (;;) {
        token(&t, t.next, p->size);
        if (t.kind == K_END) {
            return p->count - 1;
        }
        if (t.kind == K_TEXT) {
            int at = t.at;
            while (at < t.next && s[at] <= ' ') {
                at++;
            }
            if (at < t.next) {
                return page_line_at(p, at);
            }
        }
    }
}

/* The letters of a line, small. Where a field is there are blanks. */
static int plain_line(struct page *p, int line, char *to)
{
    int length = 0;
    for (int k = p->lines[line].start; k < page_end(p, line) && length < WIDEST; k++) {
        if (p->text[k] >= 0) {
            to[length++] = tolower(p->text[k]);
        }
    }
    to[length] = 0;
    return length;
}

int page_find(struct page *p, const char *what, int line, int step, int *col)
{
    char small[81];
    char letters[WIDEST + 1];
    int length;
    int from = *col;
    strlcpy(small, what, sizeof(small));
    strlwr(small);
    length = strlen(small);
    if (length == 0 || p->count == 0) {
        return -1;
    }
    line = line < 0 ? 0 : line >= p->count ? p->count - 1 : line;
    for (int i = 0; i <= p->count; i++) {
        int count = plain_line(p, line, letters);
        int found = -1;
        if (step > 0) {
            char *at = from + 1 <= count ? strstr(letters + from + 1, small) : NULL;
            found = at ? at - letters : -1;
        } else {
            for (int k = from < 0 || from > count ? count : from - 1; k >= 0 && found < 0; k--) {
                found = strncmp(letters + k, small, length) == 0 ? k : -1;
            }
        }
        if (found >= 0) {
            *col = found;
            return line;
        }
        from = -1;
        line += step;
        line = line < 0 ? p->count - 1 : line >= p->count ? 0 : line;
    }
    return -1;
}

/* --- what is in the fields ---------------------------------------------------------------------------------------------- */

int spot_value(struct page *p, int spot, char *to, int size)
{
    struct spot *n = &p->spots[spot];
    struct token t;

    *to = 0;
    s = p->source;
    pg = p;
    if (n->typed) {
        strlcpy(to, n->typed, size);
        return strlen(to);
    }
    if (n->kind == SPOT_CHOICE) {
        return choice_option(p, spot, n->on, NULL, 0, to, size) ? strlen(to) : -1;
    }
    token(&t, n->at, p->size);
    if (t.what == T_AREA) {
        int from = t.from;
        int length = 0;
        from += from < t.to && s[from] == '\r';
        from += from < t.to && s[from] == '\n';
        while (from < t.to && length < size - 1) {
            int c = s[from++];
            if (c == '&') {
                int e = entity(s, &from, t.to, 0);
                c = e ? e : c;
            }
            if (c > 0 && c != '\r') {
                to[length++] = c;
            }
        }
        to[length] = 0;
        return length;
    }
    if (value_of(n->at, p->size, "value", to, size) < 0) {
        strlcpy(to, n->kind == SPOT_CHECK || n->kind == SPOT_RADIO ? "on" : "", size);
    }
    return strlen(to);
}

int spot_long(struct page *p, int spot)
{
    int at = p->spots[spot].at;
    return at + 9 < p->size && strnicmp(p->source + at, "<textarea", 9) == 0;
}

int spot_letter(struct page *p, int spot, int place, int from)
{
    struct spot *n = &p->spots[spot];
    int c;
    if (n->kind == SPOT_CHECK || n->kind == SPOT_RADIO) {
        return n->kind == SPOT_CHECK ? place == 0 ? '[' : place == 2 ? ']' : n->on ? 'x' : ' '
            : place == 0 ? '(' : place == 2 ? ')' : n->on ? '\u{2022}' : ' ';
    }
    if (place == 0 || place >= n->width - 1) {
        return place ? ']' : '[';
    }
    if (cached != spot) {
        if (n->kind == SPOT_CHOICE) {
            if (!choice_option(p, spot, n->on, cache, sizeof(cache), NULL, 0)) {
                cache[0] = 0;
            }
        } else {
            spot_value(p, spot, cache, FIELD_MOST);
        }
        cached = spot;
    }
    if (n->kind == SPOT_CHOICE && place >= n->width - 3) {
        return place == n->width - 2 ? '\u{25BC}' : ' ';
    }
    place += from - 1;
    if (place >= FIELD_MOST || memchr(cache, 0, place + 1)) {
        return ' ';
    }
    c = cache[place] == '\n' ? '\u{21B5}' : known_letter(cache[place]);
    return n->kind == SPOT_SECRET ? '\u{2022}' : c ? c : '?';
}

int spot_set(struct page *p, int spot, const char *text)
{
    struct spot *n = &p->spots[spot];
    if (n->typed == NULL) {
        n->typed = malloc(FIELD_MOST + 1);
        if (n->typed == NULL) {
            return 0;
        }
    }
    strlcpy(n->typed, text, FIELD_MOST);
    cached = -1;
    return 1;
}

void spot_choose(struct page *p, int spot, int on)
{
    struct spot *n = &p->spots[spot];
    char name[81];
    char other[81];
    cached = -1;
    if (n->kind == SPOT_RADIO && on) {             /* the others of its group are off */
        tag_value(p, n->at, "name", name, sizeof(name));
        for (int i = 0; i < p->spot_count; i++) {
            struct spot *m = &p->spots[i];
            if (m->kind == SPOT_RADIO && m->on && m->form == n->form) {
                tag_value(p, m->at, "name", other, sizeof(other));
                m->on = strcmp(name, other) != 0;
            }
        }
    }
    n->on = on;
}

void page_reset(struct page *p, int form)
{
    s = p->source;
    pg = p;
    cached = -1;
    for (int i = 0; i < p->spot_count; i++) {
        struct spot *n = &p->spots[i];
        if (n->kind >= SPOT_FIELD && n->form == form) {
            free(n->typed);
            n->typed = NULL;
            n->on = first_state(n->kind, n->at);
        }
    }
}
