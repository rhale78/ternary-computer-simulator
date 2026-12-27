/* cells.c - the table: a list of rows, each with a list of its cells. Only what is in use takes memory. */
#include "sheet.h"

char widths[COLS];
int last_row = -1;
int last_col = -1;

static struct cell **rows[ROWS];

struct cell *cell_at(int row, int col)
{
    return row >= 0 && row < ROWS && col >= 0 && col < COLS && rows[row] ? rows[row][col] : NULL;
}

static void find_last(void)
{
    last_row = last_col = -1;
    for (int r = 0; r < ROWS; r++) {
        for (int c = 0; rows[r] && c < COLS; c++) {
            if (rows[r][c]) {
                last_row = r;
                last_col = c > last_col ? c : last_col;
            }
        }
    }
}

/* What is typed is a formula, a number, or else a text. An apostrophe in front makes a text of anything. */
static void classify(struct cell *c)
{
    int taken;
    memset(&c->value, 0, sizeof(struct value));
    c->state = 0;
    c->formula = c->text[0] == '=';
    taken = c->formula ? 0 : number_read(c->text, c->value.n);
    if (taken > 0 && c->text[taken] == 0) {
        c->value.type = NUMBER;
        return;
    }
    c->value.type = TEXT;
    c->value.text = c->text + (c->text[0] == '\'');
    c->value.length = strlen(c->value.text);
}

int cell_set(int row, int col, const char *text)
{
    struct cell *c = NULL;
    if (*text) {
        c = malloc(sizeof(struct cell) + strlen(text));
        if (c == NULL) {
            return E_NOMEM;
        }
        strcpy(c->text, text);
        classify(c);
        if (rows[row] == NULL) {
            rows[row] = calloc(COLS, sizeof(struct cell *));
            if (rows[row] == NULL) {
                free(c);
                return E_NOMEM;
            }
        }
        last_row = row > last_row ? row : last_row;
        last_col = col > last_col ? col : last_col;
    }
    if (rows[row]) {
        free(rows[row][col]);
        rows[row][col] = c;
    }
    if (c == NULL && (row == last_row || col == last_col)) {
        find_last();
    }
    return 0;
}

static void row_free(int row)
{
    for (int c = 0; rows[row] && c < COLS; c++) {
        free(rows[row][c]);
    }
    free(rows[row]);
    rows[row] = NULL;
}

void cells_clear(void)
{
    for (int r = 0; r < ROWS; r++) {
        row_free(r);
    }
    memset(widths, USUAL_WIDTH, COLS);
    last_row = last_col = -1;
}

/* --- references --- */

int ref_read(const char **s, struct ref *r)
{
    const char *p = *s;
    int letters = 0;
    int digits = 0;
    r->row = r->col = 0;
    r->fixed_col = *p == '$';
    p += r->fixed_col;
    for (; isalpha(*p) && *p < 128; p++, letters++) {
        if (letters == 2) {
            return 0;
        }
        r->col = r->col * 26 + toupper(*p) - 'A' + 1;
    }
    r->fixed_row = *p == '$';
    p += r->fixed_row;
    for (; isdigit(*p); p++, digits++) {
        if (digits == 4) {
            return 0;
        }
        r->row = r->row * 10 + *p - '0';
    }
    if (letters == 0 || digits == 0 || isalpha(*p) || *p == '(' || r->row < 1 || r->row > ROWS || r->col > COLS) {
        return 0;
    }
    r->row--;
    r->col--;
    *s = p;
    return 1;
}

static void ref_text(const struct ref *r, char *to)
{
    char letters[3];
    int i = 0;
    if (r->col >= 26) {
        letters[i++] = 'A' + r->col / 26 - 1;
    }
    letters[i++] = 'A' + r->col % 26;
    letters[i] = 0;
    sprintf(to, "%s%s%s%d", r->fixed_col ? "$" : "", letters, r->fixed_row ? "$" : "", r->row + 1);
}

void cell_name(int row, int col, char *to)
{
    struct ref r;
    r.row = row;
    r.col = col;
    r.fixed_row = r.fixed_col = 0;
    ref_text(&r, to);
}

/* How references change. Returns 0 when a single one, or a range, points at nothing any more. */
static int by_rows;
static int by_cols;
static int at_row;                         /* where a row is inserted (by_rows 1) or deleted (-1); -1: this is a copy */

static int change(struct ref *a, struct ref *b)
{
    if (at_row < 0) {
        struct ref *both[2];
        both[0] = a;
        both[1] = b;
        for (int i = 0; i < 2 && both[i]; i++) {
            both[i]->row += both[i]->fixed_row ? 0 : by_rows;
            both[i]->col += both[i]->fixed_col ? 0 : by_cols;
            if (both[i]->row < 0 || both[i]->row >= ROWS || both[i]->col < 0 || both[i]->col >= COLS) {
                return 0;
            }
        }
        return 1;
    }
    if (by_rows > 0) {
        a->row += a->row >= at_row;
        if (b) {
            b->row += b->row >= at_row;
        }
        return a->row < ROWS && (b == NULL || b->row < ROWS);
    }
    if (b == NULL) {
        if (a->row == at_row) {
            return 0;
        }
        a->row -= a->row > at_row;
        return 1;
    }
    /* The rows of a range that are left stay in it. */
    if (a->row > b->row) {
        struct ref *swap = a;
        a = b;
        b = swap;
    }
    if (a->row == at_row && b->row == at_row) {
        return 0;
    }
    a->row -= a->row > at_row;
    b->row -= b->row >= at_row;
    return 1;
}

static int rewrite(const char *text, char *to)
{
    char *start = to;
    if (*text != '=') {
        strlcpy(to, text, MOST_TEXT);
        return 0;
    }
    while (*text) {
        struct ref a;
        struct ref b;
        if (to - start > MOST_TEXT - 27) {
            return -1;
        }
        if (*text == '"') {
            do {
                *to++ = *text++;
            } while (*text && *text != '"' && to - start < MOST_TEXT - 27);
            if (*text == '"') {
                *to++ = *text++;
            }
            continue;
        }
        if (ref_read(&text, &a)) {
            const char *behind = text + 1;
            int range = *text == ':' && ref_read(&behind, &b);
            if (!change(&a, range ? &b : NULL)) {
                strcpy(to, "#REF");
            } else {
                ref_text(&a, to);
                if (range) {
                    strcat(to, ":");
                    ref_text(&b, to + strlen(to));
                }
            }
            text = range ? behind : text;
            to += strlen(to);
        } else if (isalpha(*text)) {
            while (isalnum(*text) && to - start < MOST_TEXT - 27) {            /* a function */
                *to++ = *text++;
            }
        } else {
            *to++ = *text++;
        }
    }
    *to = 0;
    return 0;
}

int refs_move(const char *text, char *to, int down, int right)
{
    at_row = -1;
    by_rows = down;
    by_cols = right;
    return rewrite(text, to);
}

/* Changes every formula that points behind the row. */
static int rows_moved(int row, int by)
{
    char text[MOST_TEXT];
    int result = 0;
    for (int r = 0; r <= last_row; r++) {
        for (int c = 0; rows[r] && c <= last_col; c++) {
            struct cell *old = rows[r][c];
            if (old == NULL || !old->formula) {
                continue;
            }
            at_row = row;
            by_rows = by;
            if (rewrite(old->text, text) < 0) {
                result = E_INVALID;
            } else if (strcmp(text, old->text) != 0 && cell_set(r, c, text) < 0) {
                result = E_NOMEM;
            }
        }
    }
    return result;
}

int row_insert(int row)
{
    if (last_row == ROWS - 1) {
        return E_INVALID;                  /* its content would fall off the end */
    }
    memmove(&rows[row + 1], &rows[row], (ROWS - 1 - row) * sizeof(rows[0]));
    rows[row] = NULL;
    find_last();
    return rows_moved(row, 1);
}

int row_delete(int row)
{
    row_free(row);
    memmove(&rows[row], &rows[row + 1], (ROWS - 1 - row) * sizeof(rows[0]));
    rows[ROWS - 1] = NULL;
    find_last();
    return rows_moved(row, -1);
}
