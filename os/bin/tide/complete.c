/* complete.c - the list at the cursor: what could stand here, each with its form and a line about it. And the hint in the last
   row: the arguments of the call that is being written. */
#include "tide.h"

#define MOST 243
#define ROWS 8

struct offer {
    char *form;                        /* of a word of the language, or NULL: then `symbol` */
    char *meaning;
    int  name;
    int  symbol;
};
static struct offer offers[MOST];
static int offer_count;
static char typed[62];                 /* the letters in front of the cursor */
static int typed_count;
static int chosen;                     /* or -1 */
static int top;

/* --- lines of the program --- */

void copy_line(struct doc *d, int line, char *to)
{
    int start = text_line_start(d->text, line);
    int count = text_end(d->text, start) - start;
    if (count > TEXT_SIZE - 1) {
        count = TEXT_SIZE - 1;
    }
    to[text_copy(d->text, start, to, count)] = 0;
}

/* Is this place inside of a text or a remark? In the braces of a text the program goes on: `from` is where. */
static int in_text(const char *s, int end, int *from)
{
    int i = *from;
    while (i < end) {
        if (s[i] == '#') {
            return 1;
        }
        if (s[i] == '"') {
            int close = skip_text(s, i + 1);
            if (close >= 0 && close <= end) {
                i = close;
                continue;
            }
            for (i++; i < end; i++) {                      /* the cursor is in this one */
                if (s[i] == '\\') {
                    i++;
                } else if (s[i] == '{' && s[i + 1] == '{') {
                    i++;
                } else if (s[i] == '{') {
                    char *behind = strchr(s + i, '}');
                    if (behind == NULL || behind - s >= end) {
                        *from = i + 1;
                        return in_text(s, end, from);
                    }
                    i = behind - s;
                }
            }
            return 1;
        }
        i++;
    }
    return 0;
}

/* --- what may stand here --- */

/* Does the name begin like this? Capitals do not matter. */
static int begins(const char *name)
{
    return strnicmp(name, typed, typed_count) == 0;
}

static void offer(int name, char *form, char *meaning, int symbol)
{
    if (offer_count < MOST && begins(name_text(name))) {
        struct offer *o;
        for (int i = 0; i < offer_count; i++) {
            if (offers[i].name == name) {
                return;                /* what came first counts: names of the program hide those of the language */
            }
        }
        o = &offers[offer_count++];
        o->name = name;
        o->form = form;
        o->meaning = meaning;
        o->symbol = symbol;
    }
}

static void offer_members(int b, int deep)
{
    int parents[4];
    int count;
    for (int i = 0; i < symbol_count; i++) {
        const char *name = name_text(symbols[i].name);
        if (symbols[i].block == b && symbols[i].kind != S_PARAM && !(name[strlen(name) - 1] == '_')) {
            offer(symbols[i].name, NULL, NULL, i);
        }
    }
    if (deep < 4) {
        count = parents_of(b, parents, 4);
        for (int i = 0; i < count; i++) {
            offer_members(parents[i], deep + 1);
        }
    }
}

/* What the language has for things of this kind: the lines l.add(x), x.length and sum(l) of the help for a list. */
static void offer_words(const char *of)
{
    int number = name_find(of, strlen(of));
    int any = of[1] == 0 && of[0] != 'w' && of[0] != 'p' ? name_find("x", 1) : -2;
    for (int i = 0; i < word_count; i++) {
        struct word *w = &words[i];
        char *bracket = strchr(w->form, '(');
        if (w->of >= 0 && (w->of == number || w->of == any)
            || w->of < 0 && of[1] == 0 && w->event == 0 && bracket && bracket[1] == of[0] && bracket[2] == ')') {
            offer(w->name, w->form, w->meaning, -1);
        }
    }
}

/* Everything behind a point. 0 when the type is not known. */
static int offer_type(const char *type)
{
    int b;
    if (type[0] == 0) {
        return 0;
    }
    if (strncmp(type, "list", 4) == 0 && type[4] <= ' ') {
        offer_words("l");
    } else if (strncmp(type, "map", 3) == 0 && type[3] <= ' ') {
        offer_words("m");
    } else if (strncmp(type, "set of ", 7) == 0) {
        offer_words("s");
    } else if (strncmp(type, "pointer to ", 11) == 0) {
        offer_words("p");
    } else if (strcmp(type, "text") == 0) {
        offer_words("t");
    } else if (strcmp(type, "watch") == 0) {
        offer_words("w");
    } else if ((b = class_named(type)) >= 0) {
        offer_members(b, 0);
    } else {
        offer_words(type);
    }
    return 1;
}

static void offer_types(void)
{
    static const char *const own[] = { "int", "text", "truth", "real", "decimal", "trit", "tryte", "big", "list", "map", "set", "pointer" };
    for (int i = 0; i < symbol_count; i++) {
        if (symbols[i].kind == S_CLASS) {
            offer(symbols[i].name, NULL, NULL, i);
        }
    }
    for (int i = 0; i < sizeof(own) / sizeof(own[0]); i++) {
        struct word *w = word_for(name_find(own[i], strlen(own[i])));
        if (w) {
            offer(w->name, w->form, w->meaning, -1);
        }
    }
}

static void offer_names(int line)
{
    int block = block_at(line);
    /* Backwards: of two with the same name the inner one stands further down. */
    for (int i = symbol_count - 1; i >= 0; i--) {
        if (visible(&symbols[i], line, block) && symbols[i].line != line) {
            offer(symbols[i].name, NULL, NULL, i);
        }
    }
    for (int i = 0; i < word_count; i++) {
        if (words[i].of < 0 && words[i].event != 1 && words[i].name >= 0 && begins(name_text(words[i].name))) {
            struct word *w = word_for(words[i].name);
            offer(w->name, w->form, w->meaning, -1);
        }
    }
    for (int i = 0; i < word_count; i++) {                 /* clock, file ... stand in front of a point */
        const char *name = words[i].of >= 0 ? name_text(words[i].of) : "";
        if (name[0] && name[1] && strcmp(name, "event") && strcmp(name, "error") && strcmp(name, "input") && strcmp(name, "control")) {
            offer(words[i].of, words[i].form, words[i].meaning, -1);
        }
    }
}

static int by_name(const void *a, const void *b)
{
    return stricmp(name_text(((struct offer *)a)->name), name_text(((struct offer *)b)->name));
}

static int before(const char *s, int i, const char *word)
{
    return i >= 0 && pieces[i].kind == 'a' && strlen(word) == pieces[i].length && memcmp(s + pieces[i].at, word, pieces[i].length) == 0;
}

/* Back over names, points and brackets that touch each other: where the value begins whose last piece is number i. Or -1. */
static int value_begins(int i)
{
    while (i >= 0) {
        int c = pieces[i].kind;
        int depth = 0;
        if (c == '?') {
            i--;
            continue;
        }
        if (c == ')' || c == ']' || c == '}') {
            for (; i >= 0; i--) {
                c = pieces[i].kind;
                depth += (c == ')' || c == ']' || c == '}') - (c == '(' || c == '[' || c == '{');
                if (depth == 0) {
                    break;
                }
            }
            if (i > 0 && c != '{' && pieces[i - 1].at + pieces[i - 1].length == pieces[i].at && strchr("a)]\"", pieces[i - 1].kind)) {
                i--;
                continue;
            }
        } else if (c != 'a' && c != '0' && c != '"') {
            return -1;
        }
        if (i > 1 && pieces[i - 1].kind == '.') {
            i -= 2;
            continue;
        }
        return i;
    }
    return -1;
}

/* Fills the list for the place of the cursor. 0 when nothing can be said, as in a text or behind a point of an unknown type;
   `asked` means that somebody pressed the key: then more is offered. */
static int collect(int asked)
{
    char s[TEXT_SIZE];
    char type[TYPE_SIZE];
    int end = view->cursor - view->start;
    int from = 0;
    int last;
    offer_count = 0;
    if (end >= TEXT_SIZE - 1) {
        return 0;
    }
    copy_line(view->doc, view->line, s);
    if (in_text(s, end, &from)) {
        return 0;
    }
    typed_count = 0;
    while (typed_count < end - from && syntax_word(s[end - typed_count - 1])) {
        typed_count++;
    }
    if (typed_count > 60 || isdigit(s[end - typed_count])) {
        return 0;
    }
    memcpy(typed, s + end - typed_count, typed_count);
    typed[typed_count] = 0;
    s[end - typed_count] = 0;
    cut(s + from);
    last = piece_count - 1;
    if (last >= 0 && pieces[last].kind == '.') {
        int i = value_begins(last - 1);
        if (i < 0) {
            return 0;
        }
        i = from + pieces[i].at;
        s[from + pieces[last].at] = 0;
        type_before(view->doc, view->line, s, i, type);
        if (!offer_type(type)) {
            if (!asked) {
                return 0;
            }
            offer_words("t");
            offer_words("l");
            offer_words("m");
        }
    } else if (before(s + from, last, "on") && last == 0 || last == 1 && before(s + from, 0, "on") && before(s + from, 1, "ref")) {
        for (int i = 0; i < word_count; i++) {
            if (words[i].event == 1) {
                offer(words[i].name, words[i].form, words[i].meaning, -1);
            }
        }
        for (int i = 0; i < symbol_count; i++) {
            if (symbols[i].kind == S_CONTROL && visible(&symbols[i], view->line, block_at(view->line))) {
                offer(symbols[i].name, NULL, NULL, i);
            }
        }
    } else if (before(s + from, last, "end") && last == 0) {
        for (int b = block_at(view->line); b >= 0; b = blocks[b].parent) {
            struct word *w = word_for(blocks[b].kind);
            if (w) {
                offer(w->name, w->form, w->meaning, -1);
                break;
            }
        }
    } else if (last >= 0 && (pieces[last].kind == ':' && strchr(s + from, '{') == NULL || pieces[last].kind == '>' && pieces[last].length == 2
               && s[from + pieces[last].at] == '-' || before(s + from, last, "of") || before(s + from, last, "as"))) {
        offer_types();
    } else {
        offer_names(view->line);
    }
    qsort(offers, offer_count, sizeof(struct offer), by_name);
    return offer_count > 0;
}

/* --- what is shown of an offer --- */

static const char *const kind_names[] = {
    "a fixed value", "a variable", "a live value", "an argument", "a name of this block", "a name of this reaction", "a watch",
    "a field", "a worked out field", "a function of the class", "a control", "a function", "a type", "a case", "a table"
};

/* The name with its arguments and its type, as the program has it. */
void symbol_form(struct doc *d, struct symbol *s, char *to, int size)
{
    char text[TEXT_SIZE];
    int depth = 0;
    int i = s->column;
    int count = 0;
    copy_line(d, s->line, text);
    if (i >= strlen(text)) {
        text[0] = 0;
        i = 0;
    }
    while (text[i] && text[i] != '#' && count < size - 1) {
        int c = text[i];
        if (depth == 0 && (c == '=' || c == ',' || c == ')' || c == ' ' && s->kind >= S_CLASS
            || c == ' ' && text[i + 1] != '-' && (count == 0 || to[count - 1] != ':' && to[count - 1] != '>') && !strchr(to, ':') && !strchr(to, '>'))) {
            break;
        }
        depth += (c == '(' || c == '[') - (c == ')' || c == ']');
        to[count++] = c;
        to[count] = 0;
        i++;
    }
    while (count && to[count - 1] == ' ') {
        count--;
    }
    to[count] = 0;
}

static void offer_text(struct offer *o, char *form, int size, char *meaning, int room)
{
    if (o->form) {
        strlcpy(form, o->form, size);
        strlcpy(meaning, o->meaning, room);
    } else {
        symbol_form(view->doc, &symbols[o->symbol], form, size);
        snprintf(meaning, room, "%s, line %d", kind_names[symbols[o->symbol].kind], symbols[o->symbol].line + 1);
    }
}

/* --- the box --- */

static int box_col;
static int box_row;
static int box_width;
static int form_width;
static int shown;

static void paint_offers(void)
{
    char form[40];
    char meaning[82];
    for (int r = 0; r < shown; r++) {
        int on = top + r == chosen;
        int a = attr[on ? C_MENU_ON : C_MENU];
        con_fill(box_col + 1, box_row + 1 + r, box_width - 2, 1, ' ', a);
        offer_text(&offers[top + r], form, form_width + 1, meaning, box_width - form_width - 4);
        con_text(box_col + 2, box_row + 1 + r, form, attr[on ? C_MENU_ON_KEY : C_MENU_KEY]);
        con_text(box_col + 3 + form_width, box_row + 1 + r, meaning, a);
    }
}

static void open_offers(void)
{
    char form[40];
    char meaning[82];
    int col = 1 + view->column - view->left - typed_count;
    int row = view->row + 1 + view->line - view->top;
    int widest = 0;
    int longest = 0;
    shown = offer_count < ROWS ? offer_count : ROWS;
    for (int i = 0; i < offer_count && i < 40; i++) {
        offer_text(&offers[i], form, sizeof(form), meaning, sizeof(meaning));
        widest = strlen(form) > widest ? strlen(form) : widest;
        longest = strlen(meaning) > longest ? strlen(meaning) : longest;
    }
    form_width = widest > 34 ? 34 : widest;
    box_width = form_width + longest + 5;
    if (box_width > con.cols - 2) {
        box_width = con.cols - 2;
        if (form_width > box_width / 2) {
            form_width = box_width / 2;
        }
    }
    box_col = col - 2 < 0 ? 0 : col - 2 > con.cols - box_width - 2 ? con.cols - box_width - 2 : col - 2;
    box_row = row + 1;
    if (box_row + shown + 2 > con.rows - 1) {
        box_row = row - shown - 2;
        if (box_row < 1) {                                 /* neither above nor below: take what there is */
            box_row = row + 1;
            shown = con.rows - 4 - row < 1 ? 1 : con.rows - 4 - row;
        }
    }
    top = 0;
    draw_box(box_col, box_row, box_width, shown + 2, NULL, 1);
    if (offer_count > shown) {
        char count[16];
        snprintf(count, sizeof(count), " %d ", offer_count);
        con_text(box_col + box_width - 2 - strlen(count), box_row + shown + 1, count, attr[C_DIALOG]);
    }
    paint_offers();
}

/* Writes the chosen one. A function gets its bracket, and the closing one, too, when it has no arguments. */
static void take(struct offer *o)
{
    char text[70];
    char form[82];
    char meaning[8];
    char *at;
    const char *name = name_text(o->name);
    int at_place = view->cursor;
    int next = text_char(view->doc->text, view->cursor);
    if (strlen(name) > 60) {
        return;
    }
    strcpy(text, name);
    offer_text(o, form, sizeof(form), meaning, sizeof(meaning));
    at = strstr(form, name);
    if (at && next != '(' && at[strlen(name)] == '(') {
        strcat(text, at[strlen(name) + 1] == ')' ? "()" : "(");
    }
    doc_begin(view->doc);
    if (doc_change(view->doc, at_place - typed_count, typed_count, text, strlen(text))) {
        view->cursor = at_place - typed_count + strlen(text);
        view->anchor = -1;
    }
}

static int on_screen;

static void close_offers(void)
{
    if (on_screen) {
        on_screen = 0;
        uncover();
    }
}

/* The list, until something is taken or the person goes on writing. Returns 1 when `e` is an event that somebody else has to
   deal with. When keys come faster than the list can follow, it is painted only behind the last one. */
static int choose(struct event *e)
{
    int right = 1;                     /* the list fits the letters */
    int left;
    chosen = -1;
    open_offers();
    on_screen = 1;
    for (;;) {
        int page;
        int letter;
        next_event(e);
        letter = e->kind == E_KEY && !e->ctrl && !e->alt && (e->ch >= ' ' && syntax_word(e->ch) || e->code == KEY_BACKSPACE && typed_count > 0);
        if (letter) {
            close_offers();
            left = view->left;
            edit_key(e);
            refresh();
            typed_count += e->code == KEY_BACKSPACE ? -1 : 1;
            chosen = -1;
            right = 0;
            if (event_waiting()) {
                continue;
            }
            if (left != view->left) {
                return 0;
            }
        }
        if (!right && !collect(1)) {
            return !letter;
        }
        right = 1;
        if (letter) {
            open_offers();
            on_screen = 1;
            continue;
        }
        if (e->kind != E_KEY || e->ctrl || e->alt) {
            break;
        }
        page = e->code == KEY_PGDN ? shown : e->code == KEY_PGUP ? -shown : 0;
        if (e->code == KEY_DOWN || e->code == KEY_UP || page) {
            if (!on_screen) {
                open_offers();
                on_screen = 1;
            }
            chosen += page ? page : e->code == KEY_DOWN ? 1 : chosen < 0 ? 0 : -1;
            if (e->code == KEY_UP && chosen < 0) {
                chosen = offer_count - 1;
            } else if (chosen >= offer_count) {
                chosen = page ? offer_count - 1 : 0;
            } else if (chosen < 0) {
                chosen = 0;
            }
            top = chosen < top ? chosen : chosen >= top + shown ? chosen - shown + 1 : top;
            paint_offers();
            continue;
        }
        if (e->code == KEY_ESC) {
            close_offers();
            return 0;
        }
        if (e->code == KEY_TAB && !e->shift || e->code == KEY_ENTER && chosen >= 0) {
            close_offers();
            take(&offers[chosen < 0 ? 0 : chosen]);
            return 0;
        }
        break;
    }
    close_offers();
    return 1;
}

/* Is there something to say? With the key everything waits for the end of the look at the program, without it keys go first. */
int complete(struct event *e, int asked)
{
    int from;
    int to;
    if (view->doc->language != LANG_TCT || view->doc->readonly || selection(view, &from, &to)) {
        return 0;
    }
    view_place(view);
    while (!words_some()) {
        if (!asked && event_waiting()) {
            return 0;
        }
    }
    if (!know_program(asked) || !collect(asked)) {
        if (asked) {
            status("There is nothing to offer here.");
        }
        return 0;
    }
    if (asked && offer_count == 1) {
        take(&offers[0]);
        return 0;
    }
    if (!asked && event_waiting()) {
        return 0;
    }
    refresh();
    return choose(e);
}

/* --- the arguments of a call --- */

static struct symbol *meaning_of(int name, int line)
{
    return meaning(name, line);
}

/* The form of the function whose brackets are open at the cursor, and which argument is being written. `from` and `to` are the
   place of that argument in the form. 0 when the cursor is in no call. */
int call_hint(char *form, int size, char *meaning, int room, int *from, int *to)
{
    char s[TEXT_SIZE];
    int end = view->cursor - view->start;
    int start = 0;
    int depth = 0;
    int argument = 0;
    int i;
    int name;
    char *p;
    struct symbol *symbol = NULL;
    if (end >= TEXT_SIZE - 1) {
        return 0;
    }
    copy_line(view->doc, view->line, s);
    in_text(s, end, &start);           /* in a text the arguments are of interest, too: save("a.txt */
    s[end] = 0;
    cut(s + start);
    for (i = piece_count - 1; i >= 0; i--) {
        int c = pieces[i].kind;
        if (c == '(' || c == '[' || c == '{') {
            if (--depth < 0) {
                if (c == '(' && i && pieces[i - 1].kind == 'a' && pieces[i - 1].at + pieces[i - 1].length == pieces[i].at) {
                    break;
                }
                depth = 0;             /* a list or a group: what is around it may be a call */
                argument = 0;
            }
        } else if (c == ')' || c == ']' || c == '}') {
            depth++;
        } else if (c == ',' && depth == 0) {
            argument++;
        }
    }
    if (i < 1) {
        return 0;
    }
    i--;
    name = pieces[i].name;
    meaning[0] = 0;
    form[0] = 0;
    if (i && (before(s + start, i - 1, "fun") || before(s + start, i - 1, "on") || before(s + start, i - 1, "new"))) {
        return 0;                      /* it is being made, not called */
    }
    if (i && pieces[i - 1].kind == '.') {
        for (int k = 0; k < symbol_count && !symbol; k++) {
            symbol = symbols[k].kind == S_METHOD && symbols[k].name == name ? &symbols[k] : NULL;
        }
    } else {
        symbol = meaning_of(name, view->line);
    }
    if (symbol && symbol->kind == S_CLASS) {               /* what its `new` wants */
        int b = class_named(name_text(name));
        char line[TEXT_SIZE];
        for (int k = 0; k < block_count && b >= 0; k++) {
            if (blocks[k].parent == b && (blocks[k].kind == B_NEW || blocks[k].kind == B_LINE)) {
                copy_line(view->doc, blocks[k].line, line);
                p = line + strspn(line, " \t");
                if (strncmp(p, "new(", 4) == 0) {
                    snprintf(form, size, "%s%s", name_text(name), p + 3);
                    p = strrchr(form, ')');
                    if (p) {
                        p[1] = 0;
                    }
                    break;
                }
            }
        }
        if (form[0] == 0) {
            return 0;
        }
    } else if (symbol && (symbol->kind == S_FUN || symbol->kind == S_METHOD || symbol->kind == S_CASE)) {
        symbol_form(view->doc, symbol, form, size);
    } else if (!symbol) {
        for (int k = 0; k < word_count; k++) {
            if (words[k].name == name && words[k].event == 0 && strchr(words[k].form, '(')) {
                strlcpy(form, words[k].form, size);
                strlcpy(meaning, words[k].meaning, room);
                break;
            }
        }
    }
    p = strstr(form, name_text(name));
    p = p ? strchr(p, '(') : NULL;
    if (p == NULL) {
        return 0;
    }
    depth = 0;
    p++;
    *from = p - form;
    for (; *p && !(depth == 0 && *p == ')'); p++) {
        if (*p == '"') {
            int close = skip_text(form, p - form + 1);
            if (close < 0) {
                break;
            }
            p = form + close - 1;
        } else if (*p == '(' || *p == '[') {
            depth++;
        } else if (*p == ')' || *p == ']') {
            depth--;
        } else if (*p == ',' && depth == 0) {
            if (argument-- == 0) {
                break;
            }
            *from = p + 1 - form;
        }
    }
    *to = argument > 0 ? *from : p - form;                 /* more than it has: none is marked */
    while (form[*from] == ' ') {
        (*from)++;
    }
    return 1;
}
