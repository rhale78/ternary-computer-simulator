/* sched.c - processes: creating, switching, sleeping, waking and ending them, and the sleeping locks.
 *
 * The rules in short:
 *  - Only a program can be interrupted and replaced at any moment. Code inside the kernel runs until it
 *    finishes or calls sleep_on(), so most kernel data needs no protection at all.
 *  - Interrupt handlers do run in the middle of kernel code. Whatever they touch (process states, key
 *    queues) is changed with interrupts off: irq_off() ... irq_restore().
 *  - Code that sleeps half-way through a change, such as the file system waiting for the disk, holds a
 *    lock, so that the next process does not see the change half done.
 *  - A thread has a line of its own in the table and is scheduled like a process. What it shares with the
 *    others of its program is found through `leader`. The rest about threads is in thread.c.
 */
#include "kernel.h"

struct proc proctab[NPROC];
struct lock locktab[NLOCK];
struct proc *current;
int sharing;
int ticks;
int need_resched;       /* somebody else should run as soon as we are back at a program */
int kstack_top;         /* read by trap_entry */
int running_pid;        /* the program, whichever of its threads it is; read by page_missing */
int stack_low;          /* stackfloor and stacktop of the running process, at hand for trap_entry */
int stack_high;
struct proc *proc_end = &proctab[1];    /* behind the last line of the table that was ever used. Nobody has to look further */

static int guarded_pid;                 /* whose pages are in the page guard */
static int next_pid;
static struct proc *woken[NPROC];       /* they come before the turn, the last one first ... */
static int woken_count;                 /* ... until they sleep again or have no ticks left */
static struct proc *turn = &proctab[1]; /* whose turn it is among those that are ready */

static void name_lock(struct lock *l, char *name)
{
    scopy(l->name, name, 16);
}

/* The code that is running now becomes process 0, the idle process. */
void sched_init(void)
{
    struct proc *idle = &proctab[0];
    idle->state = PROC_RUNNING;
    idle->name = idle->nametext;
    idle->leader = idle;
    scopy(idle->nametext, "IDLE", 18);
    idle->kstack = kalloc(9);           /* its real stack is boot_stack; nobody measures it */
    current = idle;
    next_pid = 1;
    name_lock(tfs_lock, "filesystem");
    name_lock(disk_lock, "disk");
    name_lock(host_lock, "hostbridge");
    name_lock(sound_lock, "sound");
    name_lock(load_lock, "loader");
    name_lock(con_lock(0), "screen1");
    name_lock(con_lock(1), "screen2");
    name_lock(con_lock(2), "screen3");
    name_lock(con_lock(NCON), "windows");
}

struct proc *proc_find(int pid)
{
    for (int i = 0; i < NPROC; i++) {
        if (proctab[i].state && proctab[i].pid == pid) return &proctab[i];
    }
    return NULL;
}

/* Has somebody been woken by the end of p, but not yet run to fetch its exit code? */
static int is_awaited(struct proc *p)
{
    for (int i = 1; i < NPROC; i++) {
        if (proctab[i].state && proctab[i].state != PROC_ENDED && proctab[i].channel == (int)p && &proctab[i] != p) return 1;
    }
    return 0;
}

/* Shells and what they start themselves. */
static int is_for_user(void)
{
    return current->base == 0 || current->parent == 1;
}

/* An unused slot, or else the oldest ended process that nobody is waiting for. The last one is kept for
   commands typed at a prompt: when a program has filled the table, the user must still be able to run KILL. */
static struct proc *find_slot(void)
{
    struct proc *empty = NULL;
    struct proc *old = NULL;
    int usable = 0;
    for (int i = 1; i < NPROC; i++) {
        struct proc *p = &proctab[i];
        if (p->state == 0) {
            if (empty == NULL) empty = p;
            usable++;
        }
        else if (p->state == PROC_ENDED && !is_awaited(p)) {
            if (old == NULL || p->pid < old->pid) old = p;
            usable++;
        }
    }
    if (usable == 1 && !is_for_user()) return NULL;
    return empty ? empty : old;
}

/* Could proc_new() succeed now? */
int proc_room(void)
{
    return find_slot() != NULL;
}

struct proc *proc_new(char *name, int console)
{
    struct proc *p = find_slot();
    if (p == NULL) return NULL;
    int stack = p->kstack;                      /* a slot keeps its kernel stack for the next process */
    kfill(p, 0, sizeof(struct proc) / 2);
    if (stack == 0) stack = kalloc(KSTACK);
    p->kstack = stack;
    *(int *)stack = 12345;                      /* a mark that a stack overflow would destroy */
    if (p >= proc_end) proc_end = p + 1;
    do {
        p->pid = next_pid++;
        if (next_pid > 9841) next_pid = 2;
    } while (proc_find(p->pid) != NULL);
    p->leader = p;
    p->parent = this_program->pid;
    p->console = console;
    p->slice = SLICE;
    p->name = p->nametext;
    scopy(p->nametext, name, 18);
    scopy(p->cwd, this_program->cwd[0] ? this_program->cwd : "C:\\", PATHMAX);
    return p;
}

static void make_ready(struct proc *p)
{
    int f = irq_off();
    p->state = PROC_READY;
    if (current->pid == 0) need_resched = 1;    /* a parent goes on until it waits or its turn ends */
    irq_restore(f);
}

/* Both start functions lay out a kernel stack as if the process had once called context_switch(). */
void proc_start_kernel(struct proc *p, void (*entry)(void))
{
    int *sp = (int *)(p->kstack + KSTACK);
    *--sp = (int)kthread_entry;                 /* where context_switch returns to */
    *--sp = 0;                                  /* FP */
    *--sp = (int)entry;                         /* X  */
    *--sp = 0;                                  /* Y  */
    p->ksp = (int)sp;
    make_ready(p);
}

void proc_start_user(struct proc *p, int entry, int sp, int argc, int argv)
{
    struct trapframe *f = (struct trapframe *)(p->kstack + KSTACK - sizeof(struct trapframe));
    kfill(f, 0, sizeof(struct trapframe) / 2);
    f->efl = p->trusted ? 9 : 9 + 27;           /* interrupts on, and the mode */
    f->epc = entry;
    f->a = argc;
    f->b = argv;
    f->sp = sp;
    int *s = (int *)f;
    *--s = (int)trap_exit;
    *--s = 0;
    *--s = 0;
    *--s = 0;
    p->ksp = (int)s;
    make_ready(p);
}

/* ---------------------------------------------------------------- the scheduler */

/* A program that knows where its text page is may have written there. Only its window manager cares. */
static void note_run(struct proc *p)
{
    if (p->console >= NCON && p->leader->uses >= USES_PAGE) win_ran(p);
}

/* Round robin, with one exception: who is woken may interrupt the one whose turn it is, and also another one that was
   woken, as long as it has ticks left. Afterwards the interrupted one goes on. So a program that wakes often cannot
   stop the turn from going round. Everybody the turn passes, asleep or not, gets new ticks. */
static struct proc *pick_next(void)
{
    struct proc *p;
    while (woken_count) {
        p = woken[woken_count - 1];
        if (p->state == PROC_READY && p->slice > 0) return p;
        woken_count--;
    }
    p = turn;
    if (p->state == PROC_READY && p->slice > 0 && p->pid) return p;
    struct proc *last = p;
    do {
        p++;
        if (p >= proc_end) p = &proctab[1];
        p->slice = SLICE;
        if (p->state == PROC_READY) return turn = p;
    } while (p != last);
    p = win_early();                            /* nobody wants to run: a good time to bring windows up to date */
    if (p != NULL) return p;
    return &proctab[0];
}

/* Gives the processor to the next process. Returns when it is our turn again. Interrupts must be off. */
void schedule(void)
{
    if (serial_user) serial_interrupt();        /* two changes one after the other are longer than its chip can wait */
    struct proc *old = current;
    if (old->state == PROC_RUNNING) old->state = PROC_READY;
    note_run(old);
    need_resched = 0;
    struct proc *next = pick_next();
    next->state = PROC_RUNNING;
    if (next == old) return;
    if (old->pid && *(int *)old->kstack != 12345) panic("Kernel stack overflow in process", old->pid);
    struct proc *program = next->leader;
    struct proc *before = old->leader;
    int *own = before->own;
    if (own) old->own_value = *own;
    current = next;
    sharing = program->threads;
    kstack_top = next->kstack + KSTACK;
    stack_low = next->stackfloor;
    stack_high = next->stacktop;
    if (program->base) {
        int pid = program->pid;
        running_pid = pid;
        own = program->own;
        if (own) *own = next->own_value;
        own = program->me;
        if (own) *own = next == program ? MAIN_THREAD : next->pid;
        if (pid != guarded_pid) {               /* 2027-01-01: every switch emptied the guard. Asleep or in turn with its own threads, a program keeps its pages */
            guarded_pid = pid;
            guard_clear();
            for (struct binding *b = BINDINGS(program); b->library; b++) *b->word = b->variables;
        }
    }
    if (next->pid) announce_now(3, program, next->name);
    context_switch(&old->ksp, next->ksp);
}

/* Would anybody use the time while this one sleeps? */
int others_ready(void)
{
    for (struct proc *p = &proctab[1]; p < proc_end; p++) {
        if (p->state == PROC_READY && p != current) return 1;
    }
    return 0;
}

void yield(void)
{
    int f = irq_off();
    if (!need_resched) {                        /* it gives the rest of its turn away */
        if (turn == current) current->slice = 0;
        else if (woken_count) woken_count--;
    }
    schedule();
    irq_restore(f);
}

/* ---------------------------------------------------------------- sleeping and waking */

static int sleep_as(int state, void *channel, int interruptible)
{
    int f = irq_off();
    struct proc *p = current;
    if (interruptible && p->killed) {
        irq_restore(f);
        return E_INTR;
    }
    p->channel = (int)channel;
    p->interruptible = interruptible;
    p->state = state;
    schedule();
    p->channel = 0;
    p->interruptible = 0;
    irq_restore(f);
    return interruptible && p->killed ? E_INTR : 0;
}

/* Sleeps until wakeup(channel). To miss no wake-up, test the condition and call this with interrupts off. */
int sleep_on(void *channel, int interruptible)
{
    return sleep_as(PROC_SLEEPING, channel, interruptible);
}

int sleep_ticks(int n)
{
    int f = irq_off();
    int until = ticks + n;
    int result = 0;
    current->wake_at = until;
    while (ticks < until && result == 0) {
        result = sleep_on(current, 1);
        if (current->wake_at == 0) break;       /* woken early on purpose */
    }
    current->wake_at = 0;
    irq_restore(f);
    return result;
}

void wake(struct proc *p)
{
    p->state = PROC_READY;
    if (woken_count < NPROC) woken[woken_count++] = p;
    need_resched = 1;
}

void wakeup(void *channel)
{
    int f = irq_off();
    struct proc *end = proc_end;
    for (struct proc *p = proctab; p < end; p++) {
        if (p->channel == (int)channel && (p->state == PROC_SLEEPING || p->state == PROC_WAITING)) wake(p);
    }
    irq_restore(f);
}

/* Wakes one sleeper: the first in the table behind the running process, so that everybody gets a turn.
   For locks, where waking them all would only make all but one go back to sleep. */
static void wake_one(void *channel)
{
    int f = irq_off();
    struct proc *p = current;
    for (int i = 0; i < NPROC; i++) {
        p++;
        if (p >= proc_end) p = proctab;
        if (p->state == PROC_SLEEPING && p->channel == (int)channel) {
            wake(p);
            break;
        }
    }
    irq_restore(f);
}

/* 100 times a second, with interrupts off. */
void timer_tick(int from_user)
{
    ticks++;
    current->ticks++;
    note_run(current);
    struct proc *end = proc_end;
    for (struct proc *p = &proctab[1]; p < end; p++) {
        if (p->state == PROC_SLEEPING && p->wake_at && p->wake_at <= ticks) wake(p);
    }
    if (current->slice > 0) current->slice--;
    if (current->slice == 0) need_resched = 1;
}

/* ---------------------------------------------------------------- locks */

/* The kernel is not preempted, so between the test and the assignment nobody can come in between. Only
   the sleeping in the loop lets others run, and after it the test is made again. */
void lock(struct lock *l)
{
    if (l->held) {
        if (l->owner == current->pid) panic("Lock taken twice by process", current->pid);
        l->contended++;
        l->waiters++;
        current->lock = 1 + (l - locktab);
        while (l->held) sleep_on(l, 0);
        current->lock = 0;
        l->waiters--;
    }
    l->held = 1;
    l->owner = current->pid;
    l->since = ticks;
    l->acquired++;
}

void unlock(struct lock *l)
{
    l->held = 0;
    l->owner = 0;
    if (l->waiters) wake_one(l);
}

/* ---------------------------------------------------------------- the end of a process */

static void leave_children(int pid)
{
    for (int i = 1; i < NPROC; i++) {
        struct proc *p = &proctab[i];
        if (p->state && p->parent == pid) {
            p->parent = 0;
            if (p->state == PROC_ENDED) p->state = 0;
        }
    }
}

/* A thread ends, but not its program. Never returns. */
void thread_end(int code)
{
    struct proc *p = current;
    struct proc *program = p->leader;
    if (!program->ending && !program->killed) thread_leaves();
    shared_leaves();
    /* Another thread may be asleep in a call that is going to write there. Then the stack stays until the program ends. */
    if (!thread_uses(p->stackfloor, p->stacktop - p->stackfloor)) mem_free_stack(p->stackfloor, program->pid);
    irq_off();
    program->ticks += p->ticks;
    p->ticks = 0;
    p->exitcode = code;
    p->state = program->ending || program->killed ? 0 : PROC_ENDED;
    wakeup(p);
    if (--program->threads == 0) wakeup(&program->threads);
    schedule();
    panic("An ended thread came back", p->pid);
}

/* The running program is going to end. The first of its threads that gets here decides how; the others are stopped. */
void proc_ending(int code, int cut_short)
{
    struct proc *p = this_program;
    if (p->ending) return;
    p->ending = 1 + cut_short;
    p->exitcode = code;
    if (p->threads == 0) return;
    proc_kill(p);
    current->killed = 0;                        /* this one still has something to say */
}

/* Ends the running program with all its threads. Never returns. A file that it was replacing when it was cut short
   keeps its old content. The main thread cleans up, after all the others have ended: each of them may be in the
   middle of something and has to finish that first. */
void proc_exit(int code, int cut_short)
{
    struct proc *p = this_program;
    proc_ending(code, cut_short);
    if (p != current) thread_end(code);
    while (p->threads) sleep_on(&p->threads, 0);
    cut_short = p->ending == 2;
    p->killed = 0;                              /* closing files may sleep; let it finish in peace */
    p->own = p->me = NULL;
    shared_leaves();
    win_manager_ends();
    win_opener_ends(p->pid);
    for (int h = 0; h < NHANDLE; h++) {
        if (p->handles[h]) {
            if (cut_short) file_undo(p->handles[h], 0);
            file_close(p->handles[h]);
            p->handles[h] = NULL;
        }
    }
    delete_temporaries(p->pid);
    pins_leave(p->pid);
    voices_leave(p->pid);
    watch_leave(p->pid);
    if (__trit(p->uses, 0) == 1) con_setmode(&consoles[p->console], 0);
    if (consoles[p->console].mouse_user == p->pid) consoles[p->console].mouse_user = 0;
    if (__trit(p->uses, 1) == 1) consoles[p->console].writers--;
    con_forget_line(&consoles[p->console], p->pid);
    leave_children(p->pid);
    if (mem_repair(&user_heap, p->pid)) {
        con_puts(&consoles[p->console], p->name);
        con_puts(&consoles[p->console], " wrote outside the memory it was given.\n");
    }
    mem_free_owner(&user_heap, p->pid);
    library_leave(BINDINGS(p));
    irq_off();
    announce(2, p, p->name);
    p->state = p->parent ? PROC_ENDED : 0;      /* without a parent nobody will ask for the code */
    wakeup(p);
    if (p->parent == 1) {
        proctab[1].wake_at = 0;                 /* the system process restarts shells: end its sleep now */
        wakeup(&proctab[1]);
    }
    win_left(p->console);
    schedule();
    panic("An ended process came back", p->pid);
}

/* A process inside the kernel cannot be torn away: it might hold a lock. It is marked, woken if its
   sleep allows that, and ends itself on the way out. The one who kills goes on running: it may have a
   whole list, and its victims should not get the time to start new ones. All threads of a program end together. */
void proc_kill(struct proc *victim)
{
    int f = irq_off();
    for (struct proc *p = &proctab[1]; p < &proctab[NPROC]; p++) {
        if (p->state == 0 || p->state == PROC_ENDED || p->leader != victim->leader) continue;
        p->killed = 1;
        if (p->interruptible && (p->state == PROC_SLEEPING || p->state == PROC_WAITING)) make_ready(p);
    }
    irq_restore(f);
}

int proc_wait(int pid)
{
    int f = irq_off();
    struct proc *p = proc_find(pid);
    if (p == NULL || p == this_program || p != p->leader) {      /* for threads there is thread_join() */
        irq_restore(f);
        return E_NOTFOUND;
    }
    while (p->pid == pid && p->state != 0 && p->state != PROC_ENDED) {
        if (sleep_as(PROC_WAITING, p, 1) < 0) {
            irq_restore(f);
            return E_INTR;
        }
    }
    int code = E_NOTFOUND;
    if (p->pid == pid && p->state == PROC_ENDED) {
        code = p->exitcode;
        p->state = 0;
    }
    irq_restore(f);
    return code;
}
