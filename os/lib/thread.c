/* thread.c - threads, and the locks between them. As long as nobody has to wait, a lock costs no system call: the word in it
   is changed by __swap_if, see swap.asm. What the words mean is in the kernel, in its thread.c. */
#include <thread.h>
#include <stdlib.h>
#include "internal.h"

int  __swap_if(int *word, int old, int new);
void __swap_first(void);
void __swap_done(void);

/* The name of the running thread in a mutex: its number, and 1 for the main thread. The kernel writes it at every switch. */
static int me = 1;

static int leaving;                        /* the lock of exit(), and the thread that is in it */
static int leaver;

static int lock_word(int *m)
{
    if (m == NULL) {                       /* one thread cleans up; a second one waits here until all are ended */
        if (leaver == thread_self()) {
            return 0;                      /* a function of atexit() has called exit() */
        }
        lock_word(&leaving);
        leaver = thread_self();
        return 0;
    }
    if (*m == 0 && __swap_if(m, 0, me)) {
        return 0;
    }
    return __syscall(SYS_MUTEXLOCK, (int)m, 0, 0, 0);
}

static int unlock_word(int *m)
{
    if (*m == me && __swap_if(m, me, 0)) {
        return 0;
    }
    return __syscall(SYS_MUTEXFREE, (int)m, 0, 0, 0);
}

/* --- threads --- */

/* Every thread begins here. */
static void begin(int (*function)(void *), void *argument)
{
    thread_exit((*function)(argument));
}

int thread_start_with(int (*function)(void *), void *argument, int stack)
{
    struct newthread t;
    int number;
    __lock = lock_word;                    /* from now on malloc and the files are used by several */
    __unlock = unlock_word;
    t.start = begin;
    t.function = function;
    t.argument = argument;
    t.stack = stack;
    t.swap = __swap_first;
    t.swapped = __swap_done;
    t.own = &errno;
    number = __syscall(SYS_THREAD, (int)&t, (int)&me, 0, 0);
    if (number < 0) {
        errno = number;
    }
    return number;
}

int thread_start(int (*function)(void *), void *argument)
{
    return thread_start_with(function, argument, THREAD_STACK);
}

void thread_exit(int code)
{
    __syscall(SYS_THREADEXIT, code, 0, 0, 0);
    exit(code);                            /* only main comes back from there, when all the others have ended */
}

int thread_join(int thread)  { return __syscall(SYS_THREADJOIN, thread, 0, 0, 0); }
int thread_self(void)        { return __syscall(SYS_THREADSELF, 0, 0, 0, 0); }
int thread_yield(void)       { return __syscall(SYS_YIELD, 0, 0, 0, 0); }
int thread_info(int index, struct threadinfo *info) { return __syscall(SYS_THREADINFO, index, (int)info, 0, 0); }

/* --- mutexes --- */

int mutex_lock(mutex_t *m)   { return lock_word(&m->holder); }
int mutex_unlock(mutex_t *m) { return unlock_word(&m->holder); }

int mutex_trylock(mutex_t *m)
{
    int got;
    if (m->holder == 0 && __swap_if(&m->holder, 0, me)) {
        return 1;
    }
    got = __syscall(SYS_MUTEXLOCK, (int)m, 1, 0, 0);       /* only the kernel knows whether its owner is still there */
    return got < 0 ? 0 : got + 1;
}

int mutex_open(const char *name, int how) { return __syscall(SYS_MUTEXOPEN, (int)name, how, 0, 0); }
int mutex_take(int handle, int ms)        { return __syscall(SYS_MUTEXTAKE, handle, ms, 0, 0); }
int mutex_give(int handle)                { return __syscall(SYS_MUTEXGIVE, handle, 0, 0, 0); }
int mutex_info(int index, struct mutexinfo *info) { return __syscall(SYS_MUTEXINFO, index, (int)info, 0, 0); }

/* --- semaphores --- */

int sem_wait(sem_t *s)
{
    int count;
    while ((count = s->count) > 0) {
        if (__swap_if(&s->count, count, count - 1)) {
            return 0;
        }
    }
    return __syscall(SYS_SEMWAIT, (int)s, 0, 0, 0);
}

int sem_post(sem_t *s)
{
    int count;
    while ((count = s->count) >= 0) {
        if (__swap_if(&s->count, count, count + 1)) {
            return 0;
        }
    }
    return __syscall(SYS_SEMPOST, (int)s, 0, 0, 0);
}

/* --- conditions --- */

int cond_wait(cond_t *c, mutex_t *m)
{
    return __syscall(SYS_CONDWAIT, (int)c, (int)m, 0, 0);
}

int cond_signal(cond_t *c)
{
    return c->waiting == 0 ? 0 : __syscall(SYS_CONDWAKE, (int)c, 0, 0, 0);
}

int cond_broadcast(cond_t *c)
{
    return c->waiting == 0 ? 0 : __syscall(SYS_CONDWAKE, (int)c, 1, 0, 0);
}
