/* THREAD1.C - two threads add to one counter, with and without a lock */
#include <stdio.h>
#include <thread.h>

#define ROUNDS 300000
volatile int plain;
volatile int locked;
mutex_t guard;

int work(void *arg)
{
    int i;

    for (i = 0; i < ROUNDS; i++) {
        plain = plain + 1;
        mutex_lock(&guard);
        locked = locked + 1;
        mutex_unlock(&guard);
    }
    return 0;
}

int main(void)
{
    int a = thread_start(work, NULL);
    int b = thread_start(work, NULL);

    thread_join(a);
    thread_join(b);
    printf("expected %d, without lock %d, with lock %d\n", 2 * ROUNDS, plain, locked);
    return 0;
}
