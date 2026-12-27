/* pieces.c - the program as the windows show it: the main program is one text, each SUB and FUNCTION is another. On the disk
   and for the interpreter it is one. */
#include "tb.h"

struct piece pieces[MOST_PIECES];
int piece_count;
int shown;
char program_path[PATH_MAX];
static int order_changed;              /* a piece has come or gone since the program was saved */

/* --- texts --- */

static struct doc *new_doc(void)
{
    struct doc *d = doc_new();
    if (d == NULL) {
        complain("TB", E_NOMEM);
        return NULL;
    }
    strcpy(d->path, program_path);
    d->language = LANG_BAS;
    return d;
}

/* Puts a part of one text at the end of another one, without a way back. */
static int append(struct doc *to, struct doc *from, int start, int end)
{
    static char part[729];
    while (start < end) {
        int count = end - start < sizeof(part) ? end - start : sizeof(part);
        text_copy(from->text, start, part, count);
        if (!text_insert(to->text, to->text->length, part, count)) {
            return 0;
        }
        start += count;
    }
    return 1;
}

/* --- cutting a program into pieces --- */

static struct piece *add_piece(void)
{
    struct piece *p = &pieces[piece_count];
    if (piece_count == MOST_PIECES) {
        message("Program", "There are too many SUBs and FUNCTIONs. The rest stays in the main program.", "&OK");
        return NULL;
    }
    memset(p, 0, sizeof(struct piece));
    p->then = -1;
    p->doc = new_doc();
    if (p->doc == NULL) {
        return NULL;
    }
    piece_count++;
    return p;
}

static int is_blank(int count)
{
    for (int i = 0; i < count; i++) {
        if (line_text[i] != ' ' && line_text[i] != '\t' && line_text[i] != '\r') {
            return 0;
        }
    }
    return 1;
}

static int is_comment(void)
{
    char *p = line_text + strspn(line_text, " \t");
    return *p == '\'' || strnicmp(p, "REM", 3) == 0 && !isalnum(p[3]);
}

/* A SUB begins with the comments right above it and ends with the empty lines behind it. All else is the main program. */
static int cut(struct doc *whole)
{
    enum { IN_MAIN, IN_SUB, BEHIND } state = IN_MAIN;
    int start = 0;                     /* of the part that is not in a piece yet */
    int comments = -1;                 /* where the comments above this line begin */
    int offset = 0;
    char name[NAME_ROOM];
    piece_count = 0;
    if (add_piece() == NULL) {
        return 0;
    }
    pieces[0].doc->crlf = whole->crlf;
    pieces[0].doc->readonly = whole->readonly;
    while (offset < whole->text->length) {
        int count = fetch_line(whole, offset);
        int header;
        line_text[count] = 0;
        header = engine_header(line_text, name);
        if (state == IN_SUB) {
            if (header < 0) {
                state = BEHIND;
            }
        } else {
            if (state == BEHIND && !is_blank(count)) {
                struct piece *p = add_piece();
                if (!append(p ? p->doc : pieces[0].doc, whole, start, offset)) {
                    return 0;
                }
                start = offset;
                comments = -1;
                state = IN_MAIN;
            }
            if (state == IN_MAIN && header > 0) {
                int begin = comments >= 0 ? comments : offset;
                if (!append(pieces[0].doc, whole, start, begin)) {
                    return 0;
                }
                start = begin;
                state = IN_SUB;
            } else if (!is_comment()) {
                comments = -1;
            } else if (comments < 0) {
                comments = offset;
            }
        }
        offset += count + 1;
    }
    {
        struct piece *p = state == IN_MAIN ? NULL : add_piece();
        return append(p ? p->doc : pieces[0].doc, whole, start, whole->text->length);
    }
}

/* --- and together again --- */

struct doc *pieces_join(void)
{
    struct doc *whole = new_doc();
    if (whole == NULL) {
        return NULL;
    }
    whole->crlf = pieces[0].doc->crlf;
    whole->readonly = pieces[0].doc->readonly;
    for (int i = 0; i < piece_count; i++) {
        struct text *t = whole->text;
        struct text *part = pieces[i].doc->text;
        int ok = 1;
        if (t->length && part->length && text_char(t, t->length - 1) != '\n') {
            ok = text_insert(t, t->length, "\n", 1);
        }
        if (pieces[i].gap && t->length > 1 && text_char(t, t->length - 2) != '\n') {
            ok &= text_insert(t, t->length, "\n", 1);
        }
        pieces[i].row = t->lines + 1;
        if (!ok || !append(whole, pieces[i].doc, 0, part->length)) {
            doc_free(whole);
            complain("TB", E_NOMEM);
            return NULL;
        }
    }
    return whole;
}

int piece_at(int row, int *line)
{
    int piece = piece_count - 1;
    while (piece > 0 && (pieces[piece].row > row || pieces[piece].doc->text->length == 0)) {
        piece--;
    }
    *line = row - pieces[piece].row;
    return piece;
}

/* --- files --- */

static void drop_all(void)
{
    for (int i = 0; i < piece_count; i++) {
        breakpoints_forget(pieces[i].doc);
        doc_free(pieces[i].doc);
    }
    piece_count = 0;
}

int pieces_modified(void)
{
    for (int i = 0; i < piece_count; i++) {
        if (doc_modified(pieces[i].doc)) {
            return 1;
        }
    }
    return order_changed;
}

int pieces_open(const char *path)
{
    struct doc *whole = doc_new();
    struct dirent entry;
    int ok;
    if (whole == NULL) {
        return complain("TB", E_NOMEM);
    }
    if (path[0] && dos_stat(path, &entry) >= 0) {
        if (!doc_load(whole, path)) {
            doc_free(whole);
            return 0;
        }
    } else if (path[0] && !name_ok(path)) {
        doc_free(whole);
        return 0;
    }
    PROGRAM->doc = NULL;
    drop_all();
    session_forget();
    strcpy(program_path, path);
    ok = cut(whole);
    doc_free(whole);
    if (!ok) {
        complain("TB", E_NOMEM);
        strcpy(program_path, "");      /* half a program must not take the place of the whole one */
    }
    order_changed = 0;
    shown = -1;
    piece_show(0);
    layout();
    return ok;
}

int pieces_save(const char *path)
{
    struct doc *whole;
    int ok;
    pieces_settle();
    whole = pieces_join();
    if (whole == NULL) {
        return 0;
    }
    ok = doc_save(whole, path);
    if (ok) {
        strcpy(program_path, path);
        for (int i = 0; i < piece_count; i++) {
            struct doc *d = pieces[i].doc;
            d->saved = d->position;
            d->typed = -1;
            d->readonly = whole->readonly;
            strcpy(d->path, path);
        }
        order_changed = 0;
    }
    doc_free(whole);
    repaint();
    return ok;
}

/* --- one piece --- */

int piece_header(int piece, char *name)
{
    struct doc *d = pieces[piece].doc;
    int offset = 0;
    name[0] = 0;
    if (piece == 0) {
        return -1;
    }
    for (int line = 0; line <= d->text->lines; line++) {
        int count = fetch_line(d, offset);
        line_text[count] = 0;
        if (engine_header(line_text, name) > 0) {
            return line;
        }
        offset += count + 1;
    }
    name[0] = 0;
    return -1;
}

void piece_show(int piece)
{
    if (piece == shown) {
        return;
    }
    if (shown >= 0) {
        pieces[shown].cursor = PROGRAM->cursor;
        pieces[shown].top = PROGRAM->top;
    }
    shown = piece;
    view_show(PROGRAM, pieces[piece].doc);
    PROGRAM->cursor = pieces[piece].cursor;
    PROGRAM->top = pieces[piece].top;
    view_center(PROGRAM);
}

int piece_with(struct doc *d)
{
    for (int i = 0; i < piece_count; i++) {
        if (pieces[i].doc == d) {
            return i;
        }
    }
    return -1;
}

int piece_named(const char *name)
{
    char other[NAME_ROOM];
    for (int i = 1; i < piece_count; i++) {
        if (piece_header(i, other) >= 0 && stricmp(name, other) == 0) {
            return i;
        }
    }
    return -1;
}

int piece_new(const char *header)
{
    struct piece *p;
    struct text *t;
    char name[NAME_ROOM];
    const char *end = engine_header(header, name) == 2 ? "\n\nEND FUNCTION\n" : "\n\nEND SUB\n";
    if (piece_named(name) >= 0) {
        status("There is a SUB or FUNCTION with this name already.");
        return -1;
    }
    p = add_piece();
    if (p == NULL) {
        return -1;
    }
    p->gap = 1;
    t = p->doc->text;
    if (!text_insert(t, 0, header, strlen(header)) || !text_insert(t, t->length, end, strlen(end))) {
        doc_free(p->doc);
        piece_count--;
        complain("TB", E_NOMEM);
        return -1;
    }
    p->cursor = strlen(header) + 1;
    order_changed = 1;
    session_forget();
    return piece_count - 1;
}

void piece_delete(int piece)
{
    struct doc *d = pieces[piece].doc;
    if (shown == piece) {
        piece_show(0);
    }
    breakpoints_forget(d);
    doc_free(d);
    piece_count--;
    memmove(&pieces[piece], &pieces[piece + 1], (piece_count - piece) * sizeof(struct piece));
    shown -= shown > piece;
    order_changed = 1;
    session_forget();
}

/* Is there a SUB in the main program, or something behind the END SUB of a piece, or a second SUB in it? */
static int is_mixed(int piece)
{
    struct doc *d = pieces[piece].doc;
    char name[NAME_ROOM];
    int headers = 0;
    int ended = 0;
    int offset = 0;
    while (offset < d->text->length) {
        int count = fetch_line(d, offset);
        int header;
        line_text[count] = 0;
        header = engine_header(line_text, name);
        headers += header > 0;
        if (headers > (piece > 0) || ended && !is_blank(count) || piece && headers == 0 && !is_blank(count) && !is_comment()) {
            return 1;
        }
        ended |= header < 0;
        offset += count + 1;
    }
    return 0;
}

void pieces_settle(void)
{
    struct doc *whole;
    struct view kept;
    int mixed = 0;
    int row;
    int line;
    for (int i = 0; i < piece_count; i++) {
        mixed |= is_mixed(i);
    }
    for (int i = piece_count - 1; i > 0 && !mixed; i--) {
        if (pieces[i].doc->text->length == 0) {            /* everything in it was deleted */
            piece_delete(i);
        }
    }
    if (!mixed || (whole = pieces_join()) == NULL) {
        return;
    }
    view_place(PROGRAM);
    row = pieces[shown].row + PROGRAM->line;
    kept = *PROGRAM;
    breakpoints_away();
    PROGRAM->doc = NULL;
    drop_all();
    if (!cut(whole)) {
        complain("TB", E_NOMEM);
    }
    doc_free(whole);
    order_changed = 1;
    session_forget();
    doc_free(pieces_join());           /* works the rows out */
    breakpoints_back();
    shown = -1;
    piece_show(piece_at(row, &line));
    PROGRAM->row = kept.row;
    PROGRAM->rows = kept.rows;
    PROGRAM->cursor = text_line_start(PROGRAM->doc->text, line);
    view_center(PROGRAM);
    repaint();
}

/* --- the list --- */

static char *piece_item(int index)
{
    static char text[48];
    char name[NAME_ROOM];
    int line = piece_header(index, name);
    if (index == 0) {
        return "The main program";
    }
    snprintf(text, sizeof(text), "  %s %s", line < 0 ? "?" : engine_header(line_text, name) == 2 ? "FUNCTION" : "SUB", name);
    return text;
}

void pieces_dialog(void)
{
    static struct control controls[] = {
        { D_LIST, 3, 2, 44, 11, "&Parts of the program", NULL, 0, 0, 0, piece_item },
        { D_BUTTON, 3, 14, 0, 0, "&Edit" },
        { D_BUTTON, 14, 14, 0, 0, "&Delete" },
        { D_BUTTON, 27, 14, 0, 0, "Cancel" },
    };
    static struct dialog dialog = { "SUBs", 50, 16, controls, 4 };
    int button;
    pieces_settle();
    controls[0].count = piece_count;
    controls[0].value = shown;
    controls[0].at = 0;
    dialog.focus = 0;
    button = dialog_run(&dialog);
    if (button == 2 && controls[0].value > 0) {
        char name[NAME_ROOM];
        char text[100];
        piece_header(controls[0].value, name);
        snprintf(text, sizeof(text), "Delete %s? There is no way back.", name);
        if (message("SUBs", text, "&Delete|&Cancel") == 0) {
            piece_delete(controls[0].value);
        }
    } else if (button == 1 && controls[0].value >= 0) {
        piece_show(controls[0].value);
        view = PROGRAM;
    }
    repaint();
}
