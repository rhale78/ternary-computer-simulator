/* words.c - the words of Tercet as C:\HELP\TIDE.HLP has them. The help pages are the only table of the language here: what F1
   shows, what the list at the cursor offers and what the last row says about arguments are the same lines.

       = abs abs, sign, min            a page
       abs(x)       the number ...     three blanks or more: a form and its meaning
       # Example                       the end of these lines  */
#include "tide.h"

struct word *words;
int word_count;
static int word_room;

#define MOST_MISTAKE_PAGES 60

/* Words that are special in some places only and have no page of their own, and what the compiler gives without a word. */
static const char *const others[] = {
    "by", "as", "to", "ms", "s", "min", "h", "at", "from", "with", "on", "change", "data", "named", "ref", "event", "error",
    "any", "keyboard", "network", "serial", "input", "output", "timer", "counter", "pin", "divide", "step", "label", "button", "check",
    "choice", "field", "list", "bar", "canvas", "menu", "size", "grows", "close", "message", "question", "choose_file",
    "choose_new_file", "copy_text", "opened", "closed", "title", "cols", "rows", "Control", "Label", "Button", "Check", "Choice",
    "Field", "List", "Bar", "Canvas", "Window", "enabled", "checked", "items", "value", "row", "chosen", "closing", "watch", "width", "height", "line", "circle", "disc",
    "draw", "exit", "idle", "key", "mouse", "times", "interrupt", "interruptible",
    "fine", "double", "frame", "series"
};

static char *load(const char *path)
{
    char *text = NULL;
    int size;
    FILE *f = fopen(path, "r");
    if (f == NULL) {
        return NULL;
    }
    fseek(f, 0, SEEK_END);
    size = ftell(f);
    rewind(f);
    if (size > 0 && size < 177147) {
        text = malloc(size + 1);
    }
    if (text) {
        text[fread(text, 1, size, f)] = 0;
    }
    fclose(f);
    return text;
}

static int letter(int c)
{
    return isalnum(c) || c == '_';
}

/* Does this form have the word in it, as a whole word and outside of quotes? */
static int has_word(const char *form, const char *word)
{
    int length = strlen(word);
    for (const char *s = strstr(form, word); s; s = strstr(s + 1, word)) {
        if ((s == form || !letter(s[-1])) && !letter(s[length])) {
            return 1;
        }
    }
    return 0;
}

static struct word *add_word(char *form, char *meaning, char *page)
{
    struct word *w;
    if (word_count >= word_room) {
        struct word *larger = realloc(words, (word_room + 243) * sizeof(struct word));
        if (larger == NULL) {
            return NULL;
        }
        words = larger;
        word_room += 243;
    }
    w = &words[word_count++];
    w->form = form;
    w->meaning = meaning;
    w->page = page;
    w->name = -1;
    w->of = -1;
    w->event = 0;
    return w;
}

/* The lines of one page. `on ` begins a kind of event, name.name or name(...).name is what something has.
   Returns where they end: they are cut up, and nothing should look for lines in them again. */
static char *read_forms(char *line, char *page)
{
    while (*line && *line != '#' && !(line[0] == '=' && line[1] == ' ')) {
        char *end = strchr(line, '\n');
        char *gap;
        if (end == NULL) {
            return line;
        }
        *end = 0;
        gap = strstr(line, "   ");
        if (gap && gap > line && *line != '{') {
            struct word *w = add_word(line, gap + strspn(gap, " "), page);
            char *s = line;
            int length = 0;
            if (w == NULL) {
                return line;
            }
            *gap = 0;
            while (letter(s[length])) {
                length++;
            }
            if (strncmp(line, "on ", 3) == 0) {
                s += 3;
                for (length = 0; letter(s[length]); length++) {
                }
                w->event = 1;
                w->name = name_number(s, length);
            } else if (length) {
                char *behind = s + length;
                w->name = name_number(s, length);
                if (*behind == '(' && strchr(behind, ')')) {
                    behind = strchr(behind, ')') + 1;
                }
                if (*behind == '.' && letter(behind[1])) {
                    w->of = w->name;
                    s = behind + 1;
                    for (length = 0; letter(s[length]); length++) {
                    }
                    w->name = name_number(s, length);
                }
            }
        }
        line = end + 1;
    }
    return line;
}

/* {page|word} in the index: the first line of that page that has the word is what we say about it. Reads up to an empty
   line and returns what follows, or NULL at the end. */
static int start;                      /* the first line of the page of the last link: the next one often leads there, too */
static int lines;                      /* those of the pages; behind them stand the ones from read_links() */

static char *read_links(char *index)
{
    if (lines == 0) {
        lines = word_count;
    }
    while (*index && !(index[0] == '=' && index[1] == ' ')) {
        if (index[0] == '\n' && index[1] == '\n') {
            return index + 1;
        }
        if (*index == '{') {
            char *bar = strchr(index, '|');
            char *end = strchr(index, '}');
            if (bar && end && bar < end) {
                int name = name_number(bar + 1, end - bar - 1);
                int found = 0;
                if (name < 0) {
                    return NULL;
                }
                name_known(name);
                if (start >= lines || strncmp(words[start].page, index + 1, bar - index - 1) != 0 || words[start].page[bar - index - 1]) {
                    char *page = NULL;
                    for (start = 0; start < lines; start++) {
                        if (words[start].page != page) {
                            page = words[start].page;
                            if (page[0] == index[1] && strncmp(page, index + 1, bar - index - 1) == 0 && page[bar - index - 1] == 0) {
                                break;
                            }
                        }
                    }
                }
                for (int i = start; i < lines && words[i].page == words[start].page && !found; i++) {
                    if (has_word(words[i].form, name_text(name))) {
                        found = 1;
                        if (words[i].name != name || words[i].event || words[i].of >= 0) {
                            struct word *w = add_word(words[i].form, words[i].meaning, words[i].page);
                            if (w == NULL) {
                                return NULL;
                            }
                            w->name = name;
                            w->event = 2;                  /* there is a line for it, but not one that begins with it */
                        }
                    }
                }
                index = end;
            }
        }
        index++;
    }
    return NULL;
}

/* Pages about mistakes, "= e_name Title", have a message of the compiler in their first line, with ... for what differs. */
static struct { char *page; char *message; } mistake_pages[MOST_MISTAKE_PAGES];
static int mistake_page_count;

static void read_mistake(char *line, char *page)
{
    if (mistake_page_count < MOST_MISTAKE_PAGES && strncmp(line, "Message: ", 9) == 0) {
        mistake_pages[mistake_page_count].page = page;
        mistake_pages[mistake_page_count++].message = line + 9;
        line[strcspn(line, "\n")] = 0;
    }
}

static int fits(const char *message, const char *form)
{
    while (*form) {
        const char *end = strstr(form, "...");
        int length = end ? end - form : strlen(form);
        const char *found = message;
        while (*found && strncmp(found, form, length) != 0) {
            found++;
        }
        if (length && *found == 0) {
            return 0;
        }
        message = found + length;
        form += end ? length + 3 : length;
    }
    return 1;
}

/* The page about a message of the compiler, or NULL. */
const char *mistake_page(const char *message)
{
    for (int i = 0; i < mistake_page_count; i++) {
        if (fits(message, mistake_pages[i].message)) {
            return mistake_pages[i].page;
        }
    }
    return NULL;
}

static char *lesson_text;
static int lesson_length;

/* The text of the page "lesson", or NULL. */
char *lesson(int *length)
{
    *length = lesson_length;
    return lesson_text;
}

/* Three quarters of the file are examples and explanations, which only the help window shows. What is needed here moves into
   a block of its own, because the compiler wants a lot of memory, and in a window of DESK there is not so much. */
static char *room_at;
static char *kept_forms;

/* A text that has moved already has the mark 1 and its new address where it stood. */
static char *moved(char *old)
{
    char *new = room_at;
    int length;
    if (*old == 1) {
        memcpy(&new, old + 1, sizeof(new));
        return new;
    }
    length = strlen(old) + 1;
    memcpy(new, old, length);
    room_at += length;
    *old = 1;
    memcpy(old + 1, &new, sizeof(new));
    return new;
}

static void keep_the_forms(char *text)
{
    int size = lesson_length + 1;
    char *page = NULL;
    for (int i = 0; i < lines; i++) {
        size += strlen(words[i].form) + strlen(words[i].meaning) + 2;
        if (words[i].page != page) {
            page = words[i].page;
            size += strlen(page) + 1;
        }
    }
    for (int i = 0; i < mistake_page_count; i++) {
        size += strlen(mistake_pages[i].page) + strlen(mistake_pages[i].message) + 2;
    }
    room_at = kept_forms = malloc(size);
    if (room_at == NULL) {
        return;                        /* then all of it stays */
    }
    for (int i = 0; i < word_count; i++) {
        words[i].form = moved(words[i].form);
        words[i].meaning = moved(words[i].meaning);
        words[i].page = moved(words[i].page);
    }
    for (int i = 0; i < mistake_page_count; i++) {
        mistake_pages[i].page = moved(mistake_pages[i].page);
        mistake_pages[i].message = moved(mistake_pages[i].message);
    }
    if (lesson_text) {
        memcpy(room_at, lesson_text, lesson_length);
        room_at[lesson_length] = 0;
        lesson_text = room_at;
    }
    free(text);
}

static int step;                       /* 0 nothing read yet, 1 pages, 2 the index, 3 done */
static char *at;
static char *whole;                    /* the file */
static char *index;

/* One page, or the file, or some of the index. */
static void work(void)
{
    if (step == 0) {
        names_start();
        for (int i = 0; i < sizeof(others) / sizeof(others[0]); i++) {
            name_known(name_number(others[i], strlen(others[i])));
        }
        at = whole = load(help_file);
        step = 1;
    } else if (step == 1) {
        char *next = at ? strchr(at, '\n') : NULL;
        while (next && !(at[0] == '=' && at[1] == ' ')) {
            at = next + 1;
            next = strchr(at, '\n');
        }
        if (next == NULL) {
            at = index;
            step = 2;
            return;
        }
        if (index == NULL) {
            index = next + 1;                              /* the first page */
        } else if (strncmp(at, "= lesson ", 9) == 0) {
            char *end = strstr(next, "\n= ");
            lesson_text = next + 1;
            lesson_length = end ? end - next : strlen(next + 1);
        } else if (strncmp(at, "= tide ", 7) != 0 && strncmp(at, "= keys ", 7) != 0
                   && strncmp(at, "= errors ", 9) != 0) {
            char *page = at + 2;
            int mistake = strncmp(page, "e_", 2) == 0;
            page[strcspn(page, " \n")] = 0;
            if (mistake) {
                int line = strcspn(next + 1, "\n");
                read_mistake(next + 1, page);
                next += line + 1;
            } else {
                next = read_forms(next + 1, page) - 1;
            }
        }
        at = next + 1;
    } else {
        at = at ? read_links(at) : NULL;
        if (at == NULL) {
            names_fixed();
            if (whole) {
                keep_the_forms(whole);
            }
            step = 3;
        }
    }
}

int words_some(void)
{
    if (step < 3) {
        work();
    }
    return step == 3;
}

/* Gives all memory back: a compiler is going to need it. Afterwards it is read again, while nobody types. */
void words_rest(void)
{
    free(words);
    free(kept_forms ? kept_forms : whole);
    words = NULL;
    kept_forms = NULL;
    whole = NULL;
    at = NULL;
    index = NULL;
    lesson_text = NULL;
    lesson_length = 0;
    word_count = 0;
    word_room = 0;
    lines = 0;
    start = 0;
    mistake_page_count = 0;
    step = 0;
    program_forget();
    scan_rest();
}

int words_load(void)
{
    while (!words_some()) {
    }
    return index != NULL;
}

struct word *word_for(int name)
{
    struct word *best = NULL;
    for (int i = 0; i < word_count; i++) {
        struct word *w = &words[i];
        if (w->name == name && w->of < 0 && w->event != 1 && (best == NULL || best->event == 2 && w->event == 0)) {
            best = w;
        }
    }
    return best;
}
