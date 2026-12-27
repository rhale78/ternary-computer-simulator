/* text.c - memory, names, and reading files.
   A file is read in pieces of nine sectors. Only whole lines are looked at; the start of a line that is cut off at the
   end of a piece moves to the front before the next piece is read. So a token never has to ask whether there is more. */
#include "cc.h"

#define PIECE     6561
#define NAME_MASK 0t1111111
#define NAME_HALF 1093
#define MOST_FILES 243
#define MOST_LINES 29524               /* what fits beside the file number, see LINE_OF */

struct input *input;
char *cursor;
int line;

static struct name *table[2 * NAME_HALF + 1];
static char *files[MOST_FILES];
static int file_count;

/* --- memory --- */

void *get_memory(int size)
{
    void *p = malloc(size);
    if (p == NULL) {
        /* Without memory printf has no buffer to print into. */
        static const char message[] = "CC: There is not enough memory. Close other programs or cut the source into several files.\n";
        fflush(stdout);
        dos_write(1, message, sizeof(message) - 1);
        give_up();
    }
    return p;
}

struct piece {
    struct piece *next;
    int  size;
    char room[1];
};

static struct piece *kept;
static char *next_kept;
static int left;

void *keep(int size)
{
    char *p;
    if (left < size) {
        struct piece *more;
        left = size > 6561 ? size : 6561;
        more = get_memory(sizeof(struct piece) + left);
        more->next = kept;
        kept = more;
        next_kept = more->room;
    }
    p = next_kept;
    next_kept += size;
    left -= size;
    return p;
}

/* Memory for one function: a chain of pieces that is used from the start again for the next one. */
static struct piece *first_piece;
static struct piece *piece;
static char *free_room;
static int free_size;

void *take(int size)
{
    char *p;
    while (free_size < size) {
        struct piece *next = piece ? piece->next : first_piece;
        if (next == NULL) {
            next = get_memory(sizeof(struct piece) + (size > 6561 ? size : 6561));
            next->next = NULL;
            next->size = size > 6561 ? size : 6561;
            if (piece) {
                piece->next = next;
            } else {
                first_piece = next;
            }
        }
        piece = next;
        free_room = piece->room;
        free_size = piece->size;
    }
    p = free_room;
    free_room += size;
    free_size -= size;
    return p;
}

void release(void)
{
    piece = NULL;
    free_size = 0;
}

void take_mark(struct mark *m)
{
    m->piece = piece;
    m->room = free_room;
    m->size = free_size;
}

void take_back(struct mark *m)
{
    piece = m->piece;
    free_room = m->room;
    free_size = m->size;
}

/* Before the next source file: nothing is known any more. */
void forget_all(void)
{
    while (kept) {
        struct piece *next = kept->next;
        free(kept);
        kept = next;
    }
    left = 0;
    memset(table, 0, sizeof(table));
    file_count = 0;
    release();
}

/* --- names --- */

/* Two words with the same hash and length: compared two letters at a time, the last pair may overlap. */
static int same_text(const char *a, const char *b, int length)
{
    const int *p = (const int *)a;
    const int *q = (const int *)b;
    int count = length / 2;
    while (count > 0) {
        if (*p != *q) {
            return 0;
        }
        p++;
        q++;
        count--;
    }
    return a[length - 1] == b[length - 1];
}

struct name *find_name(const char *text, int length, int hash)
{
    struct name **place = &table[(hash @ NAME_MASK) + NAME_HALF];
    struct name *n = *place;
    while (n) {
        if (n->hash == hash && n->length == length && same_text(n->text, text, length)) {
            return n;
        }
        n = n->next;
    }
    n = keep(sizeof(struct name) + length);
    memset(n, 0, sizeof(struct name));
    n->next = *place;
    *place = n;
    n->hash = hash;
    n->length = length;
    memcpy(n->text, text, length);
    n->text[length] = 0;
    return n;
}

struct name *name_of(const char *text)
{
    int hash = 0;
    const char *p;
    for (p = text; *p; p++) {
        hash += (hash << 3) + *p;
    }
    return find_name(text, p - text, hash);
}

void names_start(void)
{
    static const char *keywords[] = {
        "auto", "break", "case", "char", "const", "continue", "default", "do", "else", "enum", "extern", "for", "goto",
        "if", "int", "long", "register", "return", "short", "signed", "sizeof", "static", "struct", "switch", "trit",
        "typedef", "union", "unsigned", "void", "volatile", "while", "branch", "asm", "float", "double", NULL
    };
    for (int i = 0; keywords[i]; i++) {
        name_of(keywords[i])->keyword = i + 1;
    }
}

/* --- files --- */

int file_number(const char *path)
{
    for (int i = 0; i < file_count; i++) {
        if (stricmp(files[i], path) == 0) {
            return i;
        }
    }
    if (file_count == MOST_FILES) {
        fatal("More than %d files.", MOST_FILES);
    }
    files[file_count] = strcpy(keep(strlen(path) + 1), path);
    return file_count++;
}

const char *file_name(int number)
{
    return files[number];
}

int open_input(const char *path)
{
    struct input *next;
    int handle = dos_open(path, O_READ);
    if (handle < 0) {
        return 0;
    }
    if (input) {
        input->cursor = cursor;
        input->line = line;
    }
    next = get_memory(sizeof(struct input));
    next->outer = input;
    next->room = 2 * PIECE + 1;
    next->buffer = get_memory(next->room);
    next->data_end = next->buffer;
    next->lines_end = next->buffer;
    next->handle = handle;
    next->file = file_number(path);
    input = next;
    cursor = next->buffer;
    *cursor = '\n';                    /* line 0, which ends at once */
    line = next->file << 10;
    return 1;
}

void close_input(void)
{
    struct input *old = input;
    input = old->outer;
    if (old->handle >= 0) {
        dos_close(old->handle);
    }
    free(old->buffer);
    free(old);
    if (input) {
        cursor = input->cursor;
        line = input->line;
    }
}

/* Reads the next piece. Returns 0 at the end of the file. */
static int refill(void)
{
    struct input *in = input;
    int rest = in->data_end - in->lines_end;
    int count = 0;
    char *p;
    if (rest + PIECE >= in->room) {    /* a very long line */
        char *larger = get_memory(in->room = 2 * rest + PIECE + 1);
        memcpy(larger, in->lines_end, rest);
        free(in->buffer);
        in->buffer = larger;
    } else if (rest) {
        memcpy(in->buffer, in->lines_end, rest);
    }
    /* The end is looked for at once: a small file is closed again before it includes others, so that deep nesting
       does not run out of handles. */
    while (in->handle >= 0 && count < PIECE) {
        int more = dos_read(in->handle, in->buffer + rest + count, PIECE - count);
        if (more <= 0) {
            dos_close(in->handle);
            in->handle = -1;
        } else {
            count += more;
        }
    }
    if (count == 0) {
        if (rest == 0) {
            in->data_end = in->buffer;
            in->lines_end = in->buffer;
            in->buffer[0] = '\n';
            cursor = in->buffer;
            return 0;
        }
        in->buffer[rest++] = '\n';     /* the last line of a file may lack it */
    }
    p = in->buffer + rest + count;
    in->data_end = p;
    while (p > in->buffer && p[-1] != '\n') {
        p--;
    }
    in->lines_end = p;
    cursor = in->buffer;
    return p > in->buffer || refill();
}

/* Goes to the next line. The rest of the current one is ignored. */
int next_line(void)
{
    char *p = cursor;
    while (*p != '\n') {
        p++;
    }
    p++;
    cursor = p;
    if (p >= input->lines_end && !refill()) {
        return 0;
    }
    if (LINE_OF(line) == MOST_LINES) {
        fatal_at(line, "a file can have %d lines; cut it into several", MOST_LINES);
    }
    line++;
    return 1;
}
