/* syscall.c - the system calls of docs/spec/04-os.md, one small function for each, and the table that
 * maps numbers to them. Arguments arrive as four words in the order B, C, D, E. */
#include "kernel.h"

#define VRAM_GRAPHICS (1594323 + 19683)
#define VRAM_FINE     VRAM_START
#define VRAM_START    (1594323 - 88573)
#define VRAM_END      (1594323 + 88573)

typedef int (*call)(int b, int c, int d, int e);

static struct console *my_console(void) { return &consoles[current->console]; }

static struct file *handle(int h)
{
    return h >= 0 && h < NHANDLE ? this_program->handles[h] : NULL;
}

/* The lowest free entry of the handle table. */
static int free_handle(void)
{
    for (int h = 0; h < NHANDLE; h++) {
        if (this_program->handles[h] == NULL) return h;
    }
    return E_MANYOPEN;
}

static int new_handle(struct file *f)
{
    int h = free_handle();
    if (h >= 0) this_program->handles[h] = f;
    else file_close(f);
    return h;
}

/* The page guard does not look at what the kernel does, so the kernel must not do for a program what the program
   may not do itself. */
static int has_pages(int address, int n, int for_reading)
{
    int last = PAGE_OF(address + n - 1);
    if (current->trusted) return 1;
    for (int page = PAGE_OF(address); page <= last; page++) {
        if (page <= 0) continue;                    /* the system: the caller has looked at that */
        if (page >= LOW_PAGES && page < UPPER_PAGE) return address >= VRAM_START && address + n - 1 <= VRAM_END || n <= 0;
        int owner = page_owner[OWNER_AT(page)];
        if (owner != this_program->pid && owner != 1 && !(for_reading && owner == LIBRARY && library_used(this_program, page))) return 0;
    }
    return 1;
}

/* May a program give us these n trytes to fill? While the call works, no other thread can free them. */
int bad_buffer(void *address, int n)
{
    if ((int)address < USER_LOW || (int)address > UPPER_HIGH - n + 1 || !has_pages((int)address, n, 0)) return 1;
    if (sharing) thread_note(1, (int)address, n);
    return 0;
}

/* ---------------------------------------------------------------- processes */

/* Reading is allowed everywhere: procinfo hands out pointers to names in the kernel. */
#define NOT_READABLE(address, n) \
    ((int)address < -USER_HIGH || (int)address > UPPER_HIGH - n + 1 || !has_pages((int)address, n, 1))

int not_readable(void *address, int n) { return NOT_READABLE(address, n); }

/* The same for a call that comes back to it later: no other thread can free it meanwhile. */
int bad_source(void *address, int n)
{
    if (NOT_READABLE(address, n)) return 1;            /* no call: every character that is written comes by here */
    if (sharing) thread_note(0, (int)address, n);
    return 0;
}

/* A name of any length. The next page may belong to somebody else, so each page counts for itself. */
int bad_name(char *name)
{
    while (1) {
        if (NOT_READABLE(name, 1)) return 1;
        char *next = (char *)(PAGE_OF((int)name) * 729 + 365);      /* the first tryte of the next page */
        while (name < next && *name) name++;
        if (name < next) return 0;
    }
}

static int sys_exit(int code) { proc_exit(code, 0); return 0; }

static int sys_spawn(char *path, char **argv, int flags, int *handles)
{
    if (flags < 0 || flags >= 3 * (NCON + NWIN)) return E_INVALID;
    int console = flags / 3;                                /* SPAWN_ON() */
    if (console && !win_may_start(console)) return E_DENIED;
    return spawn(path, argv, flags % 3 == SPAWN_BACKGROUND, handles, console ? console : current->console);
}

static int sys_wait(int pid) { return proc_wait(pid); }
static int sys_getpid(void) { return this_program->pid; }

static int sys_kill(int pid)
{
    struct proc *p = proc_find(pid);
    if (p == NULL || p->state == PROC_ENDED) return E_NOTFOUND;
    if (p->base == 0) return E_DENIED;                      /* the system itself */
    proc_kill(p);
    return 0;
}

/* Time passes in ticks of 10 ms. Most calls come in the middle of a tick, so the end is counted from now and not from
   the last tick: a sleep is never shorter than ms, and a loop that sleeps 20 ms still goes round every 20 ms. */
int sys_sleep(int ms)
{
    if (ms <= 0) return 0;
    int f = irq_off();
    int rest = now_millis() - ticks * 10 + ms % 10;
    int result = sleep_ticks(ms / 10 + rest / 10 + (rest % 10 > 0));
    irq_restore(f);
    return result;
}

static int sys_yield(void) { yield(); return 0; }

static int sys_procinfo(int index, struct procinfo *info)
{
    if (index < 0 || bad_buffer(info, sizeof(struct procinfo))) return E_INVALID;
    for (int i = 0; i < NPROC; i++) {
        struct proc *p = &proctab[i];
        if (p->state && p->leader == p && index-- == 0) {   /* programs only: SYS_THREADINFO shows their threads */
            *info = *(struct procinfo *)p;                  /* the table starts with the same fields */
            for (int k = 1; k < NPROC && p->threads; k++) {
                if (proctab[k].state && proctab[k].leader == p && &proctab[k] != p) info->ticks += proctab[k].ticks;
            }
            return 1;
        }
    }
    return 0;
}

/* ---------------------------------------------------------------- memory */

static int sys_alloc(int size) { return mem_alloc(&user_heap, size, this_program->pid); }

static int sys_free(int address)
{
    if (address == this_program->base) return E_DENIED;     /* schedule() writes into the image, see `own` */
    if (this_program->threads && thread_uses(address, mem_size(address))) return E_DENIED;
    return mem_free(&user_heap, address, this_program->pid);
}

static int sys_fence(int address)
{
    if (address == this_program->base || this_program->threads && thread_uses(address, mem_size(address))) return E_DENIED;
    return mem_fence(address, this_program->pid);
}

/* Programs from before the upper RAM know only the first four numbers and give no size. */
static int sys_meminfo(struct meminfo *info, int size)
{
    struct meminfo now;
    int known = size == sizeof(struct meminfo) ? size : 4 * sizeof(int);
    if (bad_buffer(info, known)) return E_INVALID;
    mem_info(&now);
    kcopy(info, &now, known);
    return 0;
}

/* ---------------------------------------------------------------- files */

static int sys_open(char *path, int mode)
{
    struct file *f;
    if (free_handle() < 0) return E_MANYOPEN;               /* before a file is created or emptied for nothing */
    int result = file_open(path, mode, &f);
    return result < 0 ? result : new_handle(f);
}

static int sys_close(int h)
{
    struct file *f = handle(h);
    if (f == NULL) return E_BADHANDLE;
    this_program->handles[h] = NULL;
    return file_close(f);
}

/* The disk copies as much as it can by itself, see tfs_copy(). 0: read and write instead. */
static int sys_filecopy(int from, int to, int n)
{
    struct file *a = handle(from);
    struct file *b = handle(to);
    if (a == NULL || b == NULL) return E_BADHANDLE;
    if (n < 0) return E_INVALID;
    if (a->kind != F_DISK || b->kind != F_DISK) return 0;
    if (b->mode == O_READ) return E_DENIED;
    file_ref(a);                                            /* as in hold() */
    file_ref(b);
    int result = tfs_copy(a, b, n);
    file_close(b);
    file_close(a);
    return result;
}

/* As close(), but what was written since open() counts for nothing: the old file is back, and a new one is gone. */
static int sys_discard(int h)
{
    struct file *f = handle(h);
    if (f == NULL) return E_BADHANDLE;
    this_program->handles[h] = NULL;
    return file_discard(f);
}

/* While this thread sleeps, another one may close the handle. The file must stay until the work with it is done. */
typedef int (*file_work)(struct file *f, int c, int d);

static int hold(struct file *f, file_work work, int c, int d)
{
    if (!this_program->threads) return work(f, c, d);
    file_ref(f);
    int result = work(f, c, d);
    file_close(f);
    return result;
}

static int sys_read(int h, char *buf, int n)
{
    struct file *f = handle(h);
    if (f == NULL) return E_BADHANDLE;
    return n > 0 && bad_buffer(buf, n) ? E_INVALID : hold(f, (file_work)file_read, (int)buf, n);
}

static int sys_write(int h, char *buf, int n)
{
    struct file *f = handle(h);
    if (f == NULL) return E_BADHANDLE;
    if (n > 0 && bad_source(buf, n)) return E_INVALID;
    return hold(f, (file_work)file_write, (int)buf, n);
}

static int sys_seek(int h, int offset, int from)
{
    struct file *f = handle(h);
    return f ? hold(f, file_seek, offset, from) : E_BADHANDLE;
}

static int sys_dup(int h)
{
    struct file *f = handle(h);
    if (f == NULL) return E_BADHANDLE;
    file_ref(f);
    return new_handle(f);
}

static int sys_pipe(int *h)
{
    struct file *ends[2];
    if (bad_buffer(h, 4)) return E_INVALID;
    int result = file_pipe(ends);
    if (result < 0) return result;
    h[0] = new_handle(ends[0]);
    h[1] = new_handle(ends[1]);
    if (h[1] >= 0) return 0;
    if (h[0] >= 0) sys_close(h[0]);
    return E_MANYOPEN;
}

/* ---------------------------------------------------------------- paths */

static int sys_delete(char *path)
{
    char full[PATHMAX];
    int drive = make_path(full, path);
    if (drive < 0) return drive;
    return drive ? host_path_call(HOST_DELETE, full, 0, NULL) : tfs_delete(full);
}

/* Files that go when the program that named them ends, however it ends. */
struct temporary {
    struct temporary *next;
    int pid;
    char path[2];                       /* as long as it needs to be */
};

static struct temporary *temporaries;

static int sys_temporary(char *path)
{
    char full[PATHMAX + 2];
    int drive = make_path(full, path);
    if (drive < 0) return drive;
    struct temporary *t = (struct temporary *)mem_alloc(&kernel_heap, sizeof(struct temporary) + slen(full), 1);
    if (t == NULL) return E_NOMEM;
    scopy(t->path, full, slen(full) + 1);
    t->pid = this_program->pid;
    t->next = temporaries;
    temporaries = t;
    return 0;
}

/* Called when the files of the process are closed. What is gone already or in use elsewhere is left alone. */
void delete_temporaries(int pid)
{
    struct temporary **link = &temporaries;
    while (*link) {
        struct temporary *t = *link;
        if (t->pid != pid) {
            link = &t->next;
            continue;
        }
        *link = t->next;
        sys_delete(t->path);
        mem_free(&kernel_heap, (int)t, 1);
        link = &temporaries;            /* deleting can sleep, and the list may be another one now */
    }
}

/* Only drive C remembers what was deleted. */
static int sys_deleted(char *path, int from, struct dirent *entry)
{
    char full[PATHMAX];
    if (bad_buffer(entry, sizeof(struct dirent))) return E_INVALID;
    int drive = make_path(full, path);
    return drive ? drive < 0 ? drive : E_INVALID : tfs_deleted(full, from, entry);
}

static int sys_undelete(char *path, int number)
{
    char full[PATHMAX];
    int drive = make_path(full, path);
    return drive ? drive < 0 ? drive : E_INVALID : tfs_undelete(full, number);
}

/* Is a program standing in this directory, or somewhere below it? */
static int in_use(char *dir)
{
    for (int i = 1; i < NPROC; i++) {
        if (proctab[i].state && proctab[i].state != PROC_ENDED && inside(proctab[i].cwd, dir)) return 1;
    }
    return 0;
}

static int rename_or_replace(char *from, char *to, int replacing)
{
    char a[PATHMAX];
    char b[PATHMAX];
    int from_drive = make_path(a, from);
    int to_drive = make_path(b, to);
    if (from_drive < 0) return from_drive;
    if (to_drive < 0) return to_drive;
    if (from_drive != to_drive) return E_INVALID;           /* that needs a copy, not a rename */
    if (in_use(a)) return E_DENIED;
    if (from_drive) return host_rename(replacing ? HOST_REPLACE : HOST_RENAME, a, b);
    return replacing ? tfs_replace(a, b) : tfs_rename(a, b);
}

static int sys_rename(char *from, char *to) { return rename_or_replace(from, to, 0); }
static int sys_replace(char *from, char *to) { return rename_or_replace(from, to, 1); }

static int sys_mkdir(char *path)
{
    char full[PATHMAX];
    int drive = make_path(full, path);
    if (drive < 0) return drive;
    return drive ? host_path_call(HOST_MKDIR, full, 0, NULL) : tfs_mkdir(full);
}

static int same_path(char *a, char *b)
{
    while (*a && upper(*a) == upper(*b)) {
        a++;
        b++;
    }
    return *a == *b;
}

static int sys_rmdir(char *path)
{
    char full[PATHMAX];
    int drive = make_path(full, path);
    if (drive < 0) return drive;
    for (int i = 1; i < NPROC; i++) {                       /* nobody may be standing in it */
        if (proctab[i].state && proctab[i].state != PROC_ENDED && same_path(proctab[i].cwd, full)) return E_DENIED;
    }
    return drive ? host_path_call(HOST_RMDIR, full, 0, NULL) : tfs_rmdir(full);
}

static int stat_path(char *full, int drive, struct dirent *entry)
{
    if (drive == 0) return tfs_stat(full, entry);
    if (full[3]) return host_path_call(HOST_STAT, full, 0, entry);
    int result = host_path_call(HOST_LIST, full, 0, entry); /* the shared folder: is it there at all? */
    if (result < 0 || entry == NULL) return result < 0 ? result : 0;
    kfill(entry, 0, sizeof(struct dirent) / 2);
    entry->reserved[1] = 0;
    entry->name[0] = '\\';
    entry->attr = ATTR_DIR;
    return 0;
}

static int sys_stat(char *path, struct dirent *entry)
{
    char full[PATHMAX];
    if (entry && bad_buffer(entry, sizeof(struct dirent))) return E_INVALID;
    int drive = make_path(full, path);
    return drive < 0 ? drive : stat_path(full, drive, entry);
}

static int sys_chdir(char *path)
{
    char full[PATHMAX];
    struct dirent entry;
    int drive = make_path(full, path);
    if (drive < 0) return drive;
    int result = stat_path(full, drive, &entry);
    if (result < 0) return result;
    if (__trit(entry.attr, 0) != 1) return E_NOTDIR;
    scopy(this_program->cwd, full, PATHMAX);
    return 0;
}

static int sys_getcwd(char *buf)
{
    int n = slen(this_program->cwd);
    if (bad_buffer(buf, n + 1)) return E_INVALID;
    scopy(buf, this_program->cwd, PATHMAX);
    return n;
}

static int sys_readdir(char *path, int index, struct dirent *entry)
{
    char full[PATHMAX];
    if (bad_buffer(entry, sizeof(struct dirent))) return E_INVALID;
    int drive = make_path(full, path);
    if (drive < 0) return drive;
    return drive ? host_path_call(HOST_LIST, full, index, entry) : tfs_readdir(full, index, entry);
}

static int sys_setattr(char *path, int attr)
{
    char full[PATHMAX];
    int drive = make_path(full, path);
    if (drive < 0) return drive;
    return drive ? host_path_call(HOST_SETATTR, full, attr, NULL) : tfs_setattr(full, attr);
}

static int sys_diskinfo(int drive, struct diskinfo *info)
{
    if (bad_buffer(info, sizeof(struct diskinfo))) return E_INVALID;
    drive = upper(drive ? drive : this_program->cwd[0]);
    if (drive != 'C') return E_FAILED;                      /* the bridge does not know sizes */
    tfs_info(info);
    return 0;
}

static int sys_sync(void) { return tfs_sync(); }

/* ---------------------------------------------------------------- console */

/* Who wants to know where the page is will write there, and then the picture must not slide, see console.c. */
static int sys_coninfo(struct coninfo *info, int what)
{
    struct console *c = my_console();
    if (bad_buffer(info, sizeof(struct coninfo))) return E_INVALID;
    int page = what != CON_NO_PAGE;
    if (page) {
        if (__trit(this_program->uses, 1) == 0) {
            this_program->uses += USES_PAGE;
            consoles[this_program->console].writers++;
        }
        con_home(c);
    }
    info->cols = c->cols;
    info->rows = c->rows;
    info->page = page ? c->page : 0;
    info->attr = c->attr;
    info->col = c->col < c->cols ? c->col : c->cols - 1;
    info->row = c->row;
    info->console = c->number;
    return 0;
}

static int sys_gotoxy(int col, int row)
{
    con_goto(my_console(), col, row);
    con_cursor(my_console());
    return 0;
}

static int sys_setcolor(int attr)
{
    my_console()->attr = attr;
    my_console()->reversed = 0;
    return 0;
}

static int sys_clear(void) { con_clear(my_console()); return 0; }

static int sys_cursor(int shape)
{
    my_console()->shape = shape;
    con_cursor(my_console());
    return 0;
}

static int sys_readkey(int wait) { return kbd_read(my_console(), wait); }

static int sys_mouse(struct mouse *m)
{
    struct console *c = my_console();
    if (bad_buffer(m, sizeof(struct mouse))) return E_INVALID;
    if (__trit(this_program->uses, 2) == 0) this_program->uses += USES_MOUSE;
    int f = irq_off();
    if (!next_click(c, m, this_program->pid)) {
        *m = c->mouse;
        c->mouse.wheel = 0;                                 /* movement since the last question */
        c->mouse_time = now_millis();
    }
    irq_restore(f);
    if (!IS_WINDOW(c) && c != active) m->buttons = 0;
    return 0;
}

/* What drive H takes the file for. 0: it is not on H, and trytes are trytes there. */
static int sys_fileform(int h)
{
    struct file *f = handle(h);
    if (f == NULL) return E_BADHANDLE;
    return f->kind == F_HOST ? host_call(HOST_FORM, f->host, NULL, 0, NULL) : 0;
}

static int sys_held(int code) { return kbd_held(my_console(), code); }
static int sys_mousetime(void) { return my_console()->mouse_time; }

static int sys_setmode(int mode)
{
    if (mode < 0 || mode > 2) return E_INVALID;
    if (mode) win_lend(my_console());
    if (mode && con_reserved(my_console())) return E_DENIED;        /* somebody has two pictures: no room */
    if (mode) con_pages_home();                                     /* a text page may be where the picture will be */
    if (mode == 1) kfill((void *)VRAM_GRAPHICS, -9841 * 19684, 243 * 162 / 2);   /* black: every trit - */
    if (mode == 2) kfill((void *)VRAM_FINE, -9841 * 19684, 216 * 486 / 2);
    this_program->uses += (mode != 0) - __trit(this_program->uses, 0);
    con_setmode(my_console(), mode);
    return 0;
}

static int sys_scroll(int top, int bottom, int lines)
{
    con_scroll(my_console(), top, bottom, lines);
    con_cursor(my_console());
    return 0;
}

static int sys_breakmode(int on)
{
    int old = !this_program->nobreak;
    this_program->nobreak = !on;
    return old;
}

/* ---------------------------------------------------------------- time, sound, the rest */

static int sys_gettime(struct datetime *t)
{
    if (bad_buffer(t, sizeof(struct datetime))) return E_INVALID;
    wall_time(t);
    return 0;
}

/* Machine time: it runs with the timer ticks, so it always agrees with sleep(). */
int now_millis(void)
{
    int f = irq_off();
    int now = ticks * 10 + (tick_cycles - tick_left()) * 10 / tick_cycles;
    irq_restore(f);
    return now;
}

static int sys_version(int *v)
{
    if (v) {
        if (bad_buffer(v, 4)) return E_INVALID;
        v[0] = VERSION_MAJOR;
        v[1] = VERSION_MINOR;
    }
    return VERSION_MAJOR;
}

static int sys_random(void) { return __in(PORT_RANDOM); }

static int sys_reboot(int kind)
{
    if (kind != 1 && kind != 2) return E_INVALID;
    tfs_sync();
    __out(PORT_POWER, kind);
    return 0;
}

/* ---------------------------------------------------------------- windows: the work is done in window.c */

static int sys_winkeys(int *keys, int count)
{
    if (count < 0 || count > 27 || count && bad_source(keys, 2 * count)) return E_INVALID;
    return win_keys(keys, count);
}

static int sys_winmouse(int n, struct mouse *m)
{
    return bad_source(m, sizeof(struct mouse)) ? E_INVALID : win_hand_on(n, m);
}

static int sys_wininfo(int n, struct wininfo *info, int patience)
{
    return bad_buffer(info, sizeof(struct wininfo)) ? E_INVALID : win_info(n, info, patience);
}

/* ---------------------------------------------------------------- the block mover: block.c */

#define FAR 4782969             /* wider than all of memory, and sums with an address do not wrap */

/* Are all the rows in memory that `bad` lets pass? Most rectangles lie in one piece of it, and then one look at that is
   enough. When a whole page fits between two rows, each of them counts for itself: the rows of a program may well jump
   over memory of others. Such rows are few, so this never takes long, whatever a program asks for. */
static int rows_are_fine(int address, int count, int rows, int step, int (*bad)(void *address, int n))
{
    int size = step < 0 ? -step : step;
    int far;
    if (rows == 1 || step == 0) return !bad((void *)address, count);
    if (rows - 1 > FAR / size) return 0;            /* longer than all of memory; and now the product fits */
    far = (rows - 1) * step;
    if (!bad((void *)(far < 0 ? address + far : address), (rows - 1) * size + count)) return 1;
    if (size - count < PAGE || bad((void *)address, count)) return 0;
    while (--rows > 0) {
        address += step;
        if (bad((void *)address, count)) return 0;
    }
    return 1;
}

int may_move(struct blockmove *m)
{
    if (m->count < 1 || m->count > FAR || m->rows < 1 || m->rows > 9841) return 0;
    if (m->to_step < -FAR || m->to_step > FAR || m->from_step < -FAR || m->from_step > FAR) return 0;
    return rows_are_fine(m->to, m->count, m->rows, m->to_step, bad_buffer)
        && (m->fill || rows_are_fine(m->from, m->count, m->rows, m->from_step, bad_source));
}

static int sys_blockmove(struct blockmove *wanted)
{
    if (bad_source(wanted, sizeof(struct blockmove))) return E_INVALID;
    struct blockmove m = *wanted;                   /* a copy: what has been looked at cannot change any more */
    return may_move(&m) ? block_move(&m) : E_INVALID;
}

int may_look(int at, int count, int what, int how)
{
    return count > 0 && count <= FAR && !bad_source((void *)at, count) && (how || !bad_source((void *)what, count));
}

static int sys_blockfind(int at, int count, int what, int how)
{
    return may_look(at, count, what, how) ? block_find(at, count, what, how) : E_INVALID;
}

/* ---------------------------------------------------------------- the network: net.c */

static int sys_netinfo(struct netinfo *info)
{
    return bad_buffer(info, sizeof(struct netinfo)) ? E_INVALID : net_info(info);
}

static int sys_netname(char *name) { return bad_name(name) ? E_INVALID : net_name(name); }

static int sys_netopen(int number)
{
    if (free_handle() < 0) return E_MANYOPEN;
    int port = net_open(number);
    if (port < 0) return port;
    struct file *f = file_of(F_NET, port);
    if (f) return new_handle(f);
    net_close(port);
    return E_MANYOPEN;
}

static struct file *net_handle(int h)
{
    struct file *f = handle(h);
    return f && f->kind == F_NET ? f : NULL;
}

static int send_message(struct file *f, int m, int unused) { return net_send(f->con, (struct netmsg *)m); }
static int receive_message(struct file *f, int m, int ms) { return net_receive(f->con, (struct netmsg *)m, ms); }

static int sys_netsend(int h, struct netmsg *m)
{
    struct file *f = net_handle(h);
    if (f == NULL) return E_BADHANDLE;
    if (bad_source(m, sizeof(struct netmsg) - NET_DATA)) return E_INVALID;
    if (m->length < 1 || m->length > NET_DATA || bad_source(m->data, m->length)) return E_INVALID;
    return hold(f, send_message, (int)m, 0);
}

static int sys_netrecv(int h, struct netmsg *m, int ms)
{
    struct file *f = net_handle(h);
    if (f == NULL) return E_BADHANDLE;
    return bad_buffer(m, sizeof(struct netmsg)) ? E_INVALID : hold(f, receive_message, (int)m, ms);
}

/* ---------------------------------------------------------------- TCP/IP: inet.c */

static int sys_inetopen(int protocol, int port, char *ip, int other)
{
    if (free_handle() < 0) return E_MANYOPEN;
    int place = inet_open(protocol, port, ip, other);
    if (place < 0) return place;
    struct file *f = file_of(F_INET, place);
    if (f) return new_handle(f);
    inet_close(place);
    return E_MANYOPEN;
}

static struct file *inet_handle(int h)
{
    struct file *f = handle(h);
    return f && f->kind == F_INET ? f : NULL;
}

static int send_datagram(struct file *f, int m, int unused) { return inet_send(f->con, (struct inetmsg *)m); }
static int receive_datagram(struct file *f, int m, int ms) { return inet_receive(f->con, (struct inetmsg *)m, ms); }

static int sys_inetsend(int h, struct inetmsg *m)
{
    struct file *f = inet_handle(h);
    if (f == NULL) return E_BADHANDLE;
    return bad_source(m, sizeof(struct inetmsg)) ? E_INVALID : hold(f, send_datagram, (int)m, 0);
}

static int sys_inetrecv(int h, struct inetmsg *m, int ms)
{
    struct file *f = inet_handle(h);
    if (f == NULL) return E_BADHANDLE;
    return bad_buffer(m, sizeof(struct inetmsg)) ? E_INVALID : hold(f, receive_datagram, (int)m, ms);
}

static int sys_inetstate(int h, int state)
{
    struct file *f = inet_handle(h);
    return f ? inet_state(f->con, state) : E_BADHANDLE;
}

/* ---------------------------------------------------------------- the serial port: serial.c. open("COM1"), read and write are as for files */

static int receive_trytes(struct file *f, int m, int ms) { return serial_receive((char *)((int *)m)[0], ((int *)m)[1], ms); }
static int set_serial(struct file *f, int rate, int round) { return serial_set(rate, round); }

static int sys_serialrecv(int h, char *buf, int n, int ms)
{
    struct file *f = handle(h);
    int where[2];
    if (f == NULL || f->kind != F_SERIAL) return E_BADHANDLE;
    if (n < 1 || bad_buffer(buf, n)) return E_INVALID;
    where[0] = (int)buf;
    where[1] = n;
    return hold(f, receive_trytes, (int)where, ms);
}

static int sys_serialset(int h, int rate, int round)
{
    struct file *f = handle(h);
    return f && f->kind == F_SERIAL ? hold(f, set_serial, rate, round) : E_BADHANDLE;
}

static int sys_serialinfo(struct serialinfo *info)
{
    return bad_buffer(info, sizeof(struct serialinfo)) ? E_INVALID : serial_info(info);
}

/* ---------------------------------------------------------------- mutexes with a name: shared.c */

static int sys_mutexopen(char *name, int how)
{
    if (bad_name(name)) return E_INVALID;
    if (free_handle() < 0) return E_MANYOPEN;
    int place = shared_open(name, how);
    if (place < 0) return place;
    struct file *f = file_of(F_MUTEX, place);
    if (f) return new_handle(f);
    struct file none = { 0 };
    none.con = place;
    shared_close(&none);
    return E_MANYOPEN;
}

static int take_mutex(struct file *f, int ms, int unused) { return shared_take(f, ms); }

static int sys_mutextake(int h, int ms)
{
    struct file *f = handle(h);
    return f && f->kind == F_MUTEX ? hold(f, take_mutex, ms, 0) : E_BADHANDLE;
}

static int sys_mutexgive(int h)
{
    struct file *f = handle(h);
    return f && f->kind == F_MUTEX ? shared_give(f) : E_BADHANDLE;
}

/* ---------------------------------------------------------------- the table */

static int sys_stir(void)
{
    con_stir(my_console());
    return 0;
}

static int sys_ownmemory(int behind, int *length)
{
    if (bad_buffer(length, sizeof(int))) return E_INVALID;
    return behind < 0 || behind > UPPER_HIGH ? E_INVALID : mem_own(behind, length, this_program->pid);
}

static int sys_checksum(int *sum, char *bytes, int count)
{
    if (count < 0 || bad_buffer(sum, 2 * sizeof(int)) || bad_source(bytes, count)) return E_INVALID;
    return checksum(sum, bytes, count);
}

static call calls[SYS_CHECKSUM + 1] = {
    NULL,               (call)sys_exit,     (call)sys_spawn,    (call)sys_wait,
    (call)sys_getpid,   (call)sys_kill,     (call)sys_sleep,    (call)sys_yield,
    (call)sys_alloc,    (call)sys_free,     (call)sys_procinfo, (call)sys_meminfo,
    (call)sys_open,     (call)sys_close,    (call)sys_read,     (call)sys_write,
    (call)sys_seek,     (call)sys_delete,   (call)sys_rename,   (call)sys_mkdir,
    (call)sys_rmdir,    (call)sys_chdir,    (call)sys_getcwd,   (call)sys_stat,
    (call)sys_readdir,  (call)sys_setattr,  (call)sys_dup,      (call)sys_pipe,
    (call)sys_diskinfo, (call)sys_sync,     (call)sys_coninfo,  (call)sys_gotoxy,
    (call)sys_setcolor, (call)sys_clear,    (call)sys_cursor,   (call)sys_readkey,
    (call)sys_mouse,    (call)sys_setmode,  (call)sys_scroll,   (call)sys_breakmode,
    (call)sys_gettime,  (call)now_millis,   (call)sys_beep,     (call)sys_version,
    (call)sys_random,   (call)sys_reboot,   (call)win_open,     (call)win_close,
    (call)win_size,     (call)win_focus,    (call)sys_winkeys,  (call)sys_wininfo,
    (call)win_wait,     (call)sys_discard,  (call)sys_netinfo,  (call)sys_netname,
    (call)sys_netopen,  (call)sys_netsend,  (call)sys_netrecv,  (call)sys_replace,
    (call)sys_temporary, (call)sys_deleted, (call)sys_undelete, (call)sys_winmouse,
    (call)con_picture,  (call)win_type,     (call)pins_mode,    (call)pins_write,
    (call)pins_read,    (call)pins_wait,    (call)counter_start, (call)counter_stop,
    (call)counter_read, (call)counter_wait, (call)sys_blockmove, (call)sys_blockfind,
    (call)thread_start, (call)thread_exit,  (call)thread_join,  (call)thread_self,
    (call)thread_info,  (call)mutex_lock,   (call)mutex_free,   (call)sem_wait,
    (call)sem_post,     (call)cond_wait,    (call)cond_wake,    (call)sys_mutexopen,
    (call)sys_mutextake, (call)sys_mutexgive, (call)shared_info,  (call)sys_mousetime,
    (call)sys_fileform, (call)sys_inetopen, (call)sys_inetsend, (call)sys_inetrecv,
    (call)sys_inetstate, (call)inet_info,
    (call)sys_serialrecv, (call)sys_serialset, (call)sys_serialinfo,
    (call)serialip_switch,
    (call)con_flip,
    (call)inet_route,
    (call)set_wall_time,
    (call)sys_stir,
    (call)wait_until,
    (call)sys_fence,    (call)sys_filecopy,
    (call)sys_held,     (call)sys_voice,
    (call)watch_place,  (call)watch_wait,   (call)watch_count,
    (call)sys_ownmemory, (call)sys_checksum
};

/* Called by trap_entry with interrupts on. */
int syscall(int number, int b, int c, int d, int e)
{
    if (number < 1 || number > SYS_CHECKSUM || calls[number] == NULL) return E_INVALID;
    int result = calls[number](b, c, d, e);
    if (sharing) thread_done();
    return result;
}
