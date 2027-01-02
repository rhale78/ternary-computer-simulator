/* CULPRIT.C - who spoils this number?
 *
 * Three threads fill a table. One of them does not count well and writes one place too far, where something else
 * lives. The number there is wrong afterwards, but nothing says when it happened, or who it was.
 *
 * The chip U26 looks at every transfer on the bus. watch_place() gives it an address, and watch_wait() tells what has
 * touched it. Take the program apart: which thread is it, and which line? */
#include <stdio.h>
#include <thread.h>
#include <watch.h>

#define WORKERS 3
#define SHARE   9

static struct {
    int table[WORKERS * SHARE];
    int treasure;                       /* right behind the table */
} memory;

static void fill(int first, int last, int with)
{
    for (int i = first; i <= last; i++) {
        memory.table[i] = with;
    }
}

static int anna(void *unused)  { fill(0, SHARE - 1, 1);                       return 0; }
static int ben(void *unused)   { fill(SHARE, 2 * SHARE - 1, 2);               return 0; }
static int carla(void *unused) { fill(2 * SHARE, 3 * SHARE, 3);               return 0; }

static char *names[WORKERS] = { "Anna", "Ben", "Carla" };

int main(void)
{
    struct touch t;
    int threads[WORKERS];
    memory.treasure = 1000;
    if (watch_place(0, &memory.treasure, sizeof(memory.treasure), WATCH_WRITES) < 0) {
        printf("Another program uses the bus watcher.\n");
        return 1;
    }
    threads[0] = thread_start(anna, NULL);
    threads[1] = thread_start(ben, NULL);
    threads[2] = thread_start(carla, NULL);
    if (watch_wait(&t, 2000) == 1) {
        printf("Somebody has written to the treasure. It is %d now.\n", memory.treasure);
        if (t.by_chip) {
            printf("A chip did it, not the processor.\n");
        }
        for (int i = 0; i < WORKERS; i++) {
            if (threads[i] == t.thread) {
                printf("It was %s, %d trytes behind the start of fill().\n", names[i], t.code - (int)fill);
            }
        }
    }
    for (int i = 0; i < WORKERS; i++) {
        thread_join(threads[i]);
    }
    /* Now count: 27 places in the table, and how many writes? */
    bus_start();
    fill(0, WORKERS * SHARE - 1, 0);
    bus_stop();
    printf("Filling 27 places took %d writes, and %d instructions.\n", bus_count(BUS_WRITES), bus_count(BUS_INSTRUCTIONS));
    return 0;
}
