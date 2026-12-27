/* shared.c - mutexes with a name, for several programs.
 *
 * The mutexes of thread.c are words in the memory of a program. They cost next to nothing, and they are gone with the
 * program. These here belong to the system: whoever opens the same name gets the same mutex. A program has them as
 * handles, so they are closed when it ends, however it ends.
 *
 * What one has locked that ends, or that closes the handle, is unlocked, and the next one is told. Only a mutex that
 * was opened with MUTEX_STAYS remains locked then, until any program gives it back: the lock says something about the
 * world, not about a program, such as "the copy to H: is only half done".
 *
 * A line of the table is in use while somebody has the mutex open or it is locked. */
#include "kernel.h"

#define NSHARED 27
#define NOBODY  -1          /* owner: it stays locked, but the thread that did it has ended */

/* The web debugger reads this table from memory; the layout is documented in docs/spec/04-os.md. */
static struct shared {
    int owner;              /*  0  number of a thread, 0 free, NOBODY */
    int opened;             /*  2  how many openings there are */
    int stays;              /*  4 */
    int left;               /*  6  the last owner ended without giving it back; the next one is told */
    struct file *by;        /*  8  the opening with which it was locked */
    char name[NAMELEN];     /* 10 */
} shared[NSHARED];          /* 26 trytes each */

static int next_turn;

int shared_open(char *name, int how)
{
    struct shared *place = NULL;
    int n = slen(name);
    if (n == 0 || n >= NAMELEN || how < 0 || how > MUTEX_STAYS) return E_INVALID;
    for (int i = 0; i < n; i++) {
        if (name[i] <= ' ' || name[i] == 127) return E_INVALID;
    }
    for (struct shared *m = shared; m < &shared[NSHARED]; m++) {
        if (m->opened == 0 && m->owner == 0) {
            if (place == NULL) place = m;
        }
        else if (same_name(m->name, name)) {
            place = m;
            break;
        }
    }
    if (place == NULL) return E_MANYOPEN;
    if (place->opened == 0 && place->owner == 0) {
        kfill(place, 0, sizeof(struct shared) / 2);
        scopy(place->name, name, NAMELEN);
    }
    place->opened++;
    if (how) place->stays = 1;
    return place - shared;
}

/* The next one gets it, whoever waits longest. */
static void pass_on(struct shared *m, int ended)
{
    struct proc *first = NULL;
    for (struct proc *p = &proctab[1]; p < &proctab[NPROC]; p++) {
        if (p->state != PROC_SLEEPING || p->waits != WAITS_SHARED || p->wait_at != &m->owner) continue;
        if (first == NULL || p->wait_turn - first->wait_turn < 0) first = p;
    }
    m->by = NULL;                                   /* it writes that itself when it is awake */
    m->owner = first ? first->pid : 0;
    m->left = ended && first == NULL;
    if (first) hand_over(first, 1 + ended);
}

static void owner_ends(struct shared *m)
{
    if (!m->stays) pass_on(m, 1);
    else {
        m->by = NULL;
        m->owner = NOBODY;
    }
}

/* The running thread ends. */
void shared_leaves(void)
{
    for (struct shared *m = shared; m < &shared[NSHARED]; m++) {
        if (m->owner == current->pid) owner_ends(m);
    }
}

void shared_close(struct file *f)
{
    struct shared *m = &shared[f->con];
    if (m->by == f) owner_ends(m);
    m->opened--;
}

/* 1 when it is ours now, 2 when it is and the one before has ended without giving it back, 0 when the time is over.
   ms as in net_receive(). */
int shared_take(struct file *f, int ms)
{
    struct shared *m = &shared[f->con];
    if (m->owner == current->pid) return E_DENIED;
    if (m->owner == 0) {
        int left = m->left;
        m->left = 0;
        m->owner = current->pid;
        m->by = f;
        return 1 + left;
    }
    if (ms == 0) return 0;
    int flags = irq_off();
    int until = ms < 0 ? NEVER : ticks + ms / 10 + (ms % 10 > 0);
    int result = 0;
    current->waits = WAITS_SHARED;
    current->wait_at = &m->owner;
    current->wait_turn = next_turn++;
    while (current->waits && ticks < until && result == 0) {
        current->wake_at = ms < 0 ? 0 : until;
        result = sleep_on(m, 1);
        current->wake_at = 0;
    }
    if (current->waits == 0) {
        m->by = f;
        result = current->got;
    }
    current->waits = 0;
    irq_restore(flags);
    return result;
}

int shared_give(struct file *f)
{
    struct shared *m = &shared[f->con];
    if (m->owner == 0) return E_INVALID;
    if (m->owner != current->pid && m->owner != NOBODY) return E_DENIED;
    pass_on(m, 0);
    return 0;
}

/* Who has to do something before p can go on? NULL where that is not certain: p waits only for a time, or any program
   may give the mutex back. */
struct proc *shared_owner(struct proc *p)
{
    return p->wake_at || *p->wait_at <= 0 ? NULL : proc_find(*p->wait_at);
}

/* 1, or 0 behind the last one. */
int shared_info(int index, struct mutexinfo *info)
{
    if (index < 0 || bad_buffer(info, sizeof(struct mutexinfo))) return E_INVALID;
    for (struct shared *m = shared; m < &shared[NSHARED]; m++) {
        if (m->opened == 0 && m->owner == 0 || index-- > 0) continue;
        info->address = (int)&m->owner;
        info->owner = m->owner;
        info->opened = m->opened;
        info->stays = m->stays;
        info->waiting = 0;
        for (struct proc *p = &proctab[1]; p < &proctab[NPROC]; p++) {
            info->waiting += p->state == PROC_SLEEPING && p->waits == WAITS_SHARED && p->wait_at == &m->owner;
        }
        scopy(info->name, m->name, NAMELEN);
        return 1;
    }
    return 0;
}
