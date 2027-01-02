/* line.c - typing a command. The shell reads single keys itself, because Tab needs to know about commands. */
#include "shell.h"

#define HISTORY   27
#define TYPEAHEAD 81

static char *history[HISTORY];             /* oldest first */
static int history_count;

static int typeahead[TYPEAHEAD];           /* keys that interrupted() found while looking for Ctrl+C */
static int typeahead_count;

/* The line on the screen. */
static char *line;
static int  size;
static int  length;
static int  at;                            /* the cursor, as an index in the line */
static int  cols = 80;                     /* size of the screen, or of the window we run in */
static int  rows = 25;
static int  start_col;
static int  start_row;                     /* may become negative when a long line scrolls the screen */
static int  drawn;                         /* how many characters are on the screen now */

/* Names that fit what was typed before Tab. */
static char **matches;
static int  match_count;
static int  match_room;
static int  match_now;                     /* the one that is shown, or -1 */
static int  word_start;

static int is_ctrl(int key, int letter)
{
    return KEY_CODE(key) == letter && HAS_CTRL(key) && !HAS_ALT(key);
}

int is_ctrl_c(int key)
{
    return is_ctrl(key, 'C');
}

int interrupted(void)
{
    int key;
    if (!interactive) {
        return 0;                          /* the system ends us by itself, and the keys belong to somebody else */
    }
    /* 2026-12-31: keys that found no room here were lost. They wait in the system now, until the line that is ahead of them has run.
       Ctrl+C behind more than 81 keys is then seen only after that. */
    if (typeahead_count == TYPEAHEAD) {
        return 0;
    }
    key = dos_readkey(0);
    if (key <= 0) {
        return 0;
    }
    if (is_ctrl_c(key)) {
        typeahead_count = 0;
        puts("^C");
        broken = 1;
        return 1;
    }
    typeahead[typeahead_count++] = key;
    return 0;
}

static int next_key(void)
{
    int key;
    if (typeahead_count == 0) {
        return dos_readkey(1);
    }
    key = typeahead[0];
    typeahead_count--;
    memmove(typeahead, typeahead + 1, typeahead_count * sizeof(int));
    return key;
}

/* --- drawing --- */

static void place_cursor(void)
{
    int cell = start_col + at;
    dos_gotoxy(cell % cols, start_row + cell / cols);
}

/* Writes the line again from character `from` on, and blanks over what an earlier, longer line left behind. */
static void draw(int from)
{
    static char blanks[] = "                           ";
    int end = (drawn > length ? drawn : length) + 1;        /* one more, so the cursor has a cell to stand on */
    int cell = start_col + from;
    int last_row = start_row + (start_col + end - 1) / cols;
    dos_gotoxy(cell % cols, start_row + cell / cols);
    dos_write(1, line + from, length - from);
    for (int left = end - length; left > 0; left -= 27) {
        dos_write(1, blanks, left < 27 ? left : 27);
    }
    if (last_row > rows - 1) {
        start_row -= last_row - (rows - 1);        /* the screen has scrolled by this much */
    }
    drawn = length;
    place_cursor();
}

static void replace_line(const char *text)
{
    strlcpy(line, text, size);
    length = strlen(line);
    at = length;
    draw(0);
}

/* --- editing --- */

static void insert(const char *text, int count)
{
    if (length + count >= size) {
        return;
    }
    memmove(line + at + count, line + at, length - at + 1);
    memcpy(line + at, text, count);
    length += count;
    at += count;
}

static void erase(int from, int count)
{
    memmove(line + from, line + from + count, length - from - count + 1);
    length -= count;
    at = from;
}

/* Where Ctrl+Left and Ctrl+Right go. */
static int word_left(void)
{
    int i = at;
    while (i > 0 && line[i - 1] == ' ') {
        i--;
    }
    while (i > 0 && line[i - 1] != ' ') {
        i--;
    }
    return i;
}

static int word_right(void)
{
    int i = at;
    while (i < length && line[i] != ' ') {
        i++;
    }
    while (i < length && line[i] == ' ') {
        i++;
    }
    return i;
}

/* --- history --- */

static void remember(const char *text)
{
    if (*skip_blanks(text) == 0 || history_count && strcmp(history[history_count - 1], text) == 0) {
        return;
    }
    if (history_count == HISTORY) {
        free(history[0]);
        history_count--;
        memmove(history, history + 1, history_count * sizeof(char *));
    }
    history[history_count] = strdup(text);
    if (history[history_count]) {
        history_count++;
    }
}

/* --- Tab completion --- */

static void forget_matches(void)
{
    while (match_count > 0) {
        free(matches[--match_count]);
    }
    match_now = -1;
}

static void add_match(const char *text)
{
    for (int i = 0; i < match_count; i++) {
        if (stricmp(matches[i], text) == 0) {
            return;
        }
    }
    if (match_count == match_room) {
        char **larger = realloc(matches, (match_room + 81) * sizeof(char *));
        if (larger == NULL) {
            return;
        }
        matches = larger;
        match_room += 81;
    }
    matches[match_count] = strdup(text);
    if (matches[match_count]) {
        match_count++;
    }
}

/* Programs in one folder: "ED" finds EDIT.EXE and offers EDIT. */
static void match_programs(struct find *f, const char *folder, const char *typed)
{
    static char *kinds[] = { "*.EXE", "*.BAT" };
    char pattern[PATH_MAX];
    int count = strlen(typed);
    for (int i = 0; i < 2; i++) {
        path_join(pattern, folder, kinds[i]);
        for (int ok = find_first(f, pattern); ok > 0; ok = find_next(f)) {
            if (strnicmp(f->name, typed, count) == 0) {
                *path_extension(f->name) = 0;
                add_match(f->name);
            }
        }
    }
}

static void match_commands(struct find *f, const char *typed)
{
    struct builtin *b;
    char folder[PATH_MAX];
    char *path = getenv("PATH");
    for (b = builtins; b->name; b++) {
        if (strnicmp(b->name, typed, strlen(typed)) == 0) {
            add_match(b->name);
        }
    }
    match_programs(f, "", typed);
    while (path && *path) {
        int count = strcspn(path, ";");
        strlcpy(folder, path, count + 1);
        match_programs(f, folder, typed);
        path += count + (path[count] == ';');
    }
}

static void match_files(struct find *f, const char *typed, int only_folders)
{
    char pattern[PATH_MAX];
    strlcpy(pattern, typed, PATH_MAX - 1);
    strcat(pattern, "*");
    for (int ok = find_first(f, pattern); ok > 0; ok = find_next(f)) {
        /* Join by hand: the folder must stay as it was typed. */
        if (!only_folders || __trit(f->entry.attr, 0) == 1) {
            path_folder(typed, pattern);
            strlcat(pattern, f->name, PATH_MAX);
            add_match(pattern);
        }
    }
}

static int compare_names(const void *a, const void *b)
{
    return stricmp(*(char **)a, *(char **)b);
}

static void find_matches(void)
{
    char typed[PATH_MAX];
    struct find *f = malloc(sizeof(struct find));
    int first_word;
    int count;
    int before;
    if (f == NULL) {
        return;
    }
    word_start = at;
    while (word_start > 0 && !strchr(" <>|&\"+=,;", line[word_start - 1])) {
        word_start--;
    }
    count = at - word_start;
    strlcpy(typed, line + word_start, count + 1 < PATH_MAX ? count + 1 : PATH_MAX);
    before = word_start;
    while (before > 0 && line[before - 1] == ' ') {
        before--;
    }
    first_word = before == 0 || line[before - 1] == '|' || line[before - 1] == '&';
    if (first_word && path_name(typed) == typed) {
        match_commands(f, typed);
    }
    if (!first_word || match_count == 0) {
        char *command = skip_blanks(line);
        int only_folders = strnicmp(command, "CD ", 3) == 0 || strnicmp(command, "RD ", 3) == 0;
        match_files(f, typed, only_folders);
    }
    free(f);
    qsort(matches, match_count, sizeof(char *), compare_names);
}

/* The first Tab looks for names, the next ones go through them; Shift+Tab goes back. */
static void complete(int backwards)
{
    if (match_count == 0) {
        find_matches();
        match_now = backwards ? 0 : -1;
    }
    if (match_count == 0) {
        dos_write(1, "\a", 1);
        return;
    }
    match_now += backwards ? -1 : 1;
    if (match_now < 0) {
        match_now = match_count - 1;
    } else if (match_now >= match_count) {
        match_now = 0;
    }
    erase(word_start, at - word_start);
    insert(matches[match_now], strlen(matches[match_now]));
    draw(word_start);
}

/* --- the whole --- */

static void start_line(void)
{
    struct coninfo info;
    dos_consize(&info);
    cols = info.cols;
    rows = info.rows;
    start_col = info.col;
    start_row = info.row;
    line[0] = 0;
    length = 0;
    at = 0;
    drawn = 0;
}

/* A program in the background may have written to the screen since the last key, or the window has another width.
   Then the cursor is not where we
   left it, and the prompt and the line are written again below that output. */
static void come_back(void)
{
    struct coninfo info;
    int cell = start_col + at;
    int row = start_row + cell / cols;
    dos_consize(&info);
    if (info.cols == cols && (row < 0 || info.row == row && info.col == cell % cols)) {
        rows = info.rows;
        return;
    }
    cols = info.cols;
    rows = info.rows;
    if (info.col > 0) {
        dos_write(1, "\n", 1);
    }
    show_prompt();
    fflush(stdout);
    dos_consize(&info);
    start_col = info.col;
    start_row = info.row;
    drawn = 0;
    draw(0);
}

/* Reads from a file or a pipe instead of the keyboard. */
static int read_plain(void)
{
    if (fgets(line, size, stdin) == NULL) {
        return 0;
    }
    line[strcspn(line, "\r\n")] = 0;
    if (!shown_there) {
        puts(line);
    }
    return 1;
}

static void type_character(int c)
{
    char one = c;
    int at_end = at == length;
    insert(&one, 1);
    if (at_end && (start_col + length) % cols != 0) {
        dos_write(1, &one, 1);             /* the usual case, and the fast one */
        drawn = length;
    } else {
        draw(at - 1);
    }
}

static int history_at;

/* Handles one key. Returns 0 when the line is finished. */
static int handle_key(int key)
{
    int c = KEY_CHAR(key);
    int from;
    int code = KEY_CODE(key);
    if (code == KEY_TAB) {
        complete(HAS_SHIFT(key));
        return 1;
    }
    forget_matches();
    if (is_ctrl(key, 'C')) {
        at = length;
        place_cursor();
        dos_write(1, "^C\n", 3);
        line[0] = 0;
        return 0;
    }
    switch (code) {
    case KEY_ENTER:
        at = length;
        place_cursor();
        dos_write(1, "\n", 1);
        return 0;
    case KEY_LEFT:
        at = HAS_CTRL(key) ? word_left() : at > 0 ? at - 1 : 0;
        place_cursor();
        break;
    case KEY_RIGHT:
        at = HAS_CTRL(key) ? word_right() : at < length ? at + 1 : length;
        place_cursor();
        break;
    case KEY_HOME:
        at = 0;
        place_cursor();
        break;
    case KEY_END:
        at = length;
        place_cursor();
        break;
    case KEY_BACKSPACE:
        if (at > 0) {
            from = HAS_CTRL(key) ? word_left() : at - 1;
            erase(from, at - from);
            draw(from);
        }
        break;
    case KEY_DEL:
        if (at < length) {
            erase(at, 1);
            draw(at);
        }
        break;
    case KEY_ESC:
        replace_line("");
        break;
    case KEY_UP:
        if (history_at > 0) {
            replace_line(history[--history_at]);
        }
        break;
    case KEY_DOWN:
        if (history_at < history_count) {
            history_at++;
            replace_line(history_at < history_count ? history[history_at] : "");
        }
        break;
    case KEY_F1 + 2:                       /* F3 brings the last line back, as in DOS */
        if (history_count) {
            replace_line(history[history_count - 1]);
        }
        break;
    default:
        if (isprint(c) && !(HAS_CTRL(key) && !HAS_ALT(key))) {
            type_character(c);
        }
    }
    return 1;
}

int read_line(char *to, int room)
{
    int key;
    line = to;
    size = room;
    fflush(stdout);
    if (!isatty(stdin->handle)) {
        return read_plain();
    }
    start_line();
    history_at = history_count;
    do {
        key = next_key();
        if (key < 0) {
            return 0;
        }
        come_back();
    } while (handle_key(key));
    remember(line);
    return 1;
}
