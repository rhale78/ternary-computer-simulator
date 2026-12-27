/* document.c - a file in the editor: loading, saving, changing it, and taking changes back. */
#include "edit.h"

#define UNDO_MOST 120000               /* trytes kept for undo, in each file */

/* One entry says how to take a change back: at `offset` remove `remove` characters and put `text` there.
   Taking it back gives the entry for doing it again, so both lists are made of the same thing, and typing
   costs no memory at all: only `remove` grows. */
struct change {
    struct change *older;
    struct change *newer;
    int  offset;
    int  remove;
    int  insert;                       /* characters in text */
    int  cursor;                       /* where the cursor was before the change */
    int  group;
    char text[1];
};

struct doc *docs[2];

/* --- the undo list --- */

static void unlink_oldest(struct doc *d)
{
    struct change *c = d->oldest;
    d->oldest = c->newer;
    if (d->oldest) {
        d->oldest->older = NULL;
    } else {
        d->undo = NULL;
    }
    d->undo_size -= c->insert + sizeof(struct change);
    free(c);
}

/* Gives up the oldest step, whole. Returns 0 when there is none. */
static int forget_oldest(struct doc *d)
{
    int group;
    if (d->oldest == NULL) {
        return 0;
    }
    group = d->oldest->group;
    while (d->oldest && d->oldest->group == group) {
        unlink_oldest(d);
    }
    return 1;
}

static void free_redo(struct doc *d)
{
    while (d->redo) {
        struct change *c = d->redo;
        d->redo = c->older;
        free(c);
    }
}

void doc_forget(struct doc *d)
{
    while (d->oldest) {
        unlink_oldest(d);
    }
    free_redo(d);
    d->typed = -1;
}

/* With `insist`, old steps are given up until there is room. */
static struct change *new_change(struct doc *d, int offset, int remove, int insert, int insist)
{
    struct change *c;
    while ((c = malloc(sizeof(struct change) + insert)) == NULL) {
        if (!insist || !forget_oldest(d)) {
            return NULL;
        }
    }
    c->offset = offset;
    c->remove = remove;
    c->insert = insert;
    c->older = NULL;
    c->newer = NULL;
    text_copy(d->text, offset, c->text, insert);
    return c;
}

static void push_undo(struct doc *d, struct change *c)
{
    c->older = d->undo;
    c->newer = NULL;
    if (d->undo) {
        d->undo->newer = c;
    } else {
        d->oldest = c;
    }
    d->undo = c;
    d->undo_size += c->insert + sizeof(struct change);
    while (d->undo_size > UNDO_MOST && d->oldest->group != c->group) {
        forget_oldest(d);
    }
}

/* --- files in memory --- */

struct doc *doc_new(void)
{
    struct doc *d = calloc(1, sizeof(struct doc));
    if (d == NULL) {
        return NULL;
    }
    d->text = text_new();
    if (d->text == NULL) {
        free(d);
        return NULL;
    }
    d->marked = -1;
    d->typed = -1;
    return d;
}

void doc_free(struct doc *d)
{
    if (d) {
        doc_forget(d);
        marks_forget(d);
        text_free(d->text);
        free(d);
    }
}

int doc_modified(struct doc *d)
{
    return d->position != d->saved;
}

char *doc_name(struct doc *d)
{
    return d->path[0] ? path_name(d->path) : "Untitled";
}

void doc_set_path(struct doc *d, const char *path)
{
    strlcpy(d->path, path, PATH_MAX);
    d->language = syntax_language(path);
}

/* Drive and folders in front of a name, so that it stays right when the current folder changes. */
void full_path(const char *name, char *path)
{
    char given[PATH_MAX];
    char folder[PATH_MAX];
    strlcpy(given, name, PATH_MAX);
    dos_getcwd(folder);
    if (given[0] && given[1] == ':') {
        strlcpy(path, given, PATH_MAX);
        if (given[2] != '\\' && given[2] != '/') {
            path[2] = '\\';
            strlcpy(path + 3, given + 2, PATH_MAX - 3);
        }
    } else if (given[0] == '\\' || given[0] == '/') {
        path[0] = folder[0];
        path[1] = ':';
        strlcpy(path + 2, given, PATH_MAX - 2);
    } else {
        path_join(path, folder, given);
    }
    /* Take out "." and "..". */
    {
        char *from = path + 2;
        char *to = path + 2;
        while (*from) {
            int length;
            from++;
            length = strcspn(from, "\\/");
            if (length == 2 && from[0] == '.' && from[1] == '.') {
                while (to > path + 2 && *--to != '\\') {
                }
            } else if (length > 0 && !(length == 1 && from[0] == '.')) {
                *to++ = '\\';
                memmove(to, from, length);
                to += length;
            }
            from += length;
        }
        if (to == path + 2) {
            *to++ = '\\';
        }
        *to = 0;
    }
}

/* --- loading --- */

/* Takes the CR out of every CR LF. `last` is 1 when the piece before this one ended with a CR that was left
   out; it comes back if no LF follows. Returns the new length. */
static int strip_returns(char *s, int count, int *found)
{
    char *from = memchr(s, '\r', count);
    char *to = from;
    char *end = s + count;
    if (from == NULL) {
        return count;
    }
    while (from < end) {
        int c = *from++;
        if (c == '\r' && from < end && *from == '\n') {
            *found = 1;
        } else {
            *to++ = c;
        }
    }
    return to - s;
}

/* Lines that are too long are cut into pieces. Returns how many cuts were made, or -1 without memory. */
static int cut_long_lines(struct text *t)
{
    int cuts = 0;
    int start = 0;                     /* of the current line */
    int offset = 0;
    while (offset < t->length) {
        int count;
        char *from = text_after(t, offset, &count);
        char *p = from;
        char *end = from + count;
        int cut = 0;
        /* A block that cannot contain a line as long as that is skipped quickly. */
        while (p < end) {
            char *feed = memchr(p, '\n', end - p);
            char *stop = feed ? feed : end;
            if (offset + (stop - from) - start > LONGEST) {
                offset = start + LONGEST;
                cut = 1;
                break;
            }
            if (feed == NULL) {
                break;
            }
            p = feed + 1;
            start = offset + (p - from);
        }
        if (cut) {
            if (!text_insert(t, offset, "\n", 1)) {
                return -1;
            }
            offset++;
            start = offset;
            cuts++;
        } else {
            offset += count;
        }
    }
    return cuts;
}

/* What one look at every character finds out. */
struct survey {
    int lines;                         /* line feeds in this piece */
    int returns;                       /* CR characters in this piece */
    int run;                           /* length of the line that is not finished yet */
    int longest;
};

static void survey(struct survey *v, const char *s, int count)
{
    const char *end = s + count;
    const char *start = s - v->run;    /* of the current line, as if it lay in front of this piece */
    int lines = 0;
    while (s < end) {
        int c = *s++;
        if (c > '\r') {                /* nearly always */
            continue;
        }
        if (c == '\n') {
            if (s - start > v->longest) {
                v->longest = s - start;
            }
            start = s;
            lines++;
        } else if (c == '\r') {
            v->returns++;
        }
    }
    v->lines = lines;
    v->run = end - start;
}

/* Reads everything. Returns 0, or an error; *longest is the length of the longest line, or a little more. */
static int read_all(struct doc *d, int handle, int *longest)
{
    int held = 0;                      /* a CR at the end of a piece waits for what comes next */
    struct survey v;
    memset(&v, 0, sizeof(v));
    for (;;) {
        struct block *b = text_append_block(d->text);
        int count;
        int used;
        if (b == NULL) {
            return E_NOMEM;
        }
        if (held) {
            b->text[0] = '\r';
        }
        count = dos_read(handle, b->text + held, BLOCK_TEXT - held);
        if (count < 0) {
            return count;
        }
        if (count == 0) {
            if (held) {
                text_loaded(d->text, b, 1, 0);
            }
            *longest = v.run > v.longest ? v.run : v.longest;
            return 0;
        }
        used = count + held;
        held = b->text[used - 1] == '\r';
        used -= held;
        v.returns = 0;
        survey(&v, b->text, used);
        if (v.returns) {
            used = strip_returns(b->text, used, &d->crlf);
        }
        if (used > 0) {
            text_loaded(d->text, b, used, v.lines);
        }
    }
}

int doc_load(struct doc *d, const char *path)
{
    struct dirent entry;
    int handle;
    int result;
    int longest = 0;
    doc_set_path(d, path);
    if (dos_stat(path, &entry) >= 0) {
        if (__trit(entry.attr, 0) == 1) {
            return complain(path, E_ISDIR);
        }
        d->readonly = __trit(entry.attr, 1) == 1;
        if (entry.size > 20000) {
            status("Loading ...");
        }
    }
    handle = dos_open(path, O_READ);
    if (handle < 0) {
        return complain(path, handle);
    }
    result = read_all(d, handle, &longest);
    dos_close(handle);
    if (result < 0) {
        return complain(path, result);
    }
    result = longest > LONGEST ? cut_long_lines(d->text) : 0;
    if (result < 0) {
        return complain(path, E_NOMEM);
    }
    if (result > 0) {
        d->position++;                 /* the text is not what is on the disk, so saving must be a decision */
        message("Long lines", "Some lines were longer than 1,000 characters.\nThey were cut into pieces.", "&OK");
    }
    return 1;
}

/* --- saving --- */

static char out[1458];
static int out_used;

static int put_out(int handle, const char *s, int count)
{
    while (count > 0) {
        int part = sizeof(out) - out_used;
        if (part > count) {
            part = count;
        }
        memcpy(out + out_used, s, part);
        out_used += part;
        s += part;
        count -= part;
        if (out_used == sizeof(out)) {
            int written = dos_write(handle, out, out_used);
            if (written != out_used) {
                return written < 0 ? written : E_DISKFULL;
            }
            out_used = 0;
        }
    }
    return 0;
}

static int write_text(struct doc *d, int handle)
{
    int result = 0;
    out_used = 0;
    for (struct block *b = d->text->first; b && result == 0; b = b->next) {
        char *s = b->text;
        char *end = s + b->used;
        if (!d->crlf) {
            result = put_out(handle, s, b->used);
            continue;
        }
        while (s < end && result == 0) {
            char *feed = memchr(s, '\n', end - s);
            result = put_out(handle, s, (feed ? feed : end) - s);
            if (feed && result == 0) {
                result = put_out(handle, "\r\n", 2);
            }
            s = feed ? feed + 1 : end;
        }
    }
    if (result == 0 && out_used > 0) {
        int written = dos_write(handle, out, out_used);
        result = written == out_used ? 0 : written < 0 ? written : E_DISKFULL;
    }
    return result;
}

/* A full disk or a power cut never costs more than the last changes: the system keeps the old content until the new one is
   complete, on both drives.
   Removed 2026-12-24: on drive H the text went to EDIT7.$$$ first, then the old file was deleted and EDIT7.$$$ renamed. When
   the power failed in between, the file had lost its name. Now drive H itself does what drive C does. */
int doc_save(struct doc *d, const char *path)
{
    struct dirent entry;
    int exists = dos_stat(path, &entry) >= 0;
    int result;
    int handle;
    if (exists && __trit(entry.attr, 0) == 1) {
        return complain(path, E_ISDIR);
    }
    if (exists && __trit(entry.attr, 1) == 1) {
        if (message("Read-only file", "This file is write-protected.\nWrite to it all the same?", "&No|&Yes") != 1) {
            return 0;
        }
        result = dos_setattr(path, entry.attr - ATTR_READONLY);
        if (result < 0) {
            return complain(path, result);
        }
    }
    status("Saving ...");
    handle = dos_open(path, O_CREATE);
    result = handle;
    if (handle >= 0) {
        result = write_text(d, handle);
        if (result < 0) {
            dos_discard(handle);
        } else {
            result = dos_close(handle);
        }
    }
    if (exists && entry.attr) {
        dos_setattr(path, entry.attr);
    }
    if (result < 0) {
        status("");
        return complain(path, result);
    }
    d->saved = d->position;
    d->typed = -1;
    doc_set_path(d, path);
    d->readonly = exists && __trit(entry.attr, 1) == 1;
    status("Saved.");
    return 1;
}

/* --- changing --- */

void doc_begin(struct doc *d)
{
    d->group++;
    d->typed = -1;
}

/* Changes the text and tells the windows. */
static int apply(struct doc *d, int offset, int remove, const char *s, int insert)
{
    struct text *t = d->text;
    int line = text_line_of(t, offset);
    int before = t->lines;
    int lines_in = count_lines(s, insert);
    int lines_out;
    if (!text_replace(t, offset, remove, s, insert)) {
        message("Memory", "There is not enough memory for this.", "&OK");
        return 0;
    }
    lines_out = before + lines_in - t->lines;
    if (d->marked >= line && d->marked <= line + lines_out) {
        d->marked = -1;                /* somebody is working on the error */
    }
    text_changed(d, offset, remove, insert, line, lines_out, lines_in);
    if (lines_in != lines_out) {
        problems_moved(d, line, lines_in - lines_out);
        if (d->marked > line) {
            d->marked += lines_in - lines_out;
        }
    }
    return 1;
}

/* Would the change make a line longer than 1,000 characters? */
int doc_too_long(struct doc *d, int offset, int remove, const char *s, int insert)
{
    int run = offset - text_start(d->text, offset);
    int after = text_end(d->text, offset + remove) - offset - remove;
    if (remove == 0 && insert == 1 && *s != '\n') {
        return run + after >= LONGEST;
    }
    while (insert-- > 0) {
        if (*s++ == '\n') {
            if (run > LONGEST) {
                return 1;
            }
            run = 0;
        } else {
            run++;
        }
    }
    return run + after > LONGEST;
}

int doc_change(struct doc *d, int offset, int remove, const char *s, int insert)
{
    int single = remove == 0 && insert == 1;
    int go_on = single && d->typed == offset && d->undo && d->position != d->saved;
    struct change *c = NULL;
    int cursor = view->cursor;         /* the change will move it */
    if (remove == 0 && insert == 0) {
        return 1;
    }
    if (doc_too_long(d, offset, remove, s, insert)) {
        status("A line can hold 1,000 characters.");
        return 0;
    }
    free_redo(d);
    if (!go_on) {
        c = new_change(d, offset, insert, remove, 1);
        if (c == NULL && message("Memory", "There is not enough memory to undo this later.\nGo on all the same?", "&Yes|&No") != 0) {
            return 0;
        }
    }
    if (!apply(d, offset, remove, s, insert)) {
        free(c);
        return 0;
    }
    if (go_on) {
        d->undo->remove++;
    } else {
        if (d->position < d->saved) {
            d->saved = -1;             /* the saved text cannot be reached by undo any more */
        }
        d->position++;
        if (c) {
            c->group = d->group;
            c->cursor = cursor;
            push_undo(d, c);
        } else {
            doc_forget(d);
        }
    }
    d->typed = single && *s != '\n' ? offset + 1 : -1;
    return 1;
}

/* Takes the newest group from one list, applies it and puts the opposite on the other list. */
static int step(struct doc *d, int undoing)
{
    struct change *c = undoing ? d->undo : d->redo;
    int group;
    int cursor = -1;
    int lost = 0;                      /* no memory for the way back */
    if (c == NULL) {
        return -1;
    }
    group = c->group;
    d->typed = -1;
    while (c && c->group == group) {
        struct change *next = c->older;
        struct change *back = lost ? NULL : new_change(d, c->offset, c->insert, c->remove, 0);
        if (!apply(d, c->offset, c->remove, c->text, c->insert)) {
            free(back);
            return cursor;
        }
        cursor = undoing ? c->cursor : c->offset + c->insert;
        if (back) {
            back->group = group;
            back->cursor = c->cursor;
        }
        lost = back == NULL;
        if (undoing) {
            d->undo = next;
            if (next) {
                next->newer = NULL;
            } else {
                d->oldest = NULL;
            }
            d->undo_size -= c->insert + sizeof(struct change);
            d->position--;
            if (back) {
                back->older = d->redo;
                d->redo = back;
            } else {
                free_redo(d);
            }
        } else {
            d->redo = next;
            d->position++;
            if (back) {
                push_undo(d, back);
            } else {
                while (d->oldest) {    /* the older steps fit only a text that cannot come back */
                    unlink_oldest(d);
                }
            }
        }
        free(c);
        c = next;
    }
    return cursor;
}

int doc_undo(struct doc *d)
{
    return step(d, 1);
}

int doc_redo(struct doc *d)
{
    return step(d, 0);
}
