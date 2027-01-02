/* stdio.c - buffered files. A system call costs hundreds of cycles, so trytes are collected in a buffer.

   In a program with several threads each call has the file for itself: f->lost is its lock. A thread that has stdin or stderr
   may take stdout too, never the other way round, and the list of files comes before the files in it. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <limits.h>
#include "internal.h"

/* The three files every program starts with. stderr is written after every call (bylines = 2). */
FILE __stdfiles[3] = {
    { 0, NULL, 0, 0, 0, 0, 0, 0, 0, 0, NULL },
    { 1, NULL, 0, 0, 0, 0, -1, 0, 0, 0, NULL },
    { 2, NULL, 0, 0, 0, 0, 2, 0, 0, 0, NULL }
};

/* When nobody can take a program's output any more (the other end of a pipe is gone, the disk is full),
   carrying on is pointless, so the program ends. The shell clears this: it must survive. */
int __end_on_lost_output = 1;

static FILE *open_files;                   /* those from fopen */
static int list;                           /* the lock of it */

static void flush_files(void)
{
    fflush(NULL);
}

static int get_buffer(FILE *f)
{
    if (f->buffer) {
        return 1;
    }
    f->buffer = malloc(BUFSIZ);
    f->size = BUFSIZ;
    __flush_files = flush_files;           /* from now on exit() has something to flush */
    return f->buffer != NULL;
}

static int empty(FILE *f);

static void empty_stdout(void)
{
    __enter(&stdout->lost);
    empty(stdout);
    __leave(&stdout->lost);
}

/* Hands trytes to the system. */
static int write_out(FILE *f, const char *from, int count)
{
    int done = 0;
    if (f == stderr && stdout->writing && stdout->pos > 0) {
        empty_stdout();                    /* messages appear in the order in which they were printed */
    }
    while (done < count) {
        int written = __syscall(SYS_WRITE, f->handle, (int)(from + done), count - done, 0);
        if (written <= 0) {
            f->error = 1;
            f->pos = 0;
            errno = written;
            if (f == stdout && __end_on_lost_output) {
                if (written == E_DISKFULL) {
                    __syscall(SYS_WRITE, 2, (int)"The disk is full\n", 17, 0);
                }
                _exit(EXIT_FAILURE);
            }
            return EOF;
        }
        done += written;
    }
    return 0;
}

/* Writes the buffer out. */
static int empty(FILE *f)
{
    int result = write_out(f, f->buffer, f->pos);
    f->pos = 0;
    return result;
}

/* Gets ready to write: gives back what was read ahead, so that the file position is right. */
static int start_writing(FILE *f)
{
    if (!get_buffer(f)) {
        return 0;
    }
    if (f->pos < f->end) {
        __syscall(SYS_SEEK, f->handle, f->pos - f->end, SEEK_CUR, 0);
    }
    f->pos = 0;
    f->end = 0;
    f->writing = 1;
    if (f->bylines < 0) {
        /* Only files can seek. A console or a pipe has someone waiting for each line. */
        f->bylines = __syscall(SYS_SEEK, f->handle, 0, SEEK_CUR, 0) < 0;
    }
    return 1;
}

/* Called after a piece of output: decides whether it must become visible now. */
static void settle(FILE *f)
{
    if (f->pos > 0 && (f->bylines == 2 || f->bylines == 1 && memchr(f->buffer, '\n', f->pos))) {
        empty(f);
    }
}

/* Puts trytes into the buffer without looking for line ends. Shared by fwrite, fputs and printf. */
void __put(FILE *f, const char *from, int count)
{
    if (f->handle < 0) {                   /* a string: keep what fits, count the rest */
        int room = f->size - f->pos;
        int kept = count < room ? count : room;
        memcpy(f->buffer + f->pos, from, kept);
        f->pos += kept;
        f->lost += count - kept;
        return;
    }
    if (!f->writing && !start_writing(f)) {
        write_out(f, from, count);         /* no memory for a buffer: slow, but nothing is lost */
        return;
    }
    while (count > 0) {
        int part = f->size - f->pos;
        if (f->pos == 0 && count >= f->size) {
            part = count - count % f->size;
            write_out(f, from, part);      /* large pieces do not need the buffer */
            from += part;
            count -= part;
            continue;
        }
        if (part > count) {
            part = count;
        }
        memcpy(f->buffer + f->pos, from, part);
        f->pos += part;
        from += part;
        count -= part;
        if (f->pos == f->size) {
            empty(f);
        }
    }
}

void __settle(FILE *f)
{
    if (f->handle >= 0) {
        settle(f);
    }
}

/* Reads the next piece into the buffer. Returns 0 at the end of the file. */
static int fill(FILE *f)
{
    int count;
    if (f->eof) {
        return 0;
    }
    if (!get_buffer(f)) {
        f->error = 1;                      /* not the end of the file */
        return 0;
    }
    if (f->writing) {
        empty(f);
        f->writing = 0;
    }
    if (f == stdin && stdout->pos > 0 && stdout->writing) {
        empty_stdout();                    /* show the question before waiting for the answer */
    }
    count = __syscall(SYS_READ, f->handle, (int)f->buffer, f->size, 0);
    f->pos = 0;
    f->end = count > 0 ? count : 0;
    if (count == 0) {
        f->eof = 1;
    }
    if (count < 0) {
        f->error = 1;
        errno = count;
    }
    return count > 0;
}

FILE *fdopen(int handle, const char *mode)
{
    FILE *f = calloc(1, sizeof(FILE));
    if (f == NULL) {
        return NULL;
    }
    f->handle = handle;
    f->bylines = mode[0] == 'r' ? 0 : -1;
    __enter(&list);
    f->next = open_files;
    open_files = f;
    __leave(&list);
    return f;
}

FILE *fopen(const char *path, const char *mode)
{
    int kind = mode[0] == 'w' ? O_CREATE : mode[0] == 'a' ? O_APPEND : strchr(mode, '+') ? O_RDWR : O_READ;
    int handle = __syscall(SYS_OPEN, (int)path, kind, 0, 0);
    FILE *f;
    if (handle < 0) {
        errno = handle;
        return NULL;
    }
    f = fdopen(handle, mode);
    if (f == NULL) {
        __syscall(SYS_CLOSE, handle, 0, 0, 0);
    }
    return f;
}

int fflush(FILE *f)
{
    int result = 0;
    if (f == NULL) {
        int i;
        for (i = 0; i < 3; i++) {
            fflush(&__stdfiles[i]);
        }
        __enter(&list);
        for (f = open_files; f; f = f->next) {
            fflush(f);
        }
        __leave(&list);
        return 0;
    }
    if (f->writing && f->pos > 0) {        /* first without the lock: another thread may be waiting for a key in there */
        __enter(&f->lost);
        result = empty(f);
        __leave(&f->lost);
    }
    return result;
}

int fclose(FILE *f)
{
    int result;
    int closed;
    FILE **link = &open_files;
    FILE *listed;
    __enter(&list);
    while (*link && *link != f) {
        link = &(*link)->next;
    }
    listed = *link;                        /* NULL for stdin, stdout and stderr */
    if (listed) {
        *link = f->next;
    }
    __leave(&list);
    result = fflush(f);
    closed = __syscall(SYS_CLOSE, f->handle, 0, 0, 0);
    if (closed < 0) {                      /* a file that is replaced can find out here that the disk is full */
        errno = closed;
        result = EOF;
    }
    free(f->buffer);
    f->buffer = NULL;
    f->writing = 0;
    f->pos = 0;
    f->end = 0;
    free(listed);
    return result;
}

/* --- input --- */

static int first_of_next(FILE *f)
{
    return fill(f) ? f->buffer[f->pos++] : EOF;
}

static int get_shared(FILE *f)
{
    int c;
    (*__lock)(&f->lost);
    c = f->writing || f->pos >= f->end ? first_of_next(f) : f->buffer[f->pos++];
    (*__unlock)(&f->lost);
    return c;
}

/* 2027-01-01: getc, putc, fgetc and fputc are in chars.asm. This is what getc does when the buffer is empty or there are several threads. */
int __getc_rest(FILE *f)
{
    if (__lock) {
        return get_shared(f);
    }
    return f->writing || f->pos >= f->end ? first_of_next(f) : f->buffer[f->pos++];
}

int getchar(void)
{
    return getc(stdin);
}

int ungetc(int c, FILE *f)
{
    __enter(&f->lost);
    if (c == EOF || f->writing || !get_buffer(f) || f->pos == 0 && f->end == f->size) {
        c = EOF;
    } else {
        if (f->pos == 0) {                 /* nothing was read since the last fseek: make room in front */
            memmove(f->buffer + 1, f->buffer, f->end);
            f->end++;
            f->pos = 1;
        }
        f->buffer[--f->pos] = c;
    }
    __leave(&f->lost);
    return c;
}

int fread(void *to, int size, int count, FILE *f)
{
    char *p = to;
    int wanted = size * count;
    int done = 0;
    __enter(&f->lost);
    while (done < wanted) {
        int part;
        if (f->writing || f->pos >= f->end) {
            if (!f->writing && f->buffer && !f->eof && f != stdin && wanted - done >= f->size) {
                part = wanted - done;      /* as in __put: only the rest goes through the buffer */
                part = __syscall(SYS_READ, f->handle, (int)(p + done), part - part % f->size, 0);
                if (part > 0) {
                    done += part;
                    continue;
                }
                if (part == 0) {
                    f->eof = 1;            /* do not ask again: a console says it only once */
                    break;
                }
            }
            if (!fill(f)) {
                break;
            }
        }
        part = f->end - f->pos;
        if (part > wanted - done) {
            part = wanted - done;
        }
        memcpy(p + done, f->buffer + f->pos, part);
        f->pos += part;
        done += part;
    }
    __leave(&f->lost);
    return size > 0 ? done / size : 0;
}

/* The rest of a line with its end, but at most room trytes: how many there were, 0 at the end of the file. */
int __line(FILE *f, char *line, int room)
{
    int used = 0;
    __enter(&f->lost);
    while (used < room) {
        int part;
        char *end;
        if ((f->writing || f->pos >= f->end) && !fill(f)) {
            break;
        }
        part = f->end - f->pos;
        if (part > room - used) {
            part = room - used;
        }
        end = memchr(f->buffer + f->pos, '\n', part);
        if (end) {
            part = end + 1 - (f->buffer + f->pos);
        }
        memcpy(line + used, f->buffer + f->pos, part);
        f->pos += part;
        used += part;
        if (end) {
            break;
        }
    }
    __leave(&f->lost);
    return used;
}

char *fgets(char *line, int size, FILE *f)
{
    int used = __line(f, line, size - 1);
    line[used] = 0;
    return used ? line : NULL;
}

char *gets_s(char *line, int size)
{
    int length;
    if (fgets(line, size, stdin) == NULL) {
        return NULL;
    }
    length = strlen(line);
    while (length > 0 && (line[length - 1] == '\n' || line[length - 1] == '\r')) {
        line[--length] = 0;
    }
    return line;
}

/* --- output --- */

/* What putc and puts do when the program has several threads. */
static int put_shared(FILE *f, const char *text, int count, int c)
{
    char one = c;
    __enter(&f->lost);
    __put(f, text, count);
    __put(f, &one, 1);
    if (f->handle >= 0 && (f->bylines == 2 || f->bylines && c == '\n')) {
        empty(f);                          /* what was in the buffer before has no line end */
    }
    __leave(&f->lost);
    return f->error ? EOF : c;
}

/* What putc of chars.asm leaves: the first character, a string, the end of the buffer or of a line, and several threads. */
int __putc_rest(int c, FILE *f)
{
    if (__lock) {
        return put_shared(f, NULL, 0, c);
    }
    if (f->handle < 0) {
        char one = c;
        __put(f, &one, 1);
        return c;
    }
    if (!f->writing && !start_writing(f)) {
        char one = c;
        return write_out(f, &one, 1) ? EOF : c;
    }
    f->buffer[f->pos++] = c;
    if (f->pos == f->size || f->bylines && (c == '\n' || f->bylines == 2)) {
        return empty(f) ? EOF : c;
    }
    return c;
}

int putchar(int c)
{
    return putc(c, stdout);
}

int fputs(const char *s, FILE *f)
{
    __enter(&f->lost);
    __put(f, s, strlen(s));
    __settle(f);
    __leave(&f->lost);
    return f->error ? EOF : 0;
}

int puts(const char *s)
{
    if (__lock) {
        return put_shared(stdout, s, strlen(s), '\n') == EOF ? EOF : 0;
    }
    __put(stdout, s, strlen(s));
    return putc('\n', stdout) == EOF ? EOF : 0;
}

int fwrite(const void *from, int size, int count, FILE *f)
{
    __enter(&f->lost);
    __put(f, from, size * count);
    __settle(f);
    __leave(&f->lost);
    return f->error ? 0 : count;
}

/* --- position and state --- */

int fseek(FILE *f, int offset, int from)
{
    int result;
    __enter(&f->lost);
    if (f->writing) {
        empty(f);
        f->writing = 0;
    } else if (from == SEEK_CUR) {
        offset -= f->end - f->pos;         /* the system is ahead of us by what is still in the buffer */
    }
    f->pos = 0;
    f->end = 0;
    f->eof = 0;
    result = __syscall(SYS_SEEK, f->handle, offset, from, 0);
    __leave(&f->lost);
    if (result < 0) {
        errno = result;
        return -1;
    }
    return 0;
}

int ftell(FILE *f)
{
    int position;
    __enter(&f->lost);
    position = __syscall(SYS_SEEK, f->handle, 0, SEEK_CUR, 0);
    if (position >= 0) {
        position += f->writing ? f->pos : f->pos - f->end;
    } else {
        errno = position;
        position = INT_MIN;
    }
    __leave(&f->lost);
    if (position == INT_MIN) {
        return -1;
    }
    return position < 0 ? 0 : position;    /* after ungetc at the very start */
}

void rewind(FILE *f)
{
    fseek(f, 0, SEEK_SET);
    f->error = 0;
}

int feof(FILE *f)
{
    return f->eof && f->pos >= f->end;
}

int ferror(FILE *f)
{
    return f->error;
}

void clearerr(FILE *f)
{
    f->error = 0;
    f->eof = 0;
}

int fileno(FILE *f)
{
    return f->handle;
}

/* --- names --- */

static int remember(int result)
{
    if (result < 0) {
        errno = result;
        return -1;
    }
    return 0;
}

int remove(const char *path)
{
    return remember(__syscall(SYS_DELETE, (int)path, 0, 0, 0));
}

int rename(const char *from, const char *to)
{
    return remember(__syscall(SYS_RENAME, (int)from, (int)to, 0, 0));
}

void perror(const char *what)
{
    if (what && *what) {
        fprintf(stderr, "%s: ", what);
    }
    fprintf(stderr, "%s\n", strerror(errno));
}
