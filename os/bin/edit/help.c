/* help.c - the help pages. They are plain text in C:\HELP\EDIT.HLP:

       = name Title            begins a page
       {name|words}            a link to another page

   The first page is the table of contents. */
#include "edit.h"

#define MOST_LINKS 243
#define MOST_BACK  20

struct link { int line; int col; int width; char page[16]; };

static struct link links[MOST_LINKS];
static int link_count;
static int link_at;
static int line_count;
static int box_col;
static int box_row;
static int box_width;                  /* 80 and 23, less in a small window */
static int box_height;
static int shown;                      /* lines inside the box */
static int inside;                     /* the last line was too long for the box: the next one goes on with it */

/* The text behind the line "= name", or NULL. The title goes to `title`. */
static char *find_page(char *text, const char *name, char *title, int size)
{
    int length = strlen(name);
    while (*text) {
        if (text[0] == '=' && text[1] == ' ' && strncmp(text + 2, name, length) == 0 && text[2 + length] == ' ') {
            char *from = text + 3 + length;
            while (*from && *from != '\n' && size > 1) {
                *title++ = *from++;
                size--;
            }
            *title = 0;
            return strchr(from, '\n') ? strchr(from, '\n') + 1 : from;
        }
        text = strchr(text, '\n');
        if (text == NULL) {
            break;
        }
        text++;
    }
    return NULL;
}

static int page_ends(const char *line)
{
    return *line == 0 || !inside && line[0] == '=' && line[1] == ' ';
}

/* The width of the word or link here, as it is shown. */
static int word_width(const char *s)
{
    int width = 0;
    while (*s && *s != '\n' && *s != ' ') {
        if (*s == '{' && strchr(s, '|') && strchr(s, '|') < strchr(s, '}')) {
            const char *bar = strchr(s, '|');
            s = strchr(s, '}') + 1;
            width += s - bar - 2;
        } else {
            width++;
            s++;
        }
    }
    return width;
}

/* Paints one line, or only looks for its links when row is negative. Returns the start of the next line, which may be
   the rest of this one. */
static char *help_line(char *s, int line, int row)
{
    static int a;
    int col = 0;
    if (!inside) {
        a = attr[C_DIALOG];
        if (*s == '#') {               /* a heading */
            a = attr[C_DIALOG_KEY];
            s += s[1] == ' ' ? 2 : 1;
        }
    }
    inside = 0;
    while (*s && *s != '\n') {
        if (col && s[-1] == ' ' && *s != ' ' && col + word_width(s) > box_width - 3) {
            inside = 1;
            return s;
        }
        if (*s == '{' && strchr(s, '|') && strchr(s, '|') < strchr(s, '}')) {
            char *bar = strchr(s, '|');
            char *end = strchr(s, '}');
            int width = end - bar - 1;
            if (row < 0) {
                if (link_count < MOST_LINKS) {
                    struct link *l = &links[link_count++];
                    strlcpy(l->page, s + 1, bar - s < 16 ? bar - s : 16);
                    l->line = line;
                    l->col = col;
                    l->width = width;
                }
            } else {
                int on = link_at < link_count && links[link_at].line == line && links[link_at].col == col;
                for (int i = 0; i < width && col + i < box_width - 3; i++) {
                    con_put(box_col + 2 + col + i, row, bar[1 + i], attr[on ? C_MENU_ON : C_DIALOG] + (on ? 0 : STYLE_UNDERLINE));
                }
            }
            col += width;
            s = end + 1;
        } else {
            if (row >= 0 && col < box_width - 3) {
                con_put(box_col + 2 + col, row, *s, a);
            }
            col++;
            s++;
        }
    }
    return *s ? s + 1 : s;
}

static void scan_page(char *page)
{
    link_count = 0;
    link_at = 0;
    line_count = 0;
    inside = 0;
    while (!page_ends(page)) {
        page = help_line(page, line_count++, -1);
    }
}

static void paint_page(char *page, int top)
{
    int row = 0;
    inside = 0;
    for (int i = 0; i < top && !page_ends(page); i++) {
        page = help_line(page, i, -2);
    }
    while (row < shown) {
        con_fill(box_col + 1, box_row + 1 + row, box_width - 2, 1, ' ', attr[C_DIALOG]);
        if (!page_ends(page)) {
            page = help_line(page, top + row, box_row + 1 + row);
        }
        row++;
    }
    if (top + shown < line_count) {
        con_text(box_col + box_width - 10, box_row + box_height - 1, " more \u{2193} ", attr[C_DIALOG]);
    } else {
        con_fill(box_col + box_width - 10, box_row + box_height - 1, 8, 1, '\u{2500}', attr[C_DIALOG]);
    }
}

/* Reads the whole file; it is small. */
static char *load_help(void)
{
    struct dirent entry;
    char *text;
    int handle;
    int count;
    int length = 0;
    int result = dos_stat(help_file, &entry);
    if (result < 0) {
        complain(help_file, result);
        return NULL;
    }
    text = malloc(entry.size + 1);
    if (text == NULL) {
        complain(help_file, E_NOMEM);
        return NULL;
    }
    handle = dos_open(help_file, O_READ);
    while (handle >= 0 && length < entry.size && (count = dos_read(handle, text + length, entry.size - length)) > 0) {
        length += count;
    }
    dos_close(handle);
    text[length] = 0;
    return text;
}

static int link_under(int col, int row, int top)
{
    int line = row - box_row - 1 + top;
    col -= box_col + 2;
    for (int i = 0; i < link_count; i++) {
        if (links[i].line == line && col >= links[i].col && col < links[i].col + links[i].width) {
            return i;
        }
    }
    return -1;
}

/* Shows pages until Esc. */
static void read_pages(char *text, const char *first)
{
    char names[MOST_BACK][16];         /* the way back */
    int depth = 0;
    int top = 0;
    char title[60];
    char *page = NULL;
    strlcpy(names[0], first, 16);
    for (;;) {
        struct event e;
        int follow = -1;
        int most;
        if (page == NULL) {
            page = find_page(text, names[depth], title, sizeof(title));
            if (page == NULL) {
                return;
            }
            scan_page(page);
            top = 0;
            con_box(box_col, box_row, box_width, box_height, BOX_SINGLE, attr[C_DIALOG]);
            con_printf(box_col + 3, box_row, attr[C_DIALOG], " %.*s ", box_width - 8, title);
        }
        most = line_count > shown ? line_count - shown : 0;
        if (top > most) {
            top = most;
        }
        if (top < 0) {
            top = 0;
        }
        paint_page(page, top);
        next_event(&e);
        if (e.kind == E_WHEEL) {
            top += 3 * e.wheel;
        } else if (e.kind == E_DOWN || e.kind == E_DOUBLE) {
            if (e.col < box_col || e.col >= box_col + box_width) {
                return;
            }
            follow = link_under(e.col, e.row, top);
        } else if (e.kind == E_KEY) {
            int code = e.code;
            if (most == 0 && (code == KEY_UP || code == KEY_DOWN) && link_count) {
                code = KEY_TAB;
                e.shift = e.code == KEY_UP;
            }
            switch (code) {
            case KEY_ESC:
                return;
            case KEY_TAB:
            case KEY_LEFT:
            case KEY_RIGHT:
                if (link_count) {
                    int back = code == KEY_LEFT || code == KEY_TAB && e.shift;
                    link_at = (link_at + (back ? link_count - 1 : 1)) % link_count;
                    if (links[link_at].line < top || links[link_at].line >= top + shown) {
                        top = links[link_at].line - shown / 2;
                    }
                }
                break;
            case KEY_UP:
                top--;
                break;
            case KEY_DOWN:
                top++;
                break;
            case KEY_PGUP:
                top -= shown - 1;
                break;
            case KEY_PGDN:
            case KEY_SPACE:
                top += shown - 1;
                break;
            case KEY_HOME:
                top = 0;
                break;
            case KEY_END:
                top = most;
                break;
            case KEY_ENTER:
                follow = link_count ? link_at : -1;
                break;
            case KEY_BACKSPACE:
                if (depth > 0) {
                    depth--;
                    page = NULL;
                }
                break;
            }
        }
        if (follow >= 0) {
            if (depth == MOST_BACK - 1) {
                memmove(names[0], names[1], (MOST_BACK - 1) * 16);
                depth--;
            }
            strcpy(names[++depth], links[follow].page);
            page = NULL;
        }
    }
}

void help(const char *page)
{
    char *text = load_help();
    if (text == NULL) {
        return;
    }
    con_cursor(0, 0, CURSOR_HIDDEN);
    box_width = seen_cols < 80 ? seen_cols : 80;
    box_height = seen_rows < 23 ? seen_rows : 23;
    shown = box_height - 2;
    status("Tab next link   Enter follow   Backspace back   PgUp PgDn   Esc close");
    open_box(box_width, box_height, NULL, &box_col, &box_row);
    read_pages(text, page);
    uncover();
    status("");
    free(text);
}

int help_lookup(const char *word, char *page)
{
    char *text = load_help();
    char *at = text;
    int length = strlen(word);
    int found = 0;
    while (at && !found && (at = strchr(at, '|')) != NULL) {
        at++;
        if (strncmp(at, word, length) == 0 && at[length] == '}') {
            char *start = at - 1;
            while (start[-1] != '{') {
                start--;
            }
            strlcpy(page, start, at - start < 16 ? at - start : 16);
            found = 1;
        }
    }
    free(text);
    return found;
}

/* --- the word at the cursor --- */

/* Does the line mention the word, with nothing before or after it that belongs to a name? */
static int mentions(char *line, const char *word)
{
    char *at = line;
    int length = strlen(word);
    while ((at = strstr(at, word)) != NULL) {
        if ((at == line || !syntax_word(at[-1])) && !syntax_word(at[length])) {
            return 1;
        }
        at++;
    }
    return 0;
}

void help_word(void)
{
    struct find f;
    char word[32];
    char line[240];
    char text[600];
    char title[60];
    int from;
    int to;
    int lines = 0;
    int ok;
    word_at(view->cursor, &from, &to);
    if (from == to || to - from > 31) {
        help("contents");
        return;
    }
    word[text_copy(view->doc->text, from, word, to - from)] = 0;
    text[0] = 0;
    status("Looking through C:\\LIB ...");
    for (ok = find_first(&f, "C:\\LIB\\*.H"); ok > 0 && lines < 7; ok = find_next(&f)) {
        FILE *file = fopen(f.path, "r");
        while (file && lines < 7 && fgets(line, sizeof(line), file)) {
            if (mentions(line, word)) {
                line[strcspn(line, "\n")] = 0;
                snprintf(text + strlen(text), sizeof(text) - strlen(text), "%-9s %.60s\n", f.name, line);
                lines++;
            }
        }
        if (file) {
            fclose(file);
        }
    }
    status("");
    snprintf(title, sizeof(title), "%s", word);
    if (lines == 0) {
        strcpy(text, "The header files in C:\\LIB do not mention this word.");
    }
    if (message(title, text, "&OK|&Help") == 1) {
        help("contents");
    }
}
