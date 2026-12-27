/* SHEET - a table that calculates.   SHEET [name]    SHEET from to  (converts .SHT and .CSV without a screen) */
#include "sheet.h"
#include <conio.h>

#define TOP    3                           /* the row of the screen with the first row of the table */
#define MARGIN 5                           /* the column behind the row numbers */

#define BACK    ATTR(GREY, BLACK)
#define TITLE   ATTR(BLACK, CYAN)
#define HEADS   ATTR(BLACK, GREY)
#define HERE    ATTR(BLACK, YELLOW)
#define BLOCK   ATTR(WHITE, DARKBLUE)
#define NUMBERS ATTR(LIGHTGREEN, BLACK)
#define TEXTS   ATTR(CREAM, BLACK)
#define WRONG   ATTR(PINK, BLACK)
#define ENTRY   ATTR(WHITE, BLACK)
#define ALARM   ATTR(WHITE, RED)

static char path[PATH_MAX];
static int changed;
static int row, col;                       /* the cell with the cursor */
static int from_row, from_col;             /* the other corner of the block */
static int top, left;                      /* the first cell on the screen */
static char note[81];
static int alarm;

static char *old_text;                     /* the table before the last change */
static int old_changed;

struct copy { int row, col, rows, cols; char **text; };
static struct copy copied;

/* --- the screen --- */

static void say(const char *text, int is_problem)
{
    strlcpy(note, text, sizeof(note));
    alarm = is_problem;
}

static void problem(const char *what, int error)
{
    snprintf(note, sizeof(note), " %.50s: %s", what, strerror(error));
    alarm = 1;
}

/* What a cell shows in `width` characters. Numbers stand on the right; one that is too long loses places behind the point
   first, and if it still does not fit, it is not shown at all: half a number is a wrong one. */
static void cell_text(const struct cell *c, int width, char *to)
{
    char number[30];
    int length;
    if (c->value.type == TEXT) {
        length = c->value.length < width ? c->value.length : width;
        memcpy(to, c->value.text, length);
        to[length] = 0;
        return;
    }
    if (c->value.type == ERROR) {
        snprintf(to, width + 1, "%*s", width - 1, error_name(c->value.error));
        return;
    }
    number_text(c->value.n, -1, number);
    if (strlen(number) > width - 1) {
        char *point = strchr(number, '.');
        int places = point ? width - 2 - (point - number) : -1;
        if (places < 0 && point && point - number <= width - 1) {
            places = 0;
        }
        if (places < 0) {
            memset(to, '#', width - 1);
            to[width - 1] = 0;
            return;
        }
        number_text(c->value.n, places, number);
        if (strlen(number) > width - 1) {  /* 99.99 became 100.0 */
            memset(to, '#', width - 1);
            to[width - 1] = 0;
            return;
        }
    }
    sprintf(to, "%*s", width - 1, number);
}

static int in_block(int r, int c)
{
    return (r <=> row) * (r <=> from_row) <= 0 && (c <=> col) * (c <=> from_col) <= 0;
}

static void draw_row(int y, int r)
{
    int x = MARGIN;
    int spill = 0;                         /* what a long text still has to say in the empty cells beside it */
    const char *rest = NULL;
    con_printf(0, y, HEADS, "%4d ", r + 1);
    con_field(MARGIN, y, con.cols - MARGIN, "", BACK);
    for (int c = left; c < COLS && x < con.cols; c++) {
        char text[WIDEST + 1];
        struct cell *cell = cell_at(r, c);
        int width = x + widths[c] > con.cols ? con.cols - x : widths[c];
        int color = r == row && c == col ? HERE : in_block(r, c) ? BLOCK : 0;
        text[0] = 0;
        if (cell) {
            cell_text(cell, widths[c], text);
            spill = 0;
            if (cell->value.type == TEXT && cell->value.length > widths[c]) {
                rest = cell->value.text + widths[c];
                spill = cell->value.length - widths[c];
            }
            color = color ? color : cell->value.type == TEXT ? TEXTS : cell->value.type == ERROR ? WRONG : NUMBERS;
        } else if (spill > 0) {
            int length = spill < width ? spill : width;
            memcpy(text, rest, length);
            text[length] = 0;
            rest += length;
            spill -= length;
            color = color ? color : TEXTS;
        }
        con_field(x, y, width, text, color ? color : BACK);
        x += widths[c];
    }
}

/* The sum of the block, for a quick look. */
static void draw_note(void)
{
    char text[81];
    char formula[30];
    char a[9];
    char b[9];
    text[0] = 0;
    if (note[0]) {
        con_field(0, con.rows - 2, con.cols, note, alarm ? ALARM : BACK);
        return;
    }
    if (row != from_row || col != from_col) {
        struct value sum;
        char number[30];
        cell_name(from_row, from_col, a);
        cell_name(row, col, b);
        sprintf(formula, "=SUM(%s:%s)", a, b);
        formula_value(formula, &sum);
        if (sum.type == NUMBER) {
            number_text(sum.n, -1, number);
        } else {
            strcpy(number, error_name(sum.error));
        }
        snprintf(text, sizeof(text), " %s:%s   sum %s", a, b, number);
    } else if (circles) {
        cell_name(circle_row, circle_col, a);
        snprintf(text, sizeof(text), " %s needs its own result: a circle", a);
        con_field(0, con.rows - 2, con.cols, text, ALARM);
        return;
    }
    con_field(0, con.rows - 2, con.cols, text, BACK);
}

static int rows_shown(void)
{
    return con.rows - TOP - 2;
}

static void follow_cursor(void)
{
    int x;
    int c;
    top = row < top ? row : row >= top + rows_shown() ? row - rows_shown() + 1 : top;
    left = col < left ? col : left;
    do {                                   /* until the cell with the cursor is on the screen as a whole */
        x = MARGIN;
        for (c = left; c <= col; c++) {
            x += widths[c];
        }
    } while (x > con.cols && left < col && ++left);
}

static void draw(void)
{
    char name[9];
    char title[162];
    struct cell *here = cell_at(row, col);
    int x = MARGIN;
    dos_coninfo(&con);                     /* a window may have another size now */
    follow_cursor();
    snprintf(title, sizeof(title), " SHEET  %s%s", path[0] ? path : "no name yet", changed ? "  (changed)" : "");
    con_field(0, 0, con.cols, title, TITLE);
    cell_name(row, col, name);
    con_field(0, 1, con.cols, "", ENTRY);
    con_printf(1, 1, ENTRY, "%-7s%s", name, here ? here->text : "");
    con_field(0, 2, con.cols, "", HEADS);
    for (int c = left; c < COLS && x < con.cols; c++) {
        cell_name(0, c, name);
        name[strlen(name) - 1] = 0;
        con_text(x + (widths[c] - 1) / 2, 2, name, c == col ? HERE : HEADS);
        x += widths[c];
    }
    for (int i = 0; i < rows_shown(); i++) {
        if (top + i < ROWS) {
            draw_row(TOP + i, top + i);
        } else {
            con_field(0, TOP + i, con.cols, "", BACK);
        }
    }
    draw_note();
    con_field(0, con.rows - 1, con.cols,
              " F1 Help  F2 Edit  F3 Open  F5 Go to  F7 New row  F8 Del row  ^S Save  ^Q Quit", TITLE);
    con_cursor(0, 0, CURSOR_HIDDEN);
}

/* Asks for a line of text in the row above the table. */
static int ask(const char *question, char *text, int size)
{
    int at;
    int result;
    con_field(0, 1, con.cols, "", ENTRY);
    at = con_text(1, 1, question, ENTRY) + 1;
    result = con_ask(at, 1, con.cols - at - 1, text, size, ENTRY);
    dos_cursor(CURSOR_HIDDEN);
    return result;
}

/* --- changes, and the way back --- */

/* Keeps the table as it is now. Without memory for that the change goes on, but there is no way back. */
static void before_change(void)
{
    int length;
    free(old_text);
    old_text = NULL;
    old_changed = changed;
    if (text_make(&old_text, &length) < 0) {
        old_text = NULL;
        say(" Not enough memory for Undo", 1);
    }
    changed = 1;
}

static void undo(void)
{
    char *now;
    int length;
    int now_changed = changed;
    if (old_text == NULL) {
        say(" There is nothing to undo", 0);
        return;
    }
    if (text_make(&now, &length) < 0) {
        problem("Undo", E_NOMEM);
        return;
    }
    text_take(old_text);
    free(old_text);
    old_text = now;
    changed = old_changed;
    old_changed = now_changed;
    calculate();
    say(" As it was before. Ctrl+Z again takes that back", 0);
}

static void set(int r, int c, const char *text)
{
    if (cell_set(r, c, text) < 0) {
        problem("The cell", E_NOMEM);
    }
}

/* Types into a cell. `first` is the key that began it, or 0 to change what is there. */
static void enter(int first)
{
    char text[MOST_TEXT + 1];
    char name[9];
    struct cell *here = cell_at(row, col);
    text[0] = first;
    text[first != 0] = 0;
    if (!first && here) {
        strcpy(text, here->text);
    }
    cell_name(row, col, name);
    for (;;) {
        int wrong;
        if (!ask(name, text, LONGEST > strlen(text) ? LONGEST + 1 : MOST_TEXT + 1)) {
            return;
        }
        wrong = formula_check(text);
        if (wrong < 0) {
            break;
        }
        snprintf(note, sizeof(note), text[wrong] ? " This formula cannot be read from here on: %.30s" : " The end of this formula is missing",
                 text + wrong);
        alarm = 1;
        draw_note();
        note[0] = 0;
    }
    before_change();
    set(row, col, text);
    calculate();
    row += row < ROWS - 1;
}

static void block(int *r, int *c, int *rows, int *cols)
{
    *r = row < from_row ? row : from_row;
    *c = col < from_col ? col : from_col;
    *rows = row + from_row - 2 * *r + 1;
    *cols = col + from_col - 2 * *c + 1;
}

static void clear_block(void)
{
    int r, c, rows, cols;
    block(&r, &c, &rows, &cols);
    before_change();
    for (int i = 0; i < rows; i++) {
        for (int k = 0; k < cols; k++) {
            set(r + i, c + k, "");
        }
    }
    calculate();
}

static void copy_block(void)
{
    int r, c, rows, cols;
    for (int i = 0; copied.text && i < copied.rows * copied.cols; i++) {
        free(copied.text[i]);
    }
    free(copied.text);
    block(&r, &c, &rows, &cols);
    copied.row = r;
    copied.col = c;
    copied.rows = r + rows - 1 > last_row ? last_row - r + 1 : rows;       /* below there is nothing to copy */
    copied.cols = cols;
    copied.rows = copied.rows < 1 ? 1 : copied.rows;
    copied.text = calloc(copied.rows * cols, sizeof(char *));
    for (int i = 0; copied.text && i < copied.rows; i++) {
        for (int k = 0; k < cols; k++) {
            struct cell *x = cell_at(r + i, c + k);
            if (x) {
                copied.text[i * cols + k] = strdup(x->text);
                if (copied.text[i * cols + k] == NULL) {
                    problem("Copy", E_NOMEM);
                    return;
                }
            }
        }
    }
    say(copied.text ? " Copied. Ctrl+V puts it where the cursor is" : " Not enough memory to copy", copied.text == NULL);
}

/* A block that was copied goes to the cursor. A single cell fills the whole block that is chosen. */
static void paste(void)
{
    char text[MOST_TEXT + 1];
    int r, c, rows, cols;
    int lost = 0;
    if (copied.text == NULL) {
        say(" Nothing has been copied", 0);
        return;
    }
    block(&r, &c, &rows, &cols);
    before_change();
    if (copied.rows * copied.cols > 1) {
        rows = copied.rows;
        cols = copied.cols;
    }
    for (int i = 0; i < rows; i++) {
        for (int k = 0; k < cols; k++) {
            char *source = copied.text[i % copied.rows * copied.cols + k % copied.cols];
            int down = r + i - copied.row - i % copied.rows;
            int right = c + k - copied.col - k % copied.cols;
            if (r + i >= ROWS || c + k >= COLS) {
                lost += source != NULL;
                continue;
            }
            if (source && refs_move(source, text, down, right) < 0) {
                lost++;
                continue;
            }
            set(r + i, c + k, source ? text : "");
        }
    }
    calculate();
    if (lost) {
        say(" Some cells found no place at the end of the table. Ctrl+Z takes it back", 1);
    }
}

static void insert_or_delete(int insert)
{
    int result;
    before_change();
    result = insert ? row_insert(row) : row_delete(row);
    calculate();
    if (result < 0) {
        undo();
        say(insert && result == E_INVALID ? " The last row is in use" : " Not enough memory", 1);
    }
}

static void set_width(int by)
{
    int width = widths[col] + by;
    if (width >= NARROWEST && width <= WIDEST) {
        widths[col] = width;
        changed = 1;
    }
}

/* --- files --- */

static void report_load(const char *name, int result)
{
    if (result > 0) {
        snprintf(note, sizeof(note), " %.40s: line %d is no part of a table of SHEET", name, result);
        alarm = 1;
    } else {
        problem(name, result);
    }
}

/* Returns 1 when the table is on the disk. */
static int save(int ask_name)
{
    char name[PATH_MAX];
    char full[PATH_MAX];
    int result;
    int formulas = 0;
    strcpy(name, path);
    if (ask_name || name[0] == 0) {
        if (!ask("Save as:", name, PATH_MAX - 5) || name[0] == 0) {
            return 0;
        }
        if (*path_extension(name) == 0) {
            strcat(name, ".SHT");
        }
        path_full(full, name);
        if (stricmp(full, path) != 0 && path_exists(full)) {
            char answer[2];
            answer[0] = 0;
            if (!ask("That file is there already. Y replaces it:", answer, 2) || toupper(answer[0]) != 'Y') {
                say(" Not saved", 1);
                return 0;
            }
        }
        strcpy(name, full);
    }
    result = file_save(name);
    if (result < 0) {
        problem(name, result);
        return 0;
    }
    strcpy(path, name);
    for (int r = 0; r <= last_row; r++) {
        for (int c = 0; c <= last_col; c++) {
            formulas += cell_at(r, c) && cell_at(r, c)->formula;
        }
    }
    if (is_csv(path) && formulas) {
        say(" A .CSV has only the results. Save as .SHT, too, to keep the formulas", 1);
        return 0;                          /* so the table still counts as changed */
    }
    changed = 0;
    say(" Saved", 0);
    return 1;
}

/* Before the table goes away. Returns 0 when it has to stay. */
static int may_leave(void)
{
    if (!changed) {
        return 1;
    }
    say(" The table has changed. Save it? Y yes  N no  Esc back", 1);
    draw_note();
    note[0] = 0;
    for (;;) {
        int key = KEY_CODE(con_key());
        if (key == 'Y') {
            return save(0);
        }
        if (key == 'N' || key == KEY_ESC) {
            return key == 'N';
        }
    }
}

static void load(const char *name)
{
    char full[PATH_MAX];
    int result;
    path_full(full, name);
    if (*path_extension(full) == 0) {
        strlcat(full, ".SHT", PATH_MAX);
    }
    result = file_load(full);
    path[0] = 0;
    row = col = from_row = from_col = top = left = 0;
    changed = 0;
    free(old_text);
    old_text = NULL;
    calculate();
    if (result == 0 || result == E_NOTFOUND) {
        strcpy(path, full);                /* a new one */
        say(result ? " A new table" : "", 0);
    } else {
        report_load(path_name(full), result);              /* and no name: saving must not hurt that file */
    }
}

static void open_other(void)
{
    char name[PATH_MAX];
    name[0] = 0;
    if (may_leave() && ask("Open:", name, PATH_MAX) && name[0]) {
        load(name);
    }
}

static void go_to(void)
{
    char name[9];
    const char *p = name;
    struct ref r;
    name[0] = 0;
    if (!ask("Go to cell:", name, sizeof(name))) {
        return;
    }
    if (!ref_read(&p, &r) || *p) {
        say(" A cell has a name such as B7, up to CC2187", 1);
        return;
    }
    row = r.row;
    col = r.col;
    if (row < top || row >= top + rows_shown()) {
        top = row > 5 ? row - 5 : 0;       /* with some rows above it */
    }
}

/* --- keys --- */

/* Returns 0 when the program ends. */
static int act(int key)
{
    int code = KEY_CODE(key);
    int c = KEY_CHAR(key);
    int keep = HAS_SHIFT(key);             /* the block grows */
    note[0] = 0;
    if (HAS_CTRL(key) && !HAS_ALT(key)) {
        switch (code) {
        case 'S': save(0); return 1;
        case 'A': save(1); return 1;
        case 'O': open_other(); return 1;
        case 'Q': return !may_leave();
        case 'C': copy_block(); return 1;
        case 'X': copy_block(); clear_block(); return 1;
        case 'V': paste(); return 1;
        case 'Z': undo(); return 1;
        case KEY_HOME: row = col = 0; break;
        case KEY_END:  row = last_row < 0 ? 0 : last_row; col = last_col < 0 ? 0 : last_col; break;
        case KEY_LEFT:  set_width(-1); return 1;
        case KEY_RIGHT: set_width(1); return 1;
        default: return 1;
        }
    } else {
        switch (code) {
        case KEY_UP:    row--; break;
        case KEY_DOWN:  row++; break;
        case KEY_LEFT:  col--; break;
        case KEY_RIGHT: col++; break;
        case KEY_TAB:   col += keep ? -1 : 1; keep = 0; break;
        case KEY_ENTER: row++; keep = 0; break;
        case KEY_PGUP:  row -= rows_shown(); top -= rows_shown(); top = top < 0 ? 0 : top; break;
        case KEY_PGDN:  row += rows_shown(); top += rows_shown(); break;
        case KEY_HOME:  col = 0; break;
        case KEY_END:
            for (col = last_col < 0 ? 0 : last_col; col > 0 && cell_at(row, col) == NULL; col--) {
            }
            break;
        case KEY_ESC:   break;
        case KEY_DEL:   clear_block(); return 1;
        case KEY_F1:    tool_helpwindow("SHEET"); return 1;
        case KEY_F1 + 1: enter(0); break;
        case KEY_F1 + 2: open_other(); keep = 0; break;
        case KEY_F1 + 4: go_to(); keep = 0; break;
        case KEY_F1 + 6: insert_or_delete(1); return 1;
        case KEY_F1 + 7: insert_or_delete(0); return 1;
        default:
            if (c < ' ' || HAS_ALT(key)) {
                return 1;
            }
            enter(c);
            keep = 0;
        }
    }
    row = row < 0 ? 0 : row >= ROWS ? ROWS - 1 : row;
    col = col < 0 ? 0 : col >= COLS ? COLS - 1 : col;
    top = top > ROWS - rows_shown() ? ROWS - rows_shown() : top;
    if (!keep) {
        from_row = row;
        from_col = col;
    }
    return 1;
}

/* SHEET from to */
static int convert(const char *from, const char *to)
{
    int result = file_load(from);
    if (result != 0) {
        report_load(from, result);
        fprintf(stderr, "%s\n", note + 1);
        return 1;
    }
    calculate();
    result = file_save(to);
    if (result < 0) {
        tool_error(to, result);
        return 1;
    }
    if (circles) {
        char name[9];
        cell_name(circle_row, circle_col, name);
        fprintf(stderr, "%s needs its own result: a circle\n", name);
    }
    return circles != 0;
}

int main(int argc, char **argv)
{
    asm(".equ __stack, 19683");            /* formulas in formulas */
    if (help_wanted(argc, argv, "SHEET")) {
        return 0;
    }
    if (tool_switches(argc, argv, "", "SHEET") < 0) {
        return 2;
    }
    cells_clear();
    if (argc == 3) {
        return convert(argv[1], argv[2]);
    }
    if (argc > 3 || !isatty(0) || !isatty(1)) {
        fprintf(stderr, argc > 3 ? "SHEET takes one name, or two to convert a file. Try HELP SHEET\n"
                                 : "SHEET needs a screen and a keyboard. SHEET from to converts a file\n");
        return 2;
    }
    con_open();
    dos_breakmode(0);                      /* Ctrl+C copies */
    if (argc == 2) {
        load(argv[1]);
    }
    do {
        draw();
    } while (act(con_key()));
    con_close();
    return 0;
}
