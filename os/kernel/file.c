/* file.c - what a handle can stand for: a file on C: or H:, a console, a pipe, a port of the network,
 * a mutex, the serial port, or nothing at all.
 * A `struct file` is one opening of such a thing. dup() and spawn() share it and count the users. */
#include "kernel.h"

static struct file files[NFILE];

static struct file *new_file(int kind, int mode)
{
    for (int i = 0; i < NFILE; i++) {
        struct file *f = &files[i];
        if (f->refs == 0) {
            kfill(f, 0, sizeof(struct file) / 2);
            f->kind = kind;
            f->mode = mode;
            f->refs = 1;
            return f;
        }
    }
    return NULL;
}

void file_ref(struct file *f)
{
    f->refs++;
}

/* ---------------------------------------------------------------- paths */

static int is_separator(int c)
{
    return c == '\\' || c == '/';
}

/* Appends one part to a path that is `end` long, and returns its new length. "." changes nothing and ".." takes the last
   part away. */
static int add_part(char *out, int end, char *part, int n)
{
    if (n == 1 && part[0] == '.') return end;
    if (n == 2 && part[0] == '.' && part[1] == '.') {
        while (end > 3 && out[end - 1] != '\\') end--;
        if (end > 3) end--;
        out[end] = 0;
        return end;
    }
    if (end + n + 2 > PATHMAX) return E_INVALID;
    if (end > 3) out[end++] = '\\';
    for (char *to = out + end, *last = part + n; part < last; ) *to++ = *part++;
    out[end + n] = 0;
    return end + n;
}

int make_path(char *out, char *path)
{
    if (path == NULL || bad_name(path)) return E_INVALID;
    int drive = upper(this_program->cwd[0]);
    int from_root = 0;
    if (path[0] && path[1] == ':') {
        int wanted = upper(path[0]);
        from_root = wanted != drive;            /* a process has one current directory, on one drive */
        drive = wanted;
        path += 2;
    }
    if (drive != 'C' && drive != 'H') return E_NOTFOUND;
    if (is_separator(*path)) from_root = 1;
    if (from_root) {
        out[0] = drive;
        out[1] = ':';
        out[2] = '\\';
        out[3] = 0;
    }
    else scopy(out, this_program->cwd, PATHMAX);
    int end = slen(out);
    while (*path) {
        if (is_separator(*path)) {
            path++;
            continue;
        }
        char *part = path;
        while (*path && *path != '\\' && *path != '/') path++;
        end = add_part(out, end, part, path - part);
        if (end < 0) return end;
    }
    return drive == 'H';
}

/* ---------------------------------------------------------------- opening and closing */

struct file *file_console(int con)
{
    struct file *f = new_file(F_CONSOLE, O_RDWR);
    if (f) f->con = con;
    return f;
}

struct file *file_of(int kind, int place)
{
    struct file *f = new_file(kind, O_RDWR);
    if (f) f->con = place;
    return f;
}

/* What kind of device the last part of a path names, or 0. */
int device_name(char *path)
{
    static char *names[] = DEVICE_NAMES;
    static int kinds[] = { F_CONSOLE, F_NULL, F_SERIAL };
    char *last = path;
    for (char *p = path; *p; p++) {
        if (is_separator(*p) || *p == ':') last = p + 1;
    }
    for (int i = 0; i < NDEVICE; i++) {
        if (same_name(last, names[i])) return kinds[i];
    }
    return 0;
}

/* What is appended goes to the end, wherever the program has been in the file, as on C:. */
static void host_to_end(struct file *f)
{
    f->pos = host_call(HOST_SEEK, f->host, NULL, NEVER, NULL);      /* a seek past the end stops there */
}

int file_open(char *path, int mode, struct file **result)
{
    char full[PATHMAX];
    int form = mode - mode % 9;                 /* only drive H has any */
    mode %= 9;
    if (path == NULL || bad_name(path) || *path == 0 || mode < 0 || mode > O_APPEND || form < 0 || form > O_TRITS) return E_INVALID;
    int kind = device_name(path);
    int drive = 0;
    if (kind == 0) {
        drive = make_path(full, path);
        if (drive < 0) return drive;
        kind = drive ? F_HOST : F_DISK;
    }
    struct file *f = new_file(kind, mode);
    if (f == NULL) return E_MANYOPEN;
    int status = 0;
    if (kind == F_CONSOLE) f->con = current->console;
    else if (kind == F_SERIAL) status = serial_open(this_program->pid);
    else if (kind == F_DISK) status = tfs_open(full, mode, f);
    else if (kind == F_HOST) {
        status = f->host = host_open(full, mode, form);
        if (status >= 0 && mode == O_APPEND) host_to_end(f);
    }
    if (status < 0) {
        f->refs = 0;
        return status;
    }
    *result = f;
    return 0;
}

int file_close(struct file *f)
{
    if (--f->refs > 0) return 0;
    f->refs = 1;                                /* closing can sleep; keep the slot until it is done */
    int result = 0;
    if (f->kind == F_DISK) result = tfs_close(f);
    else if (f->kind == F_HOST) result = host_call(f->undo ? HOST_DISCARD : HOST_CLOSE, f->host, NULL, f->undo == 2, NULL);
    else if (f->kind == F_NET) net_close(f->con);
    else if (f->kind == F_MUTEX) shared_close(f);
    else if (f->kind == F_INET) inet_close(f->con);
    else if (f->kind == F_SERIAL) serial_close();
    else if (f->kind == F_PIPEIN || f->kind == F_PIPEOUT) {
        struct pipe *p = f->pipe;
        if (f->kind == F_PIPEIN) p->readers--;
        else p->writers--;
        wakeup(p);                              /* the other side learns that nobody is left */
        if (p->readers == 0 && p->writers == 0) {
            mem_free(&kernel_heap, p->data, 1);
            p->data = 0;
        }
    }
    f->kind = F_FREE;
    f->refs = 0;
    return result;
}

/* The next close() by the last one who has the file open brings the old content back. See tfs_undo(). */
int file_undo(struct file *f, int also_new)
{
    if (f->refs != 1) return 0;
    if (f->kind == F_DISK) return tfs_undo(f, also_new);
    if (f->kind != F_HOST || f->mode != O_CREATE) return 0;
    f->undo = 1 + also_new;
    return 1;
}

/* Only for a file that was opened with O_CREATE; all others are just closed, and the answer is E_INVALID. */
int file_discard(struct file *f)
{
    int undone = file_undo(f, 1);
    int result = file_close(f);
    if (undone) return 0;                       /* that not all of it fitted does not matter any more */
    return result == 0 ? E_INVALID : result;
}

/* ---------------------------------------------------------------- pipes */

static struct pipe pipes[NPIPE];

int file_pipe(struct file **ends)
{
    struct pipe *p = NULL;
    for (int i = 0; i < NPIPE; i++) {
        if (pipes[i].data == 0) p = &pipes[i];
    }
    if (p == NULL) return E_MANYOPEN;
    ends[0] = new_file(F_PIPEIN, O_READ);
    if (ends[0] == NULL) return E_MANYOPEN;
    ends[1] = new_file(F_PIPEOUT, O_RDWR);
    if (ends[1] == NULL) {
        ends[0]->refs = 0;
        return E_MANYOPEN;
    }
    p->data = kalloc(PIPESIZE);
    p->readers = p->writers = 1;
    p->head = p->count = 0;
    ends[0]->pipe = p;
    ends[1]->pipe = p;
    return 0;
}

/* Waits until there is something to read. 0 means that all writers are gone. */
static int pipe_read(struct pipe *p, char *buf, int n)
{
    while (p->count == 0) {
        if (p->writers == 0) return 0;
        if (sleep_on(p, 1) < 0) return E_INTR;
    }
    if (n > p->count) n = p->count;
    int first = PIPESIZE - p->head;             /* up to the end of the ring, then from its start */
    if (first > n) first = n;
    kcopy(buf, (void *)(p->data + p->head), first);
    kcopy(buf + first, (void *)p->data, n - first);
    p->head = (p->head + n) % PIPESIZE;
    p->count -= n;
    wakeup(p);
    return n;
}

static int pipe_write(struct pipe *p, char *buf, int n)
{
    int done = 0;
    while (done < n) {
        if (p->readers == 0) return E_FAILED;
        if (p->count == PIPESIZE) {
            if (sleep_on(p, 1) < 0) return E_INTR;
            continue;
        }
        int tail = (p->head + p->count) % PIPESIZE;
        int part = tail < p->head ? p->head - tail : PIPESIZE - tail;
        if (part > n - done) part = n - done;
        kcopy((void *)(p->data + tail), buf + done, part);
        p->count += part;
        done += part;
        wakeup(p);
    }
    return done;
}

/* ---------------------------------------------------------------- reading, writing, seeking */

int file_read(struct file *f, char *buf, int n)
{
    if (n <= 0) return n < 0 ? E_INVALID : 0;
    switch (f->kind) {
        case F_CONSOLE: return con_readline(&consoles[f->con], buf, n);
        case F_NULL: return 0;
        case F_DISK: return tfs_read(f, buf, n);
        case F_PIPEIN: return pipe_read(f->pipe, buf, n);
        case F_SERIAL: return serial_receive(buf, n, -1);
        case F_HOST: {
            int count = host_call(HOST_READ, f->host, buf, n, NULL);
            if (count > 0) f->pos += count;
            return count;
        }
    }
    return E_DENIED;
}

int file_write(struct file *f, char *buf, int n)
{
    if (n <= 0) return n < 0 ? E_INVALID : 0;
    if (f->mode == O_READ) return E_DENIED;
    switch (f->kind) {
        case F_CONSOLE: return con_write(&consoles[f->con], buf, n);
        case F_NULL: return n;
        case F_DISK: return tfs_write(f, buf, n);
        case F_PIPEOUT: return pipe_write(f->pipe, buf, n);
        case F_SERIAL: return serial_send(buf, n);
        case F_HOST: {
            if (f->mode == O_APPEND) host_to_end(f);
            int count = host_call(HOST_WRITE, f->host, buf, n, NULL);
            if (count > 0) f->pos += count;
            return count;
        }
    }
    return E_DENIED;
}

/* The bridge does not tell how long a text file is, so its end is found by reading. */
static int host_size(struct file *f)
{
    char skip[243];
    int size = 0;
    int count;
    if (host_call(HOST_SEEK, f->host, NULL, 0, NULL) < 0) return E_FAILED;
    while ((count = host_call(HOST_READ, f->host, skip, 243, NULL)) > 0) size += count;
    return size;
}

int file_seek(struct file *f, int offset, int from)
{
    if (f->kind == F_CONSOLE) return E_DENIED;  /* the only kind that says this, so programs can recognise it */
    if (f->kind != F_DISK && f->kind != F_HOST) return E_INVALID;
    int target = offset;
    if (from == SEEK_CUR) target += f->pos;
    else if (from == SEEK_END) target += f->kind == F_DISK ? tfs_size(f) : host_size(f);
    else if (from != SEEK_SET) return E_INVALID;
    if (target < 0) return E_INVALID;
    if (f->kind == F_HOST) {
        target = host_call(HOST_SEEK, f->host, NULL, target, NULL);
        if (target < 0) return target;
    }
    f->pos = target;
    return target;
}
