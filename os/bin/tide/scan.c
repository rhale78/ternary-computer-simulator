/* scan.c - reads the program that is being written: its blocks, its names and where they are used.

   This is no second compiler. It cuts lines into words and signs, and finds out where blocks begin and end by the same rules as
   parse.c of TERCET, which looks at the words of a line, too. What it does not understand it leaves alone.

   It works a few lines at a time while nobody types. A change makes it go back to the last line in front of the change that
   stood outside of all blocks, so writing at the end of a long program costs a few lines and not all of them. */
#include "tide.h"

/* Words that this file looks for. They come first in the table of names, so that the number of such a name is its W_, and
   those of blocks stand in the order of B_IF ... in tide.h. */
enum {
    W_IF, W_WHILE, W_FOR, W_MATCH, W_FUN, W_FN, W_CLASS, W_ROLE, W_NEW, W_PROP, W_TRY, W_TABLE, W_PACKED, W_WINDOW, W_ON,
    W_EVERY, W_AFTER, W_CHOICE, W_DEFER, W_WHEN, W_ONCE, W_TOGETHER, W_GRAPHICS, W_AT, W_TEST, W_AND, W_AS, W_CATCH, W_DATA, W_DO, W_END,
    W_ERROR, W_EVENT, W_FROM, W_HIDDEN, W_INPUT, W_IS, W_KEY, W_LET, W_LIVE, W_MOUSE, W_NOT, W_OR, W_OUTPUT, W_THEN, W_USE,
    W_VAR, W_LABEL, W_BUTTON, W_CHECK, W_FIELD, W_LIST, W_BAR, W_CANVAS, W_MENU
};
static const char *const key_words[] = {
    "if", "while", "for", "match", "fun", "fn", "class", "role", "new", "prop", "try", "table", "packed", "window", "on",
    "every", "after", "choice", "defer", "when", "once", "together", "graphics", "at", "test", "and", "as", "catch", "data", "do", "end",
    "error", "event", "from", "hidden", "input", "is", "key", "let", "live", "mouse", "not", "or", "output", "then", "use",
    "var", "label", "button", "check", "field", "list", "bar", "canvas", "menu"
};
#define KEY_WORDS (sizeof(key_words) / sizeof(key_words[0]))

/* --- names: each has one number, whatever it stands for --- */

#define SLOTS 729                      /* 3^6 */
struct name { int text; int next; int known; int declared; };
static struct name *names;
static int name_count;
static int name_room;
static char *pool;
static int pool_used;
static int pool_room;
static int slots[SLOTS];               /* number of a name + 1 */
static int fixed_names;                /* those of the language come first and stay */
static int fixed_pool;

/* Makes room for one more. 0 without memory. */
static int room_for(void **at, int *room, int count, int size)
{
    if (count >= *room) {
        int more = *room ? *room * 2 : 81;
        void *larger = more > 90000 ? NULL : realloc(*at, more * size);
        if (larger == NULL) {
            return 0;
        }
        *at = larger;
        *room = more;
    }
    return 1;
}

static int slot_of(const char *s, int count)
{
    int sum = count;
    for (int i = 0; i < count; i++) {
        sum = 3 * sum + s[i];
    }
    return (sum @ 0t111111) + 364;
}

int name_find(const char *s, int count)
{
    for (int i = slots[slot_of(s, count)]; i; i = names[i - 1].next) {
        char *text = pool + names[i - 1].text;
        if (memcmp(text, s, count) == 0 && text[count] == 0) {
            return i - 1;
        }
    }
    return -1;
}

int name_number(const char *s, int count)
{
    int slot = slot_of(s, count);
    int i = name_find(s, count);
    if (i >= 0) {
        return i;
    }
    while (pool_used + count + 1 > pool_room) {
        if (!room_for((void **)&pool, &pool_room, pool_room, 1)) {
            return -1;
        }
    }
    if (!room_for((void **)&names, &name_room, name_count, sizeof(struct name))) {
        return -1;
    }
    memset(&names[name_count], 0, sizeof(struct name));
    names[name_count].text = pool_used;
    names[name_count].next = slots[slot];
    memcpy(pool + pool_used, s, count);
    pool[pool_used + count] = 0;
    pool_used += count + 1;
    slots[slot] = ++name_count;
    return name_count - 1;
}

/* Before everything else. */
void names_start(void)
{
    for (int i = 0; i < KEY_WORDS; i++) {
        name_known(name_number(key_words[i], strlen(key_words[i])));
    }
}

const char *name_text(int name)
{
    return pool + names[name].text;
}

void name_known(int name)
{
    names[name].known = 1;
}

/* The names of the language are complete: those that follow belong to programs. */
void names_fixed(void)
{
    fixed_names = name_count;
    fixed_pool = pool_used;
}

static void forget_names(void)
{
    for (int i = 0; i < SLOTS; i++) {
        while (slots[i] > fixed_names) {
            slots[i] = names[slots[i] - 1].next;
        }
    }
    name_count = fixed_names;
    pool_used = fixed_pool;
    for (int i = 0; i < name_count; i++) {
        names[i].declared = 0;
    }
}

/* --- words and signs of a line --- */

struct piece pieces[MOST_PIECES];
int piece_count;
int open_text;                         /* where a text begins that has no end in this line, or -1 */
static char is_word[128];              /* 1 letter, 2 digit */

static void word_table(void)
{
    if (is_word['a'] == 0) {
        for (int c = 0; c < 26; c++) {
            is_word['a' + c] = 1;
            is_word['A' + c] = 1;
        }
        for (int c = '0'; c <= '9'; c++) {
            is_word[c] = 2;
        }
        is_word['_'] = 1;
    }
}

/* From behind a quote to behind the one that closes it, or -1. There may be texts in the braces of a text. */
int skip_text(const char *s, int i)
{
    int braces = 0;
    for (; s[i]; i++) {
        if (s[i] == '\\' && braces == 0) {
            i += s[i + 1] != 0;
        } else if (s[i] == '"') {
            if (braces == 0) {
                return i + 1;
            }
            i = skip_text(s, i + 1) - 1;
            if (i < 0) {
                return -1;
            }
        } else if (s[i] == '{') {
            if (braces == 0 && s[i + 1] == '{') {
                i++;
            } else {
                braces++;
            }
        } else if (s[i] == '}' && braces) {
            braces--;
        }
    }
    return -1;
}

/* Cuts a line with a 0 at its end into pieces[]. A piece is a word 'a', a number '0', a text '"', or a sign: its first
   character, and '>' for ->, 'R' for .. and 'C' for the signs that compare and have a = in them. */
int cut(const char *s)
{
    int i = 0;
    word_table();
    piece_count = 0;
    open_text = -1;
    while (s[i] && s[i] != '#' && piece_count < MOST_PIECES) {
        struct piece *p = &pieces[piece_count];
        int c = s[i];
        if (c <= ' ') {
            i++;
            continue;
        }
        p->at = i;
        p->kind = c;
        p->name = -1;
        if (c < 128 && is_word[c]) {
            p->kind = is_word[c] == 1 ? 'a' : '0';
            while (s[i] > 0 && s[i] < 128 && is_word[s[i]]) {
                i++;
            }
            if (p->kind == 'a') {
                p->name = name_number(s + p->at, i - p->at);
            } else {
                if (s[p->at + 1] == 't') {             /* 0t+?-, and 0t{high:3}*, where a brace gives trits a name */
                    while (s[i] && strchr("+-?*01T", s[i])) {
                        i++;
                    }
                    p->length = i - p->at;
                    piece_count++;
                    continue;
                }
                if (s[i] == '.' && s[i + 1] != '.' && is_word[s[i + 1] < 128 && s[i + 1] > 0 ? s[i + 1] : 0] == 2) {
                    i++;
                    while (s[i] > 0 && s[i] < 128 && is_word[s[i]]) {
                        i++;
                    }
                }
                if ((s[i] == '+' || s[i] == '-') && s[i - 1] == 'e' && s[p->at + 1] != 'x' && is_word[s[i + 1]] == 2) {
                    i++;
                    while (is_word[s[i]] == 2) {
                        i++;
                    }
                }
            }
        } else if (c == '"') {
            i = skip_text(s, i + 1);
            if (i < 0) {
                open_text = p->at;
                i = strlen(s);
            }
        } else {
            int d = s[i + 1];
            i++;
            if (c == '-' && d == '>') {
                p->kind = '>';
                i++;
            } else if (c == '.' && d == '.') {
                p->kind = 'R';
                i++;
            } else if (d == '=' && strchr("<>", c) || c == '<' && d == '>') {
                p->kind = 'C';
                i += 1 + (s[i + 1] == '>' && d == '=');
            } else if (d == '=' && strchr("+-*/%", c)) {
                p->kind = '=';
                i++;
            } else if (c == '/' && d == '/') {
                i += 1 + (s[i + 1] == '=');
                p->kind = s[i - 1] == '=' ? '=' : '/';
            }
        }
        p->length = i - p->at;
        piece_count++;
    }
    return piece_count;
}

static const char *line_now;

static int is(int i, int word)
{
    return i < piece_count && pieces[i].name == word;
}

static int kind_at(int i)
{
    return i >= 0 && i < piece_count ? pieces[i].kind : 0;
}

/* Is a word such as `on` special here? Only where a name, a number or a text follows, or nothing. */
static int special(int i, int word)
{
    int behind = kind_at(i + 1);
    return is(i, word) && (behind == 0 || behind == 'a' || behind == '0' || behind == '"');
}

/* --- blocks and symbols --- */

struct scope *blocks;
int block_count;
static int block_room;
struct symbol *symbols;
int symbol_count;
static int symbol_room;
struct use { int name; int line; int column; };
static struct use *uses;
static int use_count;
static int use_room;
struct problem_here *mistakes;
int mistake_count;
static struct problem_here found_here[MOST_MISTAKES];
int  outside_file;                     /* it has a `use`: there are names that we do not know */

/* Lines that stood outside of all blocks: here a new look can begin. */
struct mark { int line; int offset; int blocks; int symbols; int uses; int mistakes; int outside; };
static struct mark *marks;
static int mark_count;
static int mark_room;

static struct doc *scanned;            /* the text all this is about */
static int next_line;                  /* the first one that was not looked at yet */
static int next_offset;
static int inner;                      /* the innermost open block, or -1 */
static int brackets;
static int goes_on;                    /* the last line ends with a sign or a comma */
static int finished;
static int broken;                     /* there was not enough memory */

static void add_symbol(int kind, int i, int line, int block)
{
    struct symbol *s;
    int name = pieces[i].name;
    if (name < 0 || !room_for((void **)&symbols, &symbol_room, symbol_count, sizeof(struct symbol))) {
        broken = 1;
        return;
    }
    s = &symbols[symbol_count++];
    s->kind = kind;
    s->name = name;
    s->line = line;
    s->column = pieces[i].at;
    s->block = block;
    names[name].declared++;
}

static int add_block(int kind, int line)
{
    struct scope *b;
    if (!room_for((void **)&blocks, &block_room, block_count, sizeof(struct scope))) {
        broken = 1;
        return inner;
    }
    b = &blocks[block_count];
    b->kind = kind;
    b->line = line;
    b->last = -1;
    b->parent = inner;
    b->brackets = brackets;
    b->owner = -1;
    b->arms = 0;
    return block_count++;
}

static void mistake(int line, int column, int what, int other)
{
    struct problem_here *m = &found_here[mistake_count];
    if (mistake_count < MOST_MISTAKES) {
        m->line = line;
        m->column = column;
        m->what = what;
        m->other = other;
        mistake_count++;
    }
    mistakes = found_here;
}

const char *block_name(int kind)
{
    return kind < B_LINE ? key_words[kind] : "";
}

/* line_has() of the compiler: this word outside of brackets, with something behind it or as the last one. */
static int has(int from, int word, int something_behind)
{
    int depth = 0;
    int anywhere = word == W_DO;
    for (int i = from; i < piece_count; i++) {
        int kind = pieces[i].kind;
        if (kind == '(' || kind == '[') {
            depth++;
        } else if (kind == ')' || kind == ']') {
            depth--;
        } else if ((depth <= 0 || anywhere) && is(i, word) && (i + 1 < piece_count) == something_behind) {
            return i;
        }
    }
    return 0;
}

/* The = of fun f(x) = ..., but not the one of fun =(other). */
static int has_value(int from)
{
    int depth = 0;
    for (int i = from; i < piece_count; i++) {
        int kind = pieces[i].kind;
        depth += (kind == '(' || kind == '[') - (kind == ')' || kind == ']');
        if (kind == '=' && depth <= 0 && line_now[pieces[i].at] == '=' && line_now[pieces[i].at + 1] != '(' && i + 1 < piece_count) {
            return 1;
        }
    }
    return 0;
}

int is_class(int kind)
{
    return kind == B_CLASS || kind == B_ROLE || kind == B_CHOICE || kind == B_PACKED || kind == B_WINDOW;
}

static int in_kind(int kind)
{
    return inner >= 0 && blocks[inner].kind == kind;
}

/* The names of the arguments between two brackets; returns the place of the closing one. */
static int parameters(int i, int line, int block, int kind)
{
    int depth = 0;
    for (; i < piece_count; i++) {
        int c = pieces[i].kind;
        if (c == '(' || c == '[' || c == '{') {
            depth++;
        } else if (c == ')' || c == ']' || c == '}') {
            if (--depth == 0) {
                return i;
            }
        } else if (c == 'a' && depth == 1 && (kind_at(i - 1) == '(' || kind_at(i - 1) == ',')) {
            add_symbol(kind, i, line, block);
        }
    }
    return i;
}

/* Blocks that a program does not close on its own line. The names that belong to a line only get a block of one line. */
static int line_block(int line)
{
    int b = add_block(B_LINE, line);
    if (b >= 0) {
        blocks[b].last = line;
    }
    return b;
}

static void add_use(int i, int line)
{
    int name = pieces[i].name;
    if (name < 0 || !room_for((void **)&uses, &use_room, use_count, sizeof(struct use))) {
        broken = 1;
        return;
    }
    uses[use_count].name = name;
    uses[use_count].line = line;
    uses[use_count++].column = pieces[i].at;
}

/* The end of a block, with the kind behind it or without. */
static void close_block(int line)
{
    int said = -1;
    if (inner < 0) {
        mistake(line, pieces[0].at, X_END_TOO_MANY, 0);
        return;
    }
    if (piece_count > 1 && pieces[1].name >= 0 && pieces[1].name < B_LINE) {
        said = pieces[1].name;
    }
    if (said >= 0 && said != blocks[inner].kind) {
        int b = inner;
        while (b >= 0 && blocks[b].kind != said) {
            b = blocks[b].parent;
        }
        if (b < 0) {
            mistake(line, pieces[0].at, X_WRONG_END, inner);
        } else {
            while (inner != b) {                           /* those in between have lost their end */
                mistake(blocks[inner].line, 0, X_NO_END, inner);
                blocks[inner].last = line;
                inner = blocks[inner].parent;
            }
        }
    }
    blocks[inner].last = line;
    brackets = blocks[inner].brackets;
    inner = blocks[inner].parent;
}

static void open(int kind, int line)
{
    int b = add_block(kind, line);
    if (b >= 0) {
        inner = b;
        brackets = 0;
    }
}

static int watch_word(int i)
{
    static const char starters[] = { W_ON, W_WHEN, W_ONCE, W_EVERY, W_AFTER, W_AT };
    static const char kinds[] = { B_ON, B_WHEN, B_ONCE, B_EVERY, B_AFTER, B_AT };
    for (int k = 0; k < 6; k++) {
        if (special(i, starters[k]) || k < 3 && is(i, starters[k]) && kind_at(i + 1) == '(' && line_now[pieces[i].at + pieces[i].length] == ' ') {
            return kinds[k];
        }
    }
    return -1;
}

/* on change(x) from old as w: old and what stands in the brackets of data, key ... belongs to the reaction, w to the block around. */
static void watch_names(int i, int line, int block, int around)
{
    int from = i;
    int event = is(i + 1, W_DATA) || is(i + 1, W_KEY) || is(i + 1, W_INPUT) || is(i + 1, W_OUTPUT) || is(i + 1, W_ERROR) || is(i + 1, W_MENU)
        || is(i + 1, W_MOUSE) || kind_at(i + 2) == '.';
    int typed = has(i, W_AS, 1);
    int own = 0;
    if (typed && kind_at(typed + 1) == 'a' && line_now[pieces[typed + 1].at] >= 'A' && line_now[pieces[typed + 1].at] <= 'Z'
        || is(i + 1, W_DATA)) {
        own = 1;                       /* on created(o) as Order */
    }
    for (; i < piece_count && !is(i, W_DO); i++) {
        if ((event || own) && kind_at(i) == '(' && (i == from + 2 || i > from + 2 && kind_at(i - 1) == 'a' && kind_at(i - 2) != '(')) {
            i = parameters(i, line, block, S_EVENT);
            event = 0;
            own = 0;
        } else if (is(i, W_FROM) && (kind_at(i + 1) == 'a' || kind_at(i + 1) == '(') && !is(from + 1, W_INPUT) && !is(from + 1, W_OUTPUT)) {
            if (kind_at(i + 1) == '(') {
                i = parameters(i + 1, line, block, S_EVENT);
            } else {
                add_symbol(S_EVENT, ++i, line, block);
            }
        } else if (is(i, W_AS) && kind_at(i + 1) == 'a' && (line_now[pieces[i + 1].at] >= 'a' || i > from + 6 && has(i + 1, W_AS, 1) == 0 && kind_at(i + 2) == 0)) {
            if (line_now[pieces[i + 1].at] >= 'a') {
                add_symbol(S_WATCH, i + 1, line, around);
            }
        }
    }
}

/* What the pieces from i on begin: opens its blocks and declares its names. */
static void begin(int i, int line)
{
    static const struct { char word; char kind; char symbol; } plain[] = {
        { W_CLASS, B_CLASS, S_CLASS }, { W_ROLE, B_ROLE, S_CLASS }, { W_CHOICE, B_CHOICE, S_CLASS }, { W_PACKED, B_PACKED, S_CLASS },
        { W_TABLE, B_TABLE, S_TABLE }, { W_WINDOW, B_WINDOW, S_CLASS }
    };
    int in_class = inner >= 0 && is_class(blocks[inner].kind);
    int kind;
    int opened = 0;
    if (is(i, W_HIDDEN)) {
        i++;
    }
    if (kind_at(i) != 'a' || pieces[i].name >= KEY_WORDS) {
        /* a call or an assignment */
    } else if (is(i, W_LET) || is(i, W_VAR) || is(i, W_LIVE)) {
        int what = in_class ? S_FIELD : is(i, W_LET) ? S_LET : is(i, W_VAR) ? S_VAR : S_LIVE;
        if (kind_at(i + 1) == '(') {
            i = parameters(i + 1, line, inner, what);
        } else if (kind_at(i + 1) == 'a') {
            add_symbol(what, ++i, line, inner);
        }
    } else if (is(i, W_FUN)) {
        int block;
        int around = inner;
        int own = !has_value(i) && !(in_kind(B_ROLE) && !has(i, W_DO, 0));
        if (own) {
            open(B_FUN, line);
        }
        block = own ? inner : line_block(line);
        if (kind_at(i + 1) == 'a') {
            add_symbol(in_class ? S_METHOD : S_FUN, i + 1, line, around);
            if (block >= 0) {
                blocks[block].owner = symbol_count - 1;
                blocks[block].arms = own ? 0 : B_FUN + 1;
            }
        }
        for (i++; i < piece_count && pieces[i].kind != '('; i++) {
        }
        i = parameters(i, line, block, S_PARAM);
        opened = own;
    } else if (is(i, W_PROP) && in_class) {
        if (kind_at(i + 1) == 'a') {
            add_symbol(S_PROP, i + 1, line, inner);
        }
        if (!has_value(i)) {
            open(B_PROP, line);
            opened = 1;
        }
        i++;
    } else if (is(i, W_NEW) && in_class) {
        int own = has(i, W_DO, 0);
        if (own) {
            open(B_NEW, line);
        }
        i = parameters(i + 1, line, own ? inner : line_block(line), S_PARAM);
        opened = own;
    } else if (is(i, W_EVENT) && in_class && kind_at(i + 1) == 'a') {
        add_symbol(S_FIELD, ++i, line, inner);
    } else if (is(i, W_IF)) {
        int then = has(i, W_THEN, 1);
        if (then) {
            begin(then + 1, line);
            return;
        }
        open(B_IF, line);
        opened = 1;
    } else if (is(i, W_WHILE)) {
        open(B_WHILE, line);
        opened = 1;
    } else if (is(i, W_FOR)) {
        open(B_FOR, line);
        opened = 1;                    /* its names: names_between() */
    } else if (is(i, W_TRY)) {
        open(B_TRY, line);
        opened = 1;
    } else if (is(i, W_MATCH)) {
        open(B_MATCH, line);
        blocks[inner].arms = 1;
        return;
    } else if (is(i, W_CATCH) && kind_at(i + 1) == 'a') {
        add_symbol(S_EVENT, i + 1, line, inner);
        return;
    } else if (is(i, W_USE)) {
        outside_file = 1;
        return;
    } else if (special(i, W_TOGETHER) && piece_count == i + 1) {
        open(B_TOGETHER, line);
        return;
    } else if (special(i, W_GRAPHICS)) {
        open(B_GRAPHICS, line);
        return;
    } else if (is(i, W_TEST) && kind_at(i + 1) == '"') {
        open(B_TEST, line);
        return;
    } else if (special(i, W_DEFER)) {
        if (is(i + 1, W_DO)) {
            open(B_DEFER, line);
        } else {
            begin(i + 1, line);
        }
        return;
    } else if ((kind = watch_word(i)) >= 0) {
        int one = has(i, W_DO, 1);
        int around = inner;
        if (!one) {
            open(kind, line);
        }
        int own = one ? line_block(line) : inner;
        if (one && own >= 0) {
            blocks[own].arms = kind + 1;
        }
        watch_names(i, line, own, around);
        if (one) {
            begin(one + 1, line);
        }
        return;
    } else {
        for (int k = 0; k < 6; k++) {
            if (is(i, plain[k].word) && kind_at(i + 1) == 'a') {
                add_symbol(plain[k].symbol, i + 1, line, inner);
                open(plain[k].kind, line);
                if (inner >= 0) {
                    blocks[inner].owner = symbol_count - 1;
                }
                if (k == 0 && kind_at(i + 2) == 'a' && pieces[i + 2].length == 2 && memcmp(line_now + pieces[i + 2].at, "of", 2) == 0) {
                    if (kind_at(i + 3) == '(') {                               /* class Pair of (A, B) */
                        parameters(i + 3, line, inner, S_PARAM);
                    } else if (kind_at(i + 3) == 'a') {
                        add_symbol(S_PARAM, i + 3, line, inner);
                    }
                }
                return;
            }
        }
    }
    /* match and fn(...) do may stand inside of an expression, and their lines follow. */
    for (; i < piece_count && !opened; i++) {
        if (is(i, W_MATCH) && kind_at(i - 1) != '.' && kind_at(i + 1) != '=') {
            open(B_MATCH, line);
            return;
        }
    }
    kind = piece_count - 1;
    if (is(kind, W_DO) && !opened) {
        for (i = kind; i >= 0; i--) {
            if (is(i, W_FN)) {
                open(B_FN, line);
                parameters(i + 1, line, inner, S_PARAM);
                return;
            }
        }
    }
}

/* Names that are born in the middle of a line: for x in, fn(x), is Circle(r). */
static void names_between(int line)
{
    int own = -1;
    for (int i = 0; i < piece_count; i++) {
        if (is(i, W_FOR) && kind_at(i - 1) != '.') {
            int block = in_kind(B_FOR) && blocks[inner].line == line && i == 0 ? inner : (own = own < 0 ? line_block(line) : own);
            if (kind_at(i + 1) == '(') {
                i = parameters(i + 1, line, block, S_ITEM);
            } else if (kind_at(i + 1) == 'a') {
                add_symbol(S_ITEM, ++i, line, block);
            }
        } else if (is(i, W_FN) && kind_at(i + 1) == '(' && !(in_kind(B_FN) && blocks[inner].line == line)) {
            own = own < 0 ? line_block(line) : own;
            i = parameters(i + 1, line, own, S_PARAM);
        } else if (is(i, W_IS) && kind_at(i + 1) == 'a') {
            if (kind_at(i + 2) == '(') {
                i = parameters(i + 2, line, inner, S_ITEM);
            } else if (i == 0 && kind_at(i + 2) == 'a') {
                add_symbol(S_ITEM, i + 2, line, inner);
                i += 2;
            }
        } else if (kind_at(i) == '{' && kind_at(i - 1) == '0' && kind_at(i + 1) == 'a') {
            add_symbol(S_ITEM, i + 1, line, inner);
        }
    }
}

/* Lines in blocks that hold no statements. Returns 0 when this one is a statement all the same. */
static int member_line(int line)
{
    static const char controls[] = { W_LABEL, W_BUTTON, W_CHECK, W_CHOICE, W_FIELD, W_LIST, W_BAR, W_CANVAS };
    struct scope *b = &blocks[inner];
    if (b->kind == B_TABLE) {
        if (b->arms == 0) {
            b->arms = 1;
            for (int i = 0; i < piece_count; i++) {
                add_symbol(S_FIELD, i, line, inner);
            }
        }
        return 1;
    }
    if (b->kind == B_PACKED && kind_at(1) == ':') {
        add_symbol(S_FIELD, 0, line, inner);
        return 1;
    }
    if (b->kind == B_CHOICE && kind_at(0) == 'a' && !is(0, W_FUN) && !is(0, W_PROP)) {
        int own;
        add_symbol(S_CASE, 0, line, b->parent);
        own = line_block(line);
        if (own >= 0) {
            blocks[own].owner = symbol_count - 1;
        }
        parameters(1, line, own, S_FIELD);
        return 1;
    }
    if (b->kind == B_WINDOW) {
        for (int i = 0; i < 8; i++) {
            if (is(0, controls[i]) && kind_at(1) == 'a' && !is(1, W_AT)) {
                add_symbol(S_CONTROL, 1, line, inner);
                return 1;
            }
        }
        if (is(0, W_MENU)) {
            return 1;
        }
    }
    return 0;
}

/* Every name that is not a declaration, a member or the name of an argument. */
static void note_uses(int line, int first)
{
    int symbol = first;
    if (inner >= 0 && (blocks[inner].kind == B_TABLE || blocks[inner].kind == B_PACKED)) {
        return;
    }
    for (int i = 0; i < piece_count; i++) {
        if (pieces[i].kind != 'a' || kind_at(i - 1) == '.' || kind_at(i + 1) == ':') {
            continue;
        }
        while (symbol < symbol_count && symbols[symbol].column < pieces[i].at) {
            symbol++;
        }
        add_use(i, line);
    }
}

static void scan_line(const char *s, int line)
{
    int first = symbol_count;
    int last;
    line_now = s;
    cut(s);
    if (open_text >= 0) {
        mistake(line, open_text, X_OPEN_TEXT, 0);
    }
    if (piece_count == 0) {
        return;                        /* the line in front of it may go on behind it */
    }
    if (brackets <= 0 && !goes_on) {
        if (is(0, W_END) && kind_at(1) != '=' && kind_at(1) != '(') {
            close_block(line);
            brackets += 0;
            for (int i = 1; i < piece_count; i++) {        /* end fn) */
                int c = pieces[i].kind;
                brackets += (c == '(' || c == '[' || c == '{') - (c == ')' || c == ']' || c == '}');
            }
            brackets = brackets < 0 ? 0 : brackets;
            goes_on = pieces[piece_count - 1].kind == ',';
            return;
        }
        if (inner >= 0 && blocks[inner].kind == B_MATCH && blocks[inner].arms) {
            int at = 0;                /* an arm of statements: the statement stands behind its pattern */
            for (int i = 0; i < piece_count; i++) {
                if (is(i, W_IF) || is(i, W_WHILE) || is(i, W_FOR) || is(i, W_MATCH) || is(i, W_TRY) || is(i, W_LET) || is(i, W_VAR)
                    || i > 0 && watch_word(i) >= 0 && kind_at(i - 1) != ',') {
                    at = i;
                    break;
                }
            }
            begin(at, line);
        } else if (inner < 0 || !member_line(line)) {
            begin(0, line);
        }
    } else {
        last = piece_count - 1;        /* the middle of a statement; a block can begin in it */
        if (is(last, W_DO) || has(0, W_MATCH, 1)) {
            for (int i = 0; i < piece_count; i++) {
                if (is(i, W_FN) && is(last, W_DO)) {
                    int kept = brackets;
                    for (int k = 0; k < piece_count; k++) {
                        int c = pieces[k].kind;
                        kept += (c == '(' || c == '[' || c == '{') - (c == ')' || c == ']' || c == '}');
                    }
                    brackets = kept;
                    open(B_FN, line);
                    parameters(i + 1, line, inner, S_PARAM);
                    names_between(line);
                    note_uses(line, first);
                    goes_on = 0;
                    return;
                }
                if (is(i, W_MATCH) && kind_at(i - 1) != '.' && kind_at(i + 1) != '=') {
                    open(B_MATCH, line);
                    note_uses(line, first);
                    goes_on = 0;
                    return;
                }
            }
        }
    }
    names_between(line);
    note_uses(line, first);
    last = 0;
    for (int i = 0; i < piece_count; i++) {
        int c = pieces[i].kind;
        last += (c == '(' || c == '[' || c == '{') - (c == ')' || c == ']' || c == '}');
    }
    if (inner >= 0 && blocks[inner].line == line) {
        blocks[inner].brackets += last;                    /* f(fn() do: the bracket is open again behind the block */
        goes_on = 0;
        return;
    }
    brackets += last;
    if (brackets < 0) {
        brackets = 0;
    }
    last = piece_count - 1;
    goes_on = strchr("=,+-*/%&|^@<~C?", pieces[last].kind) != NULL && !(pieces[last].kind == '?' && pieces[last].length == 1 && line_now[pieces[last].at + 1] != '?' && (last == 0 || line_now[pieces[last].at - 1] != '?'))
        || is(last, W_AND) || is(last, W_OR) || is(last, W_NOT) || pieces[last].kind == '>' && line_now[pieces[last].at] == '>';
    if (in_kind(B_MATCH) && piece_count == 1) {
        goes_on = 0;                   /* - and + are arms */
    }
}

/* --- going through the text --- */

static void put_back(struct mark *m)
{
    for (int i = m->symbols; i < symbol_count; i++) {
        names[symbols[i].name].declared--;
    }
    next_line = m->line;
    next_offset = m->offset;
    block_count = m->blocks;
    symbol_count = m->symbols;
    use_count = m->uses;
    mistake_count = m->mistakes;
    outside_file = m->outside;
    inner = -1;
    brackets = 0;
    goes_on = 0;
    finished = 0;
}

static void set_mark(void)
{
    struct mark *m;
    if (inner >= 0 || brackets || goes_on || mark_count && marks[mark_count - 1].line > next_line - 9 && next_line
        || !room_for((void **)&marks, &mark_room, mark_count, sizeof(struct mark))) {
        return;
    }
    m = &marks[mark_count++];
    m->line = next_line;
    m->offset = next_offset;
    m->blocks = block_count;
    m->symbols = symbol_count;
    m->uses = use_count;
    m->mistakes = mistake_count;
    m->outside = outside_file;
}

void scan_forget(void)
{
    static struct mark start;
    scanned = NULL;
    mark_count = 0;
    broken = 0;
    put_back(&start);
    forget_names();
}

/* Without the names of the language, too; words.c brings them back. */
void scan_rest(void)
{
    scan_forget();
    free(pool);
    pool = NULL;
    pool_room = 0;
    free(names);
    names = NULL;
    name_room = 0;
    free(symbols);
    symbols = NULL;
    symbol_room = 0;
    free(blocks);
    blocks = NULL;
    block_room = 0;
    free(uses);
    uses = NULL;
    use_room = 0;
    free(marks);
    marks = NULL;
    mark_room = 0;
    memset(slots, 0, sizeof(slots));
    name_count = 0;
    pool_used = 0;
    fixed_names = 0;
    fixed_pool = 0;
}

/* The text has changed in or behind this line. */
void scan_changed(struct doc *d, int line)
{
    if (d != scanned || next_line < line) {
        return;
    }
    while (mark_count > 1 && marks[mark_count - 1].line >= line) {
        mark_count--;
    }
    if (mark_count == 0 || name_count > fixed_names + 3000) {
        scan_forget();
        return;
    }
    put_back(&marks[mark_count - 1]);
    mark_count--;
}

/* Looks at so many more lines. 1 when there is nothing left to do. */
int scan_some(struct doc *d, int lines)
{
    if (d != scanned) {
        scan_forget();
        scanned = d;
    }
    while (!finished && !broken && lines-- > 0) {
        int count;
        if (next_line > d->text->lines) {
            for (int b = inner; b >= 0; b = blocks[b].parent) {
                blocks[b].last = next_line + 1;
                mistake(blocks[b].line, 0, X_NO_END, b);
            }
            finished = 1;
            break;
        }
        set_mark();
        count = fetch_line(d, next_offset);
        line_text[count] = 0;
        scan_line(line_text, next_line);
        next_line++;
        next_offset += count + 1;
    }
    return finished || broken;
}

/* All of it, now. When `patient` is 0 a key ends it: 0 then. */
int scan_all(struct doc *d, int patient)
{
    while (!scan_some(d, 9)) {
        if (!patient && event_waiting()) {
            return 0;
        }
    }
    return finished;
}

int scan_ready(struct doc *d)
{
    return d == scanned && finished;
}

/* --- questions --- */

int block_at(int line)
{
    int best = -1;
    for (int b = 0; b < block_count && blocks[b].line <= line; b++) {
        if ((blocks[b].last >= line || blocks[b].last < 0) && blocks[b].kind != B_LINE) {
            best = b;
        }
    }
    return best;
}

static int around(int outer, int b)
{
    while (b >= 0 && b != outer) {
        b = blocks[b].parent;
    }
    return b == outer;
}

/* Can this symbol be named in this line without anything in front of it? */
int visible(struct symbol *s, int line, int block)
{
    if (s->block < 0) {
        return 1;
    }
    if (blocks[s->block].kind == B_LINE) {
        return blocks[s->block].line == line && s->kind != S_FIELD;
    }
    if (!around(s->block, block)) {
        return 0;
    }
    return s->kind >= S_FIELD || s->line <= line;
}

/* The symbol that this name means here: the innermost, and of those the last one above. Or NULL. */
struct symbol *meaning(int name, int line)
{
    struct symbol *best = NULL;
    int block = block_at(line);
    if (name < 0 || names[name].declared == 0) {
        return NULL;
    }
    for (int i = 0; i < symbol_count; i++) {
        struct symbol *s = &symbols[i];
        if (s->name == name && visible(s, line, block)
            && (best == NULL || s->block > best->block || s->block == best->block && (s->line <= line || best->line > line))) {
            best = s;
        }
    }
    return best;
}

int is_declared(int name)
{
    return names[name].declared > 0;
}

/* The next use of a name that nothing is called, from number i on: its number, or -1. */
int unknown_use(int i, int *name, int *line, int *column)
{
    for (; i < use_count; i++) {
        struct name *n = &names[uses[i].name];
        if (n->declared == 0 && n->known == 0) {
            *name = uses[i].name;
            *line = uses[i].line;
            *column = uses[i].column;
            return i;
        }
    }
    return -1;
}

/* A name of the program that is written nearly like this one: one letter more, less or different, or two that have changed
   their places. */
static int nearly(const char *a, const char *b)
{
    int la = strlen(a);
    int lb = strlen(b);
    int i = 0;
    if (la < 3 || la - lb > 1 || lb - la > 1) {
        return 0;
    }
    while (a[i] && tolower(a[i]) == tolower(b[i])) {
        i++;
    }
    if (la == lb) {
        return a[i] == 0 || stricmp(a + i + 1, b + i + 1) == 0
            || a[i + 1] && tolower(a[i]) == tolower(b[i + 1]) && tolower(a[i + 1]) == tolower(b[i]) && stricmp(a + i + 2, b + i + 2) == 0;
    }
    return la > lb ? stricmp(a + i + 1, b + i) == 0 : stricmp(a + i, b + i + 1) == 0;
}

int near_name(int name)
{
    for (int pass = 0; pass < 2; pass++) {
        for (int i = 0; i < name_count; i++) {
            if (i != name && (pass ? names[i].known : names[i].declared) && nearly(name_text(name), name_text(i))) {
                return i;
            }
        }
    }
    return -1;
}
