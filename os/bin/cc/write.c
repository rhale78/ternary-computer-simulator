/* write.c - the assembly text. */
#include "cc.h"

int unreachable;

static int waiting;                    /* the label of a JMP that is only written if something else follows first */
static char asked[2187];               /* by number: somebody jumps to this label */

void settle(void)
{
    if (waiting) {
        put("\tJMP\t.L");
        put_number(waiting);
        put_character('\n');
        ask_label(waiting);
        waiting = 0;
    }
}

static char piece[6561];
static int filled;
static int handle = -1;
static const char *writing;
static int escaped_file;               /* the file whose name is in escaped */

void open_output(const char *path)
{
    writing = path;
    filled = 0;
    escaped_file = -1;
    handle = dos_open(path, O_CREATE);
    if (handle < 0) {
        fatal("Cannot write %s: %s.", path, strerror(handle));
    }
}

static void flush(void)
{
    if (filled && handle >= 0) {
        int written = dos_write(handle, piece, filled);
        if (written != filled) {
            filled = 0;
            fatal("Cannot write %s: %s.", writing, strerror(written < 0 ? written : E_DISKFULL));
        }
    }
    filled = 0;
}

/* Without good the file goes away again, and an older one of that name stays.
   Removed 2026-12-24: on drive H the text went to NAME.$$$ first and got its name with dos_replace(). Drive H now keeps the
   old file by itself until the new one is closed, as drive C does. */
void close_output(int good)
{
    int old = handle;
    int result;
    if (handle < 0) {
        return;
    }
    if (good) {
        flush();
    }
    handle = -1;
    result = good ? dos_close(old) : dos_discard(old);
    if (good && result < 0) {
        fatal("Cannot write %s: %s.", writing, strerror(result));
    }
}

void put_character(int c)
{
    if (filled == sizeof(piece)) {
        flush();
    }
    piece[filled++] = c;
}

void put(const char *text)
{
    char *p = piece + filled;
    char *end = piece + sizeof(piece);
    int c;
    while ((c = *text++) != 0) {
        if (p == end) {
            filled = p - piece;
            flush();
            p = piece;
        }
        *p++ = c;
    }
    filled = p - piece;
}

void put_number(int n)
{
    char digits[14];
    char *p = digits + 13;
    if (n < 0) {
        put_character('-');
        n = -n;
    }
    if (n < 10) {
        put_character('0' + n);
        return;
    }
    *p = 0;
    while (n) {
        int tenth = n / 10;
        *--p = '0' + n - tenth * 10;
        n = tenth;
    }
    put(p);
}

/* --- operands --- */

static const char *const names[] = { "SP", "FP", "Y", "X", "A", "B", "C", "D", "E" };
#define NAME(r) names[(r) + 4]

void put_register(int r)
{
    put(NAME(r));
}

/* x, a, sp ... would be read as registers without an @ before them. */
static int looks_like_register(const char *s)
{
    int c = *s;
    if (s[1] == 0) {
        return c >= 'a' && c <= 'e' || c >= 'A' && c <= 'E' || c == 'x' || c == 'X' || c == 'y' || c == 'Y';
    }
    return s[2] == 0 && (s[1] == 'p' || s[1] == 'P') && (c == 's' || c == 'S' || c == 'f' || c == 'F');
}

static void put_name(struct sym *s, int using)
{
    if (s->kind == S_GLOBAL && s->name == NULL && s->at == 0) {
        put("__str_");
        put(unit);
        put_character('_');
        put_number(s->value);
        return;
    }
    if (using && looks_like_register(s->label)) {
        put_character('@');
    }
    put(s->label);
}

void put_offset(int offset)
{
    if (offset > 0) {
        put_character('+');
    }
    if (offset) {
        put_number(offset);
    }
}

void put_symbol(struct sym *s, int offset)
{
    put_name(s, 1);
    put_offset(offset);
}

static void begin(const char *op, int r)
{
    put_character('\t');
    put(op);
    put_character('\t');
    put(NAME(r));
}

/* --- instructions --- */

void op_plain(const char *op)
{
    if (!unreachable) {
        SAY_PLACES();
        put_character('\t');
        put(op);
        put_character('\n');
    }
}

void op_one(const char *op, int r)
{
    if (!unreachable) {
        SAY_PLACES();
        begin(op, r);
        put_character('\n');
        CHANGED(op, r);
    }
}

void op_two(const char *op, int to, int from)
{
    if (!unreachable) {
        SAY_PLACES();
        begin(op, to);
        put(", ");
        put(NAME(from));
        put_character('\n');
        CHANGED(op, to);
    }
}

/* DJNZ C, .L4 */
void op_label(const char *op, int r, int label)
{
    if (!unreachable) {
        SAY_PLACES();
        begin(op, r);
        put(", .L");
        put_number(label);
        put_character('\n');
    }
}

/* CALL [A] */
void op_through(const char *op, int r)
{
    if (!unreachable) {
        SAY_PLACES();
        put_character('\t');
        put(op);
        put("\t[");
        put(NAME(r));
        put("]\n");
    }
}

void op_number(const char *op, int to, int from, int number)
{
    if (!unreachable) {
        SAY_PLACES();
        begin(op, to);
        put(", ");
        if (from != to) {
            put(NAME(from));
            put(", ");
        }
        put_number(number);
        put_character('\n');
        CHANGED(op, to);
    }
}

void op_address(const char *op, int to, struct sym *s, int offset)
{
    if (!unreachable) {
        SAY_PLACES();
        begin(op, to);
        put(", ");
        put_symbol(s, offset);
        put_character('\n');
        CHANGED(op, to);
    }
}

/* The name of the code that ends the program after a failed index check in this file. */
void put_helper(int file)
{
    put("__bounds_");
    put(unit);
    put_character('_');
    put_number(file);
}

void call_helper(int file)
{
    if (!unreachable) {
        SAY_PLACES();
        put("\tCALL\t");
        put_helper(file);
        put_character('\n');
        unreachable = 1;               /* it does not come back */
    }
}

/* LD A, [X+4]: before and after are what stands around the brackets. base is R_NONE for a fixed address. */
void op_memory(const char *op, int r, const char *before, int base, struct sym *s, int offset, const char *after)
{
    int is_store = op[0] == 'S' && op[1] != 'W' || op[0] == 'O';        /* 2026-12-26: SWP is written like LD */
    if (unreachable) {
        return;
    }
    SAY_PLACES();
    if (is_store) {
        put_character('\t');
        put(op);
        put_character('\t');
    } else {
        begin(op, r);
        put(", ");
    }
    put(before);
    put_character('[');
    if (base != R_NONE) {
        put(NAME(base));
        if (s) {
            put_character('+');
        }
    }
    if (s) {
        put_name(s, 1);
    }
    if (base == R_NONE && s == NULL) {
        put_number(offset);
    } else {
        put_offset(offset);
    }
    put_character(']');
    put(after);
    if (is_store) {
        put(", ");
        put(NAME(r));
    }
    put_character('\n');
    if (!is_store) {
        CHANGED(op, r);
    }
}

void jump(const char *op, int label)
{
    if (unreachable) {
        return;
    }
    SAY_PLACES();
    note_jump(label);
    if (op[1] == 'M') {
        waiting = label;
        unreachable = 1;
        return;
    }
    ask_label(label);
    put_character('\t');
    put(op);
    put("\t.L");
    put_number(label);
    put_character('\n');
}

/* BR3: behind this instruction it goes on when the sign is 0. */
void jump_three(int less, int greater)
{
    if (!unreachable) {
        SAY_PLACES();
        ask_label(less);
        ask_label(greater);
        note_jump(less);
        note_jump(greater);
        put("\tBR3\t.L");
        put_number(less);
        put(", .L");
        put_number(greater);
        put_character('\n');
    }
}

/* For places that are jumped to from below or through a table. */
void ask_label(int label)
{
    if (label < sizeof(asked)) {
        asked[label] = 1;
    }
}

/* The numbers start again in every function. */
void forget_labels(void)
{
    memset(asked, 0, sizeof(asked));
}

void place_label(int label)
{
    note_label(label, !unreachable);
    if (waiting == label) {
        waiting = 0;                   /* a jump to the next instruction */
        unreachable = 0;
    }
    if (label < sizeof(asked) && !asked[label]) {
        return;
    }
    settle();
    put(".L");
    put_number(label);
    put(":\n");
    unreachable = 0;
}

void begin_block(struct sym *s, const char *section)
{
    settle();
    unreachable = 0;
    put("\n\t.func\t");
    put_name(s, 0);
    put("\n\t");
    put(section);
    put_character('\n');
    if (s->kind != S_FUNCTION) {
        put_name(s, 0);
        put(":\n");
    }
}

static int known;
static char escaped[2 * PATH_MAX];

/* Tells the assembler which line the next instructions come from. */
void put_line(int at)
{
    if (at == 0) {
        known = 0;                     /* a new function */
        return;
    }
    if (at == known || unreachable) {
        return;
    }
    known = at;
    if (FILE_OF(at) != escaped_file) {
        char *to = escaped;
        const char *from;
        escaped_file = FILE_OF(at);
        for (from = file_name(escaped_file); *from; from++) {
            if (*from == '\\') {
                *to++ = '\\';
            }
            *to++ = *from;
        }
        *to = 0;
    }
    put("\t.line\t");
    put_number(LINE_OF(at));
    put(" \"");
    put(escaped);
    put("\"\n");
}
