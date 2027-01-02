/* thread.c - several threads in one program, and what they wait for.
 *
 * A thread is a line of the process table with a kernel stack and a stack in the memory of its program. The main
 * thread is the one that the program started with. It is the `leader` of the others and has everything that they
 * share. How a program with several threads ends is in proc_exit().
 *
 * The things threads wait for are single words in the memory of the program, so that they cost no system call as
 * long as nobody has to wait: swap.asm of the library changes them with an exchange that before_user() makes indivisible.
 *
 *   mutex       0 free; else the name of the thread that has it, negative when others wait for it. The name is the
 *               number of the thread, and 1 for the main thread. schedule() puts it into a word of the program, `me`.
 *               2026-12-25: was an address on the stack of the thread. The next thread gets the same stack, so nobody
 *               could tell that the owner had ended. Programs compiled before still do it that way, see holder_of().
 *   semaphore   how many may still pass; negative: how many wait
 *   condition   how many wait
 *
 * A word that says "somebody waits" is only ever changed here, and the kernel is not preempted. Whoever is woken has
 * got already what it waited for, so nobody can snatch it away, and whoever waits longest is the first.
 */
#include "kernel.h"

static int next_turn;

/* ---------------------------------------------------------------- memory in use */

/* The memory that the present system call of each thread works with: from and end of what it reads, from and end of what
   it writes. A call can sleep, and what another thread frees meanwhile may go to another program at once. bad_source()
   and bad_buffer() note every address here that a call was given, so that none can be forgotten.
   2026-12-25: was a list of the calls that write. It lacked those that read, looked only at the beginning of the memory,
   and took a thread that was awake again, but had not run yet, for one that was done. */
static struct { int from, end; } used[NPROC][2];

void thread_note(int writes, int from, int size)
{
    int end = from + size;
    if (size <= 0 || end <= 0) return;              /* all of it is the kernel's. It may also begin there and end in the program */
    int i = current - proctab;
    if (used[i][writes].end == 0 || from < used[i][writes].from) used[i][writes].from = from;
    if (end > used[i][writes].end) used[i][writes].end = end;
}

static void forget(struct proc *p)
{
    int i = p - proctab;
    used[i][0].end = used[i][1].end = 0;
}

void thread_done(void) { forget(current); }

/* Is another thread in the middle of a system call that works with a part of this piece of memory? */
int thread_uses(int from, int size)
{
    for (int i = 1; i < NPROC; i++) {
        struct proc *p = &proctab[i];
        if (p->state == 0 || p->state == PROC_ENDED || p->leader != this_program || p == current) continue;
        for (int k = 0; k < 2; k++) {
            if (used[i][k].end > from && used[i][k].from < from + size) return 1;
        }
    }
    return 0;
}

/* ---------------------------------------------------------------- threads */

int thread_start(struct newthread *wanted, int *me)
{
    struct proc *program = this_program;
    int top;
    if (bad_source(wanted, sizeof(struct newthread))) return E_INVALID;
    struct newthread t = *wanted;
    int start = (int)t.start;
    if (t.stack < 1 || t.stack > UPPER_SIZE / 2 || start < program->base || start >= program->stackfloor) return E_INVALID;
    if ((int)t.own < program->base || (int)t.own > program->stackfloor - 2) return E_INVALID;
    if (me && ((int)me < program->base || (int)me > program->stackfloor - 2)) return E_INVALID;
    if (current->killed) return E_INTR;             /* the program is ending: no new ones */
    if (!proc_room()) return E_MANYPROG;
    int floor = mem_stack(t.stack, program->pid, &top);
    if (floor == 0) return E_NOMEM;
    struct proc *p = proc_new(program->nametext, program->console);
    p->leader = program;
    forget(p);                                      /* the thread before it in this line may have ended in a call */
    p->cwd[0] = 0;                                  /* that of the leader counts */
    p->base = program->base;
    p->size = program->size;
    p->trusted = program->trusted;
    p->background = program->background;
    p->stackfloor = floor;
    p->stacktop = top;
    sharing = ++program->threads;
    program->swap = (int)t.swap;
    program->swapped = (int)t.swapped;
    program->own = t.own;
    program->me = me;
    int *sp = (int *)top;
    *--sp = (int)t.argument;                        /* as if start(function, argument) had been called ... */
    *--sp = (int)t.function;
    *--sp = 0;                                      /* ... from nowhere */
    proc_start_user(p, start, (int)sp, 0, 0);
    return p->pid;
}

/* The main thread cannot go before the others. It waits until they have ended; then the call returns to it. */
int thread_exit(int code)
{
    if (current != this_program) thread_end(code);
    thread_leaves();
    shared_leaves();
    while (current->threads) {
        if (sleep_on(&current->threads, 1) < 0) return E_INTR;
    }
    return 0;
}

/* Waits for the end of a thread of the same program and returns its exit code. Only one can have that. */
int thread_join(int number)
{
    int f = irq_off();
    struct proc *p = proc_find(number);
    int result = E_NOTFOUND;
    if (p == NULL || p->leader != this_program || p == this_program) p = NULL;
    else if (p == current) {
        result = E_INVALID;
        p = NULL;
    }
    while (p && p->pid == number && p->state != 0 && p->state != PROC_ENDED) {
        if (sleep_on(p, 1) < 0) {
            irq_restore(f);
            return E_INTR;
        }
    }
    if (p && p->pid == number && p->state == PROC_ENDED) {
        result = p->exitcode;
        p->state = 0;
    }
    irq_restore(f);
    return result;
}

int thread_self(void) { return current->pid; }

/* The main thread has called thread_exit() and waits for the others. It never goes back to its own work. */
static int has_left(struct proc *p) { return p->leader == p && p->channel == (int)&p->threads; }

/* What a thread writes into a mutex that it takes. */
static int name_of(struct proc *p)
{
    return p == p->leader ? MAIN_THREAD : p->pid;
}

/* The thread of this program that has the mutex, NULL when it has ended. */
static struct proc *holder_of(struct proc *program, int word)
{
    if (word < 0) word = -word;
    for (struct proc *p = &proctab[1]; p < &proctab[NPROC]; p++) {
        if (p->state == 0 || p->state == PROC_ENDED || p->leader != program || has_left(p)) continue;
        if (word == name_of(p) || program->me == NULL && word >= p->stackfloor && word <= p->stacktop) return p;
    }
    return NULL;
}

/* The thread whose end this one waits for: thread_join() sleeps on the line of the other one. */
static struct proc *joins(struct proc *p)
{
    struct proc *other = (struct proc *)p->channel;
    for (int i = 1; i < NPROC; i++) {
        if (other == &proctab[i] && other != p && other->leader == p->leader) return other;
    }
    return NULL;
}

/* All threads of the program wait for something that only another one of them could do. */
static int stands_still(struct proc *program)
{
    if (program->ending || program->killed) return 0;
    for (struct proc *p = &proctab[1]; p < &proctab[NPROC]; p++) {
        if (p->state == 0 || p->state == PROC_ENDED || p->leader != program) continue;
        if (p->waits == 0 && !has_left(p) && joins(p) == NULL) return 0;
        if (p->waits == WAITS_SHARED) {             /* another program may give it back */
            struct proc *owner = shared_owner(p);
            if (owner == NULL || owner->leader != program) return 0;
        }
    }
    return 1;
}

/* 0 behind the last one, 2 when its program stands still for ever, else 1. */
int thread_info(int index, struct threadinfo *info)
{
    if (index < 0 || bad_buffer(info, sizeof(struct threadinfo))) return E_INVALID;
    for (struct proc *p = proctab; p < &proctab[NPROC]; p++) {
        if (p->state == 0 || index-- > 0) continue;
        struct proc *other = p->waits == WAITS_MUTEX ? holder_of(p->leader, *p->wait_at) : p->waits == WAITS_SHARED ? shared_owner(p) : joins(p);
        info->thread = p->pid;
        info->program = p->leader->pid;
        info->state = p->state;
        info->ticks = p->ticks;
        info->waits = p->waits ? p->waits : other ? WAITS_THREAD : has_left(p) ? WAITS_OTHERS : 0;
        info->address = (int)p->wait_at;
        info->holder = other ? other->pid : 0;
        return p->base && stands_still(p->leader) ? 2 : 1;
    }
    return 0;
}

/* ---------------------------------------------------------------- waiting */

static void queue_up(struct proc *p, int kind, int *at)
{
    p->waits = kind;
    p->wait_at = at;
    p->wait_turn = next_turn++;
    p->got = 0;
}

/* Sleeps until somebody has handed over what this thread waits for. */
static int wait_for(int kind, int *at)
{
    queue_up(current, kind, at);
    thread_done();                                  /* nothing is read or written here after the sleep */
    while (current->waits) {
        if (sleep_on(at, 1) < 0) {
            current->waits = 0;
            return E_INTR;
        }
    }
    return current->got;
}

/* Who waits longest for this? The number of all who do goes to *count. */
static struct proc *first_waiting(int kind, int *at, int *count)
{
    struct proc *first = NULL;
    *count = 0;
    for (struct proc *p = &proctab[1]; p < &proctab[NPROC]; p++) {
        if (p->state != PROC_SLEEPING || p->waits != kind || p->wait_at != at || p->leader != this_program) continue;
        ++*count;
        if (first == NULL || p->wait_turn - first->wait_turn < 0) first = p;
    }
    return first;
}

void hand_over(struct proc *p, int got)
{
    int f = irq_off();
    p->got = got;
    p->waits = 0;
    wake(p);
    irq_restore(f);
}

/* ---------------------------------------------------------------- mutexes */

/* 0, or 1 when the thread that had it has ended without unlocking it: what it guards may be half changed. */
int mutex_lock(int *m, int trying)
{
    if (bad_buffer(m, 2)) return E_INVALID;
    if (*m && holder_of(this_program, *m)) {
        if (trying) return E_DENIED;
        if (*m > 0) *m = -*m;                       /* so that its holder asks us when it lets go */
        return wait_for(WAITS_MUTEX, m);
    }
    int ended = *m != 0;
    *m = name_of(current);
    return ended;
}

static void hand_on(int *m, int ended)
{
    int count;
    struct proc *p = first_waiting(WAITS_MUTEX, m, &count);
    *m = p == NULL ? 0 : count > 1 ? -name_of(p) : name_of(p);
    if (p) hand_over(p, ended);
}

int mutex_free(int *m)
{
    if (bad_buffer(m, 2) || *m == 0) return E_INVALID;
    if (holder_of(this_program, *m) != current) return E_DENIED;
    hand_on(m, 0);
    return 0;
}

/* The running thread ends. A mutex that others wait for is handed on now. One that nobody waits for is not known here;
   mutex_lock() finds out when somebody wants it. */
void thread_leaves(void)
{
    for (struct proc *p = &proctab[1]; p < &proctab[NPROC]; p++) {
        if (p->state != PROC_SLEEPING || p->waits != WAITS_MUTEX || p->leader != this_program || bad_buffer(p->wait_at, 2)) continue;
        if (holder_of(this_program, *p->wait_at) == current) hand_on(p->wait_at, 1);
    }
}

/* ---------------------------------------------------------------- semaphores and conditions */

int sem_wait(int *s)
{
    if (bad_buffer(s, 2)) return E_INVALID;
    if (--*s >= 0) return 0;
    return wait_for(WAITS_SEMAPHORE, s);
}

int sem_post(int *s)
{
    int count;
    if (bad_buffer(s, 2)) return E_INVALID;
    ++*s;
    struct proc *p = first_waiting(WAITS_SEMAPHORE, s, &count);
    if (p) hand_over(p, 0);
    return 0;
}

/* Lets go of the mutex and falls asleep, and nothing can happen in between. Comes back with the mutex. */
int cond_wait(int *c, int *m)
{
    if (bad_buffer(c, 2) || bad_buffer(m, 2) || *m == 0) return E_INVALID;
    if (holder_of(this_program, *m) != current) return E_DENIED;
    ++*c;
    current->wait_mutex = m;
    hand_on(m, 0);
    return wait_for(WAITS_CONDITION, c);
}

/* Who is woken needs the mutex first, and as a rule the caller still has it. So it moves over to those who wait for
   the mutex, without waking up in between. */
int cond_wake(int *c, int all)
{
    int count;
    if (bad_buffer(c, 2)) return E_INVALID;
    do {
        struct proc *p = first_waiting(WAITS_CONDITION, c, &count);
        if (p == NULL) break;
        --*c;
        int *m = p->wait_mutex;
        if (bad_buffer(m, 2)) hand_over(p, E_INVALID);  /* its memory is gone */
        else if (*m == 0 || holder_of(this_program, *m) == NULL) {
            int ended = *m != 0;
            *m = name_of(p);
            hand_over(p, ended);
        }
        else {
            if (*m > 0) *m = -*m;
            queue_up(p, WAITS_MUTEX, m);
            p->channel = (int)m;
        }
    } while (all);
    return 0;
}
