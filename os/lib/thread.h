/* thread.h - several threads in one program, and what they need so that they do not get in each other's way.

   All threads have the same memory, the same open files and the same current directory. Each has a stack of its own, and an
   errno. When main returns, or any of them calls exit() or crashes, all of them end. A program has room for about 20.

       int work(void *argument) { ... return 0; }

       int t = thread_start(work, &something);
       int code = thread_join(t);                                                                                      */
#ifndef THREAD_H
#define THREAD_H

#include <sys.h>

#define THREAD_STACK 2187          /* trytes; printf needs about 600 of them */

int  thread_start(int (*function)(void *), void *argument);        /* the number of the new thread, or an E_ error */
int  thread_start_with(int (*function)(void *), void *argument, int stack);        /* with more or less stack than usual */
int  thread_join(int thread);      /* waits until it ends and returns its result; that can be had only once */
void thread_exit(int code);        /* ends this thread; in main: waits for the others, then ends the program */
int  thread_self(void);
int  thread_yield(void);           /* lets others run first */
int  thread_info(int index, struct threadinfo *info);      /* all threads of all programs; 0 behind the last one, 2 when
                                      all threads of its program wait for each other and none can ever go on */

/* A mutex: one thread has it, the others wait. Only the one that has it can unlock it; for others that is E_DENIED.
   Locking it twice means waiting for oneself, for ever. A thread that ends without unlocking it leaves it to the next
   one, and that one is told: what the mutex guards may be half changed. All zeros is free:  mutex_t door;               */
typedef struct { int holder; } mutex_t;
int  mutex_lock(mutex_t *m);       /* 0, or 1 when the thread that had it has ended */
int  mutex_trylock(mutex_t *m);    /* never waits: 1 (or 2, its owner has ended) when we have it now, else 0 */
int  mutex_unlock(mutex_t *m);

/* A mutex with a name, for several programs: all that open the same name get the same mutex. 1 to 15 characters without
   spaces; capital letters do not matter. When the program that has it ends or crashes, or closes the handle, it is unlocked,
   and the next one is told. With MUTEX_STAYS it remains locked then, until any program gives it back or the computer is
   switched off; that holds for all as soon as one has opened it so. dos_close() closes the handle.                     */
int  mutex_open(const char *name, int how);        /* a handle, or an E_ error. how: 0 or MUTEX_STAYS */
int  mutex_take(int handle, int ms);       /* 1 when we have it now, 2 when the one before has ended with it, 0 when the
                                      time is over. ms -1: as long as it takes; 0: do not wait. E_DENIED: we have it */
int  mutex_give(int handle);
int  mutex_info(int index, struct mutexinfo *info);        /* all of them; 0 behind the last one */

/* A semaphore: a number of free places. It starts with that number:  sem_t seats = { 3 };                              */
typedef struct { int count; } sem_t;
int  sem_wait(sem_t *s);           /* takes a place, or waits until there is one */
int  sem_post(sem_t *s);           /* gives one back; any thread may do that */

/* A condition: wait until another thread has changed something. Always in a loop, and always with the mutex that belongs
   to what is looked at:
       mutex_lock(&m);  while (queue == 0) cond_wait(&changed, &m);  ...  mutex_unlock(&m);                             */
typedef struct { int waiting; } cond_t;
int  cond_wait(cond_t *c, mutex_t *m);     /* unlocks m, waits for the signal, locks m again; result as mutex_lock */
int  cond_signal(cond_t *c);       /* wakes the one that waits longest */
int  cond_broadcast(cond_t *c);    /* wakes them all */

#endif
