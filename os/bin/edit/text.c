/* text.c - the text of a file as a chain of blocks. See text.h. */
#include <string.h>
#include <stdlib.h>
#include <dos.h>
#include "text.h"

int count_lines(const char *s, int count)
{
    int lines = 0;
    while (count > 0) {
        if (*s++ == '\n') {
            lines++;
        }
        count--;
    }
    return lines;
}

/* The system gives memory in whole pages of 729 trytes. A block alone would need three and use two, so nine of
   them share 19 pages. A crate goes back to the system with its last block. */
#define CRATE 9

struct crate {
    struct crate *next;
    struct crate *prev;
    int count;                          /* places: CRATE, or 1 when there was no memory for more */
    int used;                           /* blocks that are in use */
    struct block *unused;               /* the others, chained by `next` */
    struct block block[CRATE];
};

static struct crate *crates;            /* those with an unused block come first */

static void crate_out(struct crate *c)
{
    if (c->prev) {
        c->prev->next = c->next;
    } else {
        crates = c->next;
    }
    if (c->next) {
        c->next->prev = c->prev;
    }
}

static void crate_first(struct crate *c)
{
    c->prev = NULL;
    c->next = crates;
    if (crates) {
        crates->prev = c;
    }
    crates = c;
}

static struct crate *crate_new(int count)
{
    struct crate *c = dos_alloc(sizeof(struct crate) - (CRATE - count) * sizeof(struct block));
    if (c == NULL) {
        return NULL;
    }
    c->count = count;
    c->used = 0;
    c->unused = NULL;
    for (int i = count - 1; i >= 0; i--) {
        c->block[i].crate = c;
        c->block[i].next = c->unused;
        c->unused = &c->block[i];
    }
    crate_first(c);
    return c;
}

static struct block *block_take(void)
{
    struct crate *c = crates;
    struct block *b;
    if (c == NULL || c->unused == NULL) {
        c = crate_new(CRATE);
        if (c == NULL) {
            c = crate_new(1);
        }
        if (c == NULL) {
            return NULL;
        }
    }
    b = c->unused;
    c->unused = b->next;
    c->used++;
    if (c->unused == NULL && c->next && c->next->unused) {       /* full ones go behind those with room */
        struct crate *after = c->next;
        while (after->next && after->next->unused) {
            after = after->next;
        }
        crate_out(c);
        c->prev = after;
        c->next = after->next;
        after->next = c;
        if (c->next) {
            c->next->prev = c;
        }
    }
    return b;
}

static void block_free(struct block *b)
{
    struct crate *c = b->crate;
    b->next = c->unused;
    c->unused = b;
    crate_out(c);
    if (--c->used == 0) {
        dos_free(c);
    } else {
        crate_first(c);
    }
}

static struct block *block_new(void)
{
    struct block *b = block_take();
    if (b) {
        b->next = NULL;
        b->prev = NULL;
        b->used = 0;
        b->lines = 0;
        b->state = 0;
        b->changed = 1;
    }
    return b;
}

struct text *text_new(void)
{
    struct text *t = malloc(sizeof(struct text));
    if (t == NULL) {
        return NULL;
    }
    t->first = block_new();
    if (t->first == NULL) {
        free(t);
        return NULL;
    }
    t->length = 0;
    t->lines = 0;
    t->changed = 1;
    t->at = t->first;
    t->at_offset = 0;
    t->at_line = 0;
    return t;
}

void text_free(struct text *t)
{
    struct block *b;
    if (t == NULL) {
        return;
    }
    b = t->first;
    while (b) {
        struct block *next = b->next;
        block_free(b);
        b = next;
    }
    free(t);
}

/* --- moving `at`, the block we know the place of --- */

static void rewind_text(struct text *t)
{
    t->at = t->first;
    t->at_offset = 0;
    t->at_line = 0;
}

static void go_next(struct text *t)
{
    t->at_offset += t->at->used;
    t->at_line += t->at->lines;
    t->at = t->at->next;
}

static void go_previous(struct text *t)
{
    t->at = t->at->prev;
    t->at_offset -= t->at->used;
    t->at_line -= t->at->lines;
}

/* Makes `at` the block with the character at this offset; at the end of the text the last block.
   Returns the place inside the block. */
static int locate(struct text *t, int offset)
{
    if (offset < t->at_offset / 2) {
        rewind_text(t);
    }
    while (offset < t->at_offset) {
        go_previous(t);
    }
    while (offset >= t->at_offset + t->at->used && t->at->next) {
        go_next(t);
    }
    return offset - t->at_offset;
}

/* --- changing --- */

static void changed(struct text *t, struct block *b)
{
    b->changed = 1;
    t->changed = 1;
}

static void link_after(struct block *b, struct block *added)
{
    added->prev = b;
    added->next = b->next;
    if (b->next) {
        b->next->prev = added;
    }
    b->next = added;
}

static void free_chain(struct block *b)
{
    while (b) {
        struct block *next = b->next;
        block_free(b);
        b = next;
    }
}

/* Gives the characters from `where` on to a new block behind this one. */
static void split(struct block *b, int where, struct block *tail)
{
    tail->used = b->used - where;
    memcpy(tail->text, b->text + where, tail->used);
    tail->lines = count_lines(tail->text, tail->used);
    b->used = where;
    b->lines -= tail->lines;
    link_after(b, tail);
}

/* A full block gives characters to a neighbour that has room, half of that room, before a new block is made.
   Without this a large file that grows a little in every line would soon need twice the memory.
   Returns 0 when that would not make enough room for `count` characters. */
static int share(struct text *t, struct block *b, int count)
{
    struct block *p = b->prev;
    struct block *n = b->next;
    int moved = p ? (BLOCK_TEXT - p->used) / 2 : 0;
    int lines;
    if (moved >= count && moved >= BLOCK_TEXT / 9) {       /* the beginning goes to the block before */
        memcpy(p->text + p->used, b->text, moved);
        lines = count_lines(b->text, moved);
        memmove(b->text, b->text + moved, b->used - moved);
        if (b == t->at) {
            t->at_offset += moved;
            t->at_line += lines;
        }
        n = b;
    } else {
        moved = n ? (BLOCK_TEXT - n->used) / 2 : 0;
        if (moved < count || moved < BLOCK_TEXT / 9) {
            return 0;
        }
        memmove(n->text + moved, n->text, n->used);        /* the end goes to the block behind */
        memcpy(n->text, b->text + b->used - moved, moved);
        lines = -count_lines(n->text, moved);
        moved = -moved;
        p = b;
    }
    p->used += moved;
    p->lines += lines;
    n->used -= moved;
    n->lines -= lines;
    changed(t, p);
    changed(t, n);
    return 1;
}

int text_insert(struct text *t, int offset, const char *s, int count)
{
    int where = locate(t, offset);
    struct block *b = t->at;
    struct block *spare = NULL;
    int lines = 0;
    int needed;
    if (count <= 0) {
        return 1;
    }
    if (b->used + count <= BLOCK_TEXT) {
        memmove(b->text + where + count, b->text + where, b->used - where);
        memcpy(b->text + where, s, count);
        lines = count_lines(s, count);
        b->used += count;
        b->lines += lines;
        t->length += count;
        t->lines += lines;
        changed(t, b);
        return 1;
    }
    if (count <= BLOCK_TEXT / 9 && b->used > BLOCK_TEXT / 2 && share(t, b, count)) {
        return text_insert(t, offset, s, count);           /* now there is room on both sides */
    }
    /* All blocks that can be needed come first, so that a failure changes nothing: one for the rest of this
       block, and enough for the new characters. */
    needed = count / BLOCK_TEXT + 2;
    while (needed-- > 0) {
        struct block *more = block_new();
        if (more == NULL) {
            free_chain(spare);
            return 0;
        }
        more->next = spare;
        spare = more;
    }
    if (where < b->used) {
        struct block *tail = spare;
        spare = spare->next;
        split(b, where, tail);
        changed(t, tail);
    }
    changed(t, b);
    t->length += count;
    while (count > 0) {
        int part = BLOCK_TEXT - b->used;
        if (part > count) {
            part = count;
        }
        memcpy(b->text + b->used, s, part);
        lines = count_lines(s, part);
        b->used += part;
        b->lines += lines;
        t->lines += lines;
        s += part;
        count -= part;
        if (count > 0) {
            struct block *more = spare;
            spare = spare->next;
            link_after(b, more);
            b = more;
        }
    }
    free_chain(spare);
    return 1;
}

/* Joins a block with the next one when both together leave room for typing. */
static void join(struct text *t, struct block *b)
{
    struct block *gone = b->next;
    if (gone == NULL || b->used + gone->used > BLOCK_TEXT * 3 / 4) {
        return;
    }
    memcpy(b->text + b->used, gone->text, gone->used);
    b->used += gone->used;
    b->lines += gone->lines;
    b->next = gone->next;
    if (b->next) {
        b->next->prev = b;
    }
    changed(t, b);
    block_free(gone);
}

void text_delete(struct text *t, int offset, int count)
{
    int where = locate(t, offset);
    struct block *b = t->at;
    if (count > t->length - offset) {
        count = t->length - offset;
    }
    t->length -= count > 0 ? count : 0;
    while (count > 0) {
        int part = b->used - where;
        int lines;
        if (part > count) {
            part = count;
        }
        lines = part == b->used ? b->lines : count_lines(b->text + where, part);
        memmove(b->text + where, b->text + where + part, b->used - where - part);
        b->used -= part;
        b->lines -= lines;
        t->lines -= lines;
        count -= part;
        changed(t, b);
        if (b != t->at && b->used == 0) {
            struct block *gone = b;
            b = b->prev;
            b->next = gone->next;
            if (gone->next) {
                gone->next->prev = b;
            }
            block_free(gone);
        }
        b = b->next;
        where = 0;
    }
    join(t, t->at);
    if (t->at->prev) {
        go_previous(t);
        join(t, t->at);
    }
}

/* Both at once. Inside one block this needs no memory and splits nothing, so that changing a word in every line
   of a large file does not leave a chain of half empty blocks. */
int text_replace(struct text *t, int offset, int remove, const char *s, int insert)
{
    int where = locate(t, offset);
    struct block *b = t->at;
    int lines;
    if (remove > t->length - offset) {
        remove = t->length - offset;
    }
    if (remove == 0) {
        return text_insert(t, offset, s, insert);
    }
    if (insert == 0 || where + remove > b->used || b->used - remove + insert > BLOCK_TEXT) {
        if (!text_insert(t, offset + remove, s, insert)) {                     /* first what can fail */
            return 0;
        }
        text_delete(t, offset, remove);
        return 1;
    }
    lines = count_lines(s, insert) - count_lines(b->text + where, remove);
    memmove(b->text + where + insert, b->text + where + remove, b->used - where - remove);
    memcpy(b->text + where, s, insert);
    b->used += insert - remove;
    b->lines += lines;
    t->length += insert - remove;
    t->lines += lines;
    changed(t, b);
    return 1;
}

struct block *text_append_block(struct text *t)
{
    struct block *last = t->at;
    struct block *b;
    if (last->used == 0) {
        return last;
    }
    b = block_new();
    if (b) {
        link_after(last, b);
        go_next(t);
    }
    return b;
}

void text_loaded(struct text *t, struct block *b, int used, int lines)
{
    b->used = used;
    b->lines = lines;
    t->length += used;
    t->lines += b->lines;
}

/* --- reading --- */

char *text_after(struct text *t, int offset, int *count)
{
    int where = locate(t, offset);
    *count = t->at->used - where;
    return t->at->text + where;
}

char *text_before(struct text *t, int offset, int *count)
{
    int where = 0;
    if (offset > 0) {
        where = locate(t, offset - 1) + 1;
    }
    *count = where;
    return t->at->text;
}

int text_copy(struct text *t, int offset, char *to, int count)
{
    int copied = 0;
    while (copied < count && offset < t->length) {
        int part;
        char *from = text_after(t, offset, &part);
        if (part > count - copied) {
            part = count - copied;
        }
        memcpy(to + copied, from, part);
        copied += part;
        offset += part;
    }
    return copied;
}

int text_char(struct text *t, int offset)
{
    int where;
    if (offset < 0 || offset >= t->length) {
        return '\n';
    }
    where = locate(t, offset);
    return t->at->text[where];
}

int text_line_of(struct text *t, int offset)
{
    int where = locate(t, offset);
    return t->at_line + count_lines(t->at->text, where);
}

int text_line_start(struct text *t, int line)
{
    char *p;
    int left;
    if (line > t->lines) {
        line = t->lines;
    }
    if (line <= 0) {
        return 0;
    }
    /* Look for the block with the line feed number `line`. */
    if (line <= t->at_line / 2) {
        rewind_text(t);
    }
    while (line <= t->at_line) {
        go_previous(t);
    }
    while (line > t->at_line + t->at->lines) {
        go_next(t);
    }
    p = t->at->text;
    left = line - t->at_line;
    while (left > 0) {
        if (*p++ == '\n') {
            left--;
        }
    }
    return t->at_offset + (p - t->at->text);
}

int text_start(struct text *t, int offset)
{
    while (offset > 0) {
        int count;
        char *from = text_before(t, offset, &count);
        char *p = from + count;
        while (p > from) {
            if (*--p == '\n') {
                return offset - (from + count - p) + 1;
            }
        }
        offset -= count;
    }
    return 0;
}

int text_end(struct text *t, int offset)
{
    while (offset < t->length) {
        int count;
        char *from = text_after(t, offset, &count);
        char *p = from;
        char *end = from + count;
        while (p < end) {
            if (*p++ == '\n') {
                return offset + (p - from) - 1;
            }
        }
        offset += count;
    }
    return t->length;
}
