/* exec.c - loading a program and starting it.
 *
 * The program is linked as if it began at address 0. The loader picks a free block of memory, copies the
 * image there, and adds the block's address to every word that the relocation table names.
 *
 *   base                                                             base + size
 *   | image: code, constants | variables (zeroed) | ... stack  <- SP | argument strings |
 */
#include "kernel.h"

/* The first 27 trytes of an .EXE file. */
struct exe_header {
    char magic[2];
    int version, entry, image, bss, stack, relocations, text;
    int trusted;            /* not 0: it needs instructions or memory that ordinary programs may not use */
    char other[4];          /* what WIN and WHICH want to know */
    char libraries;         /* how many shared libraries it uses; their records stand behind the relocations */
    int variables;          /* trytes that the variables of these need together */
    char reserved[2];
};

#define RELOC_CHUNK 351     /* words, so that a chunk fits in one read of 702 trytes */
#define ARGS_MAX    19683   /* arguments and environment of one program together */

static struct exe_header header;        /* these are shared, so loading happens under a lock */
static int reloc[RELOC_CHUNK];
static struct library_record record;
static struct binding bound[NBINDING + 1];      /* the libraries of the program that is being loaded */
static char full_path[PATHMAX];

/* Tells the debugger on the real computer what happens. It reads the block while we write the port. */
void announce(int kind, struct proc *p, char *path)
{
    int f = irq_off();
    announce_now(kind, p, path);
    irq_restore(f);
}

/* The same when interrupts are off already, as in schedule(). */
static struct { int kind, pid, base; char *path; int size; } event;

void announce_now(int kind, struct proc *p, char *path)
{
    int base = p->base;
    event.kind = kind;
    event.pid = p->pid;
    event.base = base;
    event.path = path;
    event.size = p->stackfloor - base;
    __out(PORT_EVENT, (int)&event);
}

/* The code of a shared library has come (1) or is gone (2). Its "process" is its address as a negative number. */
void announce_library(int kind, int base, int size, char *path)
{
    int f = irq_off();
    event.kind = kind;
    event.pid = -base;
    event.base = base;
    event.path = path;
    event.size = size;
    __out(PORT_EVENT, (int)&event);
    irq_restore(f);
}

static int read_header(struct file *f)
{
    if (file_read(f, (char *)&header, sizeof(struct exe_header)) != sizeof(struct exe_header)) return E_FORMAT;
    if (header.magic[0] != 'T' || header.magic[1] != 'X' || header.version != 1) return E_FORMAT;
    if (header.image <= 0 || header.bss < 0 || header.stack < 0 || header.relocations < 0) return E_FORMAT;
    if (header.entry < 0 || header.entry >= header.image) return E_FORMAT;
    if (header.relocations > header.image) return E_FORMAT;
    if (header.libraries < 0 || header.libraries > NBINDING || header.variables < 0 || header.variables > UPPER_SIZE) return E_FORMAT;
    /* Each part alone must fit, or their sum could overflow and look small. */
    if (header.image > UPPER_SIZE || header.bss > UPPER_SIZE || header.stack > UPPER_SIZE) return E_NOMEM;
    return 0;
}

int read_all(struct file *f, char *to, int n)
{
    while (n > 0) {
        int count = file_read(f, to, n);
        if (count <= 0) return E_FORMAT;
        to += count;
        n -= count;
    }
    return 0;
}

/* The next words of the file say where in the image something has to be added. */
static int adjust(struct file *f, int base, int left, int distance)
{
    if (left < 0 || left > header.image) return E_FORMAT;
    while (left > 0) {
        int n = left < RELOC_CHUNK ? left : RELOC_CHUNK;
        if (read_all(f, (char *)reloc, 2 * n) < 0) return E_FORMAT;
        for (int i = 0; i < n; i++) {
            if (reloc[i] < 0 || reloc[i] > header.image - 2) return E_FORMAT;
            *(int *)(base + reloc[i]) += distance;
        }
        left -= n;
    }
    return 0;
}

/* The shared libraries, in the order of the file: each one behind those that it needs itself. */
static int join_libraries(struct file *f, int base)
{
    int at = base + header.image + header.bss, room = header.variables;
    for (int i = 0; i < header.libraries; i++) {
        if (read_all(f, (char *)&record, sizeof(record)) < 0) return E_FORMAT;
        int size = library_bind(&record, at, room, bound);
        if (size < 0) return size;
        int code = library_address(bound[i].library);
        if (adjust(f, base, record.calls, code - base) < 0 || adjust(f, base, record.addresses, code) < 0
            || adjust(f, base, record.own, at) < 0) return E_FORMAT;
        at += size;
        room -= size;
    }
    return 0;
}

/* Space for the argument strings and the array that points to them. A list or a string without an end
   could keep the kernel busy for minutes, so counting stops at the limit. All of it must be memory that the
   caller may read: the child will be able to. */
static int args_size(char **argv, int *argc)
{
    int size = 2;
    int n = 0;
    for (;;) {
        if (not_readable(&argv[n], 2)) return E_INVALID;
        if (argv[n] == NULL) break;
        char *s = argv[n];
        for (; *s; s++) {
            if (++size > ARGS_MAX) return E_INVALID;
        }
        if (not_readable(argv[n], s - argv[n] + 1)) return E_INVALID;
        size += 1 + 2;
        n++;
        if (size > ARGS_MAX) return E_INVALID;
    }
    *argc = n;
    return size;
}

static void copy_args(int at, char **argv, int argc)
{
    char **array = (char **)at;
    char *text = (char *)(at + 2 * argc + 2);
    for (int i = 0; i < argc; i++) {
        array[i] = text;
        int n = slen(argv[i]) + 1;
        kcopy(text, argv[i], n);
        text += n;
    }
    array[argc] = NULL;
}

/* The file name without directories and without its extension. */
static void short_name(char *out, char *path)
{
    char *name = path;
    for (char *p = path; *p; p++) {
        if (*p == '\\') name = p + 1;
    }
    int n = 0;
    while (name[n] && name[n] != '.' && n < NAMELEN) {
        out[n] = upper(name[n]);
        n++;
    }
    out[n] = 0;
}

static int give_handles(struct proc *p, int *handles)
{
    if (handles && not_readable(handles, 6)) return E_INVALID;
    for (int i = 0; i < 3; i++) {
        struct file *f = NULL;
        if (current->base == 0 || p->console != current->console) {      /* by the system, or in a window */
            f = file_console(p->console);
            if (f == NULL) return E_MANYOPEN;
        }
        else {
            int h = handles && handles[i] >= 0 ? handles[i] : i;
            if (h < NHANDLE) f = this_program->handles[h];
            if (f == NULL && handles && handles[i] >= 0) return E_BADHANDLE;
            if (f) file_ref(f);
        }
        p->handles[i] = f;
    }
    return 0;
}

static void drop_handles(struct proc *p)
{
    for (int i = 0; i < 3; i++) {
        if (p->handles[i]) file_close(p->handles[i]);
        p->handles[i] = NULL;
    }
}

/* Reads the program into memory. Returns the address of the block; its size goes to *size. */
static int load(struct file *f, int extra, int *size)
{
    int result = read_header(f);
    if (result < 0) return result;
    *size = header.image + header.bss + header.variables + header.stack + extra;
    int base = mem_alloc_high(&user_heap, *size, BEING_LOADED);
    if (base == 0) return E_NOMEM;
    result = read_all(f, (char *)base, header.image);
    if (result == 0) result = adjust(f, base, header.relocations, base);
    kfill((void *)(base + header.image), 0, (header.bss + header.variables + 1) / 2);
    if (result == 0) result = join_libraries(f, base);
    if (result < 0) {
        library_leave(bound);
        mem_free(&user_heap, base, BEING_LOADED);
        return result;
    }
    flush_caches();                         /* old instructions may still be cached for these addresses */
    return base;
}

static int spawn_locked(char *path, char **argv, int background, int *handles, int console)
{
    struct file *f;
    char name[NAMELEN + 2];
    char *only_name[2];
    int argc, size;
    if (path == NULL || *path == 0) return E_INVALID;
    if (!proc_room()) return E_MANYPROG;        /* before a whole program is read for nothing */
    int result = make_path(full_path, path);
    if (result < 0) return result;
    short_name(name, full_path);
    only_name[0] = name;
    only_name[1] = NULL;
    if (argv == NULL || argv[0] == NULL) argv = only_name;
    int extra = args_size(argv, &argc);
    if (extra < 0) return extra;
    result = file_open(full_path, O_READ, &f);
    if (result < 0) return result;
    /* CON is a file too, but reading it waits for the keyboard while everybody else waits for load_lock. */
    int base = f->kind == F_DISK || f->kind == F_HOST ? load(f, extra, &size) : E_FORMAT;
    file_close(f);
    if (base < 0) return base;

    struct proc *p = NULL;
    int count;
    if (current->killed) result = E_INTR;       /* somebody is ending us: do not leave a child behind */
    else if (args_size(argv, &count) != extra || count != argc) result = E_INVALID;     /* another thread has changed them */
    else if (consoles[console].closing) result = E_DENIED;      /* its window was closed meanwhile */
    else {
        p = proc_new(name, console);
        result = p == NULL ? E_MANYPROG : give_handles(p, handles);
    }
    if (result < 0) {
        if (p) drop_handles(p);
        library_leave(bound);
        mem_free(&user_heap, base, BEING_LOADED);
        return result;                      /* p->state is still 0, so the slot stays free */
    }
    mem_give(base, p->pid);
    p->base = base;
    p->size = size;
    p->trusted = header.trusted != 0;
    p->stackfloor = base + header.image + header.bss + header.variables;
    for (int i = 0; i < NBINDING; i++) {                /* from now on the program uses them, and not the loader */
        BINDINGS(p)[i] = bound[i];
        bound[i].library = NULL;
    }
    p->stacktop = base + size;
    /* Ctrl+C must not reach into the background. A window has a foreground of its own. */
    p->background = background || current->background && console == current->console;
    int args = base + size - extra;
    copy_args(args, argv, argc);
    announce(1, p, full_path);
    int pid = p->pid;
    proc_start_user(p, base + header.entry, args, argc, args);
    win_started(console);
    return pid;
}

int spawn(char *path, char **argv, int background, int *handles, int console)
{
    win_coming(console, 1);
    lock(load_lock);
    int result = spawn_locked(path, argv, background, handles, console);
    unlock(load_lock);
    win_coming(console, -1);
    return result;
}
