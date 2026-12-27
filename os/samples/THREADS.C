/* THREADS.C - six threads count prime numbers, each in its own part of the numbers and on its own line of the screen.

   All threads of a program share its memory: they all add to the same `found`, and they all write on the same screen.
   So there is one mutex for both. Whoever wants to change them takes it, and gives it back soon.

   There is only one processor. The threads take turns on it, and together they are not faster than one alone. What they
   make easier is to do several things at once: here the main thread only waits and draws the clock.

   While it runs, look at the view "Operating system" of the simulator, or press Alt+F2 and type PS. */

#include <conio.h>
#include <dos.h>
#include <time.h>
#include <thread.h>

#define THREADS 6
#define PART    9000                    /* so many numbers for each */
#define LEFT    28                      /* where the bars begin */
#define WIDE    45                      /* and how long they can get */

#define PAPER   ATTR(WHITE, DARKBLUE)
#define TITLE   ATTR(YELLOW, DARKBLUE)

mutex_t desk;                           /* whoever has it may write on the screen and change what follows */
int found;                              /* by all together */
int working = THREADS;

int is_prime(int n)
{
    for (int i = 2; i * i <= n; i++) {
        if (n % i == 0) return 0;
    }
    return n > 1;
}

/* What each thread does. `own` tells it which part is its own; its variables lie on its own stack. */
int work(void *own)
{
    int part = (int)own;
    int first = part * PART;
    int mine = 0;
    for (int i = 0; i < PART; i++) {
        int prime = is_prime(first + i);
        mine += prime;
        if (prime || i % (PART / WIDE) == 0) {
            mutex_lock(&desk);
            found += prime;
            con_put(LEFT + i / (PART / WIDE), 4 + 2 * part, 0x2588, ATTR(part + 1, DARKBLUE));
            con_printf(LEFT + WIDE + 1, 4 + 2 * part, PAPER, "%5d", mine);
            con_printf(LEFT, 17, PAPER, "%d primes so far", found);
            mutex_unlock(&desk);
        }
    }
    mutex_lock(&desk);
    working--;
    mutex_unlock(&desk);
    return mine;                        /* thread_join() gets this */
}

int main(void)
{
    int threads[THREADS];
    int sum = 0;
    int began = clock();

    if (con_open() < 0) {
        return 1;
    }
    dos_breakmode(0);                   /* Ctrl+C is a key like the others */
    con_cursor(0, 0, CURSOR_HIDDEN);
    con_fill(0, 0, con.cols, con.rows, ' ', PAPER);
    con_text(2, 1, "Six threads count prime numbers", TITLE);
    for (int i = 0; i < THREADS; i++) {
        con_printf(2, 4 + 2 * i, PAPER, "%6d to %5d", i * PART, (i + 1) * PART - 1);
    }
    for (int i = 0; i < THREADS; i++) {
        threads[i] = thread_start(work, (void *)i);
        if (threads[i] < 0) {
            con_close();
            return 1;
        }
        mutex_lock(&desk);
        con_printf(18, 4 + 2 * i, TITLE, "thread %d", threads[i]);
        mutex_unlock(&desk);
    }
    while (working && !con_keyready()) {
        mutex_lock(&desk);
        con_printf(2, 17, PAPER, "%d.%d s", (clock() - began) / 1000, (clock() - began) / 100 % 10);
        mutex_unlock(&desk);
        dos_sleep(100);
    }
    if (working) {                      /* a key: do not wait for the others. The end of main is the end of all threads */
        con_close();
        return 0;
    }
    for (int i = 0; i < THREADS; i++) {
        sum += thread_join(threads[i]);
    }
    con_printf(2, 19, TITLE, "Together they found %d primes below %d. Press a key.", sum, THREADS * PART);
    con_key();
    con_close();
    return 0;
}
