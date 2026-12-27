/* RACE.C - two threads, one counter, and additions that get lost.

   counter++ looks like one step, but it is three instructions: load the counter into a register, add 1, store the
   register. When the timer interrupt comes after the load and before the store, the other thread gets the processor
   and counts on for a whole time slice. Then the first one goes on and overwrites all that with its old number plus 1.

   Where the interrupts fall is up to the clock, so each run loses another number. There is one catch: a loop that always
   takes the same number of cycles can run in step with the timer. Then every interrupt falls on the same instruction,
   and if that is a harmless one, nothing is ever lost and the program looks correct. Such a mistake shows up years later,
   on another computer. So each thread stumbles now and then, for a time that nobody can foresee.

   With a mutex only one thread at a time can be between load and store. That takes much longer for each addition, so the
   second race does fewer of them. It lasts even longer than the first, and has as many interrupts to survive. */

#include <stdio.h>
#include <stdlib.h>
#include <time.h>
#include <thread.h>

int rounds;                             /* how often each thread adds 1 */
volatile int counter;                   /* volatile: really load and store it every time */
mutex_t door;

int count(void *nothing)
{
    int chance = clock();
    for (int i = 0; i < rounds; i++) {
        counter++;
        if (i % 729 == 0) {
            chance = (chance * 61 + 17) % 100;
            for (volatile int stumble = abs(chance); stumble > 0; stumble--) {
            }
        }
    }
    return 0;
}

int count_with_mutex(void *nothing)
{
    for (int i = 0; i < rounds; i++) {
        mutex_lock(&door);
        counter++;
        mutex_unlock(&door);
    }
    return 0;
}

/* Lets two threads do the same work at the same time, and compares. */
void race(char *title, int additions, int (*work)(void *))
{
    printf("%-15s %7d additions, ", title, 2 * additions);
    fflush(stdout);
    rounds = additions;
    counter = 0;
    int began = clock();
    int first = thread_start(work, NULL);
    int second = thread_start(work, NULL);
    if (first < 0 || second < 0) {
        printf("the threads could not be started\n");
        exit(1);
    }
    thread_join(first);
    thread_join(second);
    printf("counter %7d, %d ms: ", counter, clock() - began);
    if (counter == 2 * rounds) {
        printf("correct\n");
    } else {
        printf("%d lost\n", 2 * rounds - counter);
    }
}

int main(void)
{
    printf("Two threads add 1 to the same counter.\n\n");
    race("without a mutex", 500000, count);
    race("with a mutex", 50000, count_with_mutex);
    return 0;
}
