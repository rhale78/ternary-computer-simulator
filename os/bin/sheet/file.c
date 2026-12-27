/* file.c - the table as text. One line for each cell, in the order of reading:

       TERNSHEET 1
       WIDTH B 14
       A1 Rent
       B1 950
       B2 =SUM(B1:B1)

   The same text, kept in memory, is what Ctrl+Z goes back to. */
#include "sheet.h"

#define HEAD "TERNSHEET 1"

static char *made;
static int made_length;
static int made_room;
static int no_memory;

static void add(const char *text, int length)
{
    if (made_length + length >= made_room && !no_memory) {
        int room = 3 * (made_length + length) + 729;
        char *more = realloc(made, room);
        if (more == NULL) {
            no_memory = 1;
        } else {
            made = more;
            made_room = room;
        }
    }
    if (!no_memory) {
        memcpy(made + made_length, text, length);
        made_length += length;
    }
}

static void add_text(const char *text)
{
    add(text, strlen(text));
}

static void begin(void)
{
    made = NULL;
    made_length = made_room = no_memory = 0;
}

static int finish(char **text, int *length)
{
    add("", 1);
    if (no_memory) {
        free(made);
        return E_NOMEM;
    }
    *text = made;
    *length = made_length - 1;
    return 0;
}

int text_make(char **text, int *length)
{
    char name[9];
    char line[27];
    begin();
    add_text(HEAD "\n");
    for (int c = 0; c < COLS; c++) {
        if (widths[c] != USUAL_WIDTH) {
            cell_name(0, c, name);
            name[strlen(name) - 1] = 0;    /* without the 1 */
            sprintf(line, "WIDTH %s %d\n", name, widths[c]);
            add_text(line);
        }
    }
    for (int r = 0; r <= last_row; r++) {
        for (int c = 0; c <= last_col; c++) {
            struct cell *x = cell_at(r, c);
            if (x) {
                cell_name(r, c, name);
                add_text(name);
                add(" ", 1);
                add_text(x->text);
                add("\n", 1);
            }
        }
    }
    return finish(text, length);
}

/* WIDTH B 14 */
static int take_width(const char *line)
{
    char name[9];
    struct ref r;
    const char *p = name;
    int length = strcspn(line, " ");
    int width = atoi(line + length);
    if (length < 1 || length > 2 || width < NARROWEST || width > WIDEST) {
        return 0;
    }
    memcpy(name, line, length);
    strcpy(name + length, "1");
    if (!ref_read(&p, &r)) {
        return 0;
    }
    widths[r.col] = width;
    return 1;
}

int text_take(char *text)
{
    int number = 0;
    cells_clear();
    while (*text) {
        int length = strcspn(text, "\n");
        char *next = text + length + (text[length] == '\n');
        const char *p = text;
        struct ref r;
        int good;
        text[length] = 0;
        if (length && text[length - 1] == '\r') {
            text[--length] = 0;
        }
        number++;
        if (number == 1) {
            good = strcmp(text, HEAD) == 0;
        } else if (length == 0) {
            good = 1;
        } else if (strncmp(text, "WIDTH ", 6) == 0) {
            good = take_width(text + 6);
        } else {
            good = ref_read(&p, &r) && *p == ' ' && strlen(p + 1) <= MOST_TEXT;
            if (good && cell_set(r.row, r.col, p + 1) < 0) {
                cells_clear();
                return E_NOMEM;
            }
        }
        if (!good) {
            cells_clear();
            return number;
        }
        text = next;
    }
    return number ? 0 : 1;
}

/* --- CSV: the values, with commas between them --- */

int is_csv(const char *path)
{
    return stricmp(path_extension(path), ".CSV") == 0;
}

static void add_field(const char *text, int length)
{
    int quotes = length && (text[0] == ' ' || text[length - 1] == ' ');
    for (int i = 0; i < length; i++) {
        quotes = quotes || strchr(",;\t\"", text[i]) != NULL;
    }
    if (!quotes) {
        add(text, length);
        return;
    }
    add("\"", 1);
    for (int i = 0; i < length; i++) {
        add(text + i, 1);
        if (text[i] == '"') {
            add("\"", 1);
        }
    }
    add("\"", 1);
}

static int csv_make(char **text, int *length)
{
    begin();
    for (int r = 0; r <= last_row; r++) {
        int last = last_col;
        while (last > 0 && cell_at(r, last) == NULL) {
            last--;
        }
        for (int c = 0; c <= last; c++) {
            struct cell *x = cell_at(r, c);
            if (c) {
                add(",", 1);
            }
            if (x == NULL) {
                continue;
            }
            if (x->value.type == NUMBER && x->formula) {
                char number[27];
                number_text(x->value.n, -1, number);
                add_text(number);
            } else if (x->value.type == NUMBER) {
                add_text(x->text);         /* 007 and 1.50 stay what they are */
            } else if (x->value.type == TEXT) {
                add_field(x->value.text, x->value.length);
            } else if (x->value.type == ERROR) {
                add_text(error_name(x->value.error));
            }
        }
        add("\n", 1);
    }
    return finish(text, length);
}

/* Which character stands between the fields? The one that the first line has most of. */
static int separator(const char *text)
{
    static char kinds[] = ",;\t";
    int counts[3];
    int quoted = 0;
    int best = 0;
    memset(counts, 0, sizeof(counts));
    for (; *text && (*text != '\n' || quoted); text++) {
        char *kind = strchr(kinds, *text);
        quoted = *text == '"' ? !quoted : quoted;
        if (kind && !quoted) {
            counts[kind - kinds]++;
        }
    }
    for (int i = 1; i < 3; i++) {
        best = counts[i] > counts[best] ? i : best;
    }
    return kinds[best];
}

/* Returns 0, a line number when something does not fit into the table, or E_NOMEM. */
static int csv_take(char *text)
{
    static char field[MOST_TEXT + 1];
    int between = separator(text);
    int row = 0;
    int col = 0;
    cells_clear();
    while (*text) {
        int length = 1;                    /* field[0] is for an apostrophe */
        int quoted = *text == '"';
        char *start = field + 1;
        text += quoted;
        while (*text && (quoted || *text != between && *text != '\n')) {
            int c = *text++;
            if (quoted && c == '"') {
                if (*text != '"') {
                    quoted = 0;
                    continue;
                }
                text++;
            }
            if (c == '\r') {
                continue;
            }
            if (length > LONGEST) {
                cells_clear();
                return row + 1;
            }
            field[length++] = c == '\n' ? ' ' : c;         /* a cell has one line */
        }
        field[length] = 0;
        if (*start == '=' || *start == '\'') {
            *--start = '\'';               /* a text in a file from elsewhere does not begin to calculate */
        }
        if (*start && (row >= ROWS || col >= COLS)) {
            cells_clear();
            return row + 1;
        }
        if (*start && cell_set(row, col, start) < 0) {
            cells_clear();
            return E_NOMEM;
        }
        if (*text == '\n') {
            row++;
            col = 0;
            text++;
        } else if (*text) {
            col++;
            text++;
        }
    }
    return 0;
}

/* --- files --- */

int file_load(const char *path)
{
    struct dirent entry;
    FILE *f;
    char *text = NULL;
    int length = 0;
    int room = 0;
    int count = 1;
    int result;
    result = dos_stat(path, &entry);
    f = result < 0 ? NULL : fopen(path, "r");
    if (f == NULL) {
        return result < 0 ? result : errno;
    }
    while (count > 0) {
        if (length + 1 >= room) {
            char *more = realloc(text, room = 3 * room + 6561);
            if (more == NULL) {
                free(text);
                fclose(f);
                return E_NOMEM;
            }
            text = more;
        }
        count = fread(text + length, 1, room - length - 1, f);
        length += count;
    }
    result = ferror(f) ? errno : 0;
    fclose(f);
    text[length] = 0;
    if (result == 0 && strlen(text) != length) {
        result = 1;                        /* a 0 in it: this is no text */
    }
    if (result == 0) {
        result = is_csv(path) ? csv_take(text) : text_take(text);
    }
    free(text);
    return result;
}

int file_save(const char *path)
{
    char *text;
    int length;
    int handle;
    int written = 0;
    int result = is_csv(path) ? csv_make(&text, &length) : text_make(&text, &length);
    if (result < 0) {
        return result;
    }
    handle = result = dos_open(path, O_CREATE);
    while (result >= 0 && written < length) {
        result = dos_write(handle, text + written, length - written);
        result = result == 0 ? E_DISKFULL : result;
        written += result > 0 ? result : 0;
    }
    free(text);
    if (handle < 0) {
        return handle;
    }
    if (result < 0) {
        dos_discard(handle);               /* the old file stays */
        return result;
    }
    result = dos_close(handle);
    return result < 0 ? result : 0;
}
