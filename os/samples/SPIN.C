/* SPIN.C - the simplest lock there is: one word, and one instruction that exchanges it.

   door is 0 when nobody is inside and 1 when somebody is. Who wants to go in must do two things: look whether it is 0, and
   make it 1. In two steps that goes wrong. The timer can strike in between, and then two threads have both seen the 0 and
   both go in. A thread that looks first and writes then needs a lock for its lock.

   SWP A, [X] does both at once: it puts A into the word and gives back what was there. The compiler makes it from
   __swap(&door, 1). Everybody writes a 1, but only one of them gets the 0 back, and that one is inside. The others have
   changed nothing, for the door was 1 already, and try again. They run in circles before the door, so this is called a
   spin lock.

   With one processor that is a waste: while a thread spins, the one inside cannot go on, and so the door cannot open. The
   third race is polite: who finds the door closed lets others run first. A mutex goes further. Its threads sleep, and the
   kernel wakes the right one. On a computer with several processors a short spin is often the best way of all. */

#include <stdio.h>
#include <stdlib.h>
#include <time.h>
#include <thread.h>

#define ROUNDS   18000                  /* how often each thread adds 1 */
#define THINKING 13                     /* the longer this takes, the more often the timer strikes there */

enum { TWO_STEPS, EXCHANGE, POLITE };

volatile int door;                      /* 0 open, 1 somebody is inside */
volatile int counter;                   /* what the door guards */
volatile int in_vain;                   /* how often somebody stood before a closed door */

void think(void)
{
    for (volatile int i = THINKING; i > 0; i--) {
    }
}

void enter(int how)
{
    if (how == TWO_STEPS) {
        while (door != 0) {
        }
        think();
        door = 1;                       /* wrong: it may be 1 again by now, also without the thinking, only not so often */
        return;
    }
    while (__swap(&door, 1) != 0) {
        in_vain++;                      /* two threads may lose one of these; it is only a rough number */
        if (how == POLITE) {
            thread_yield();
        }
    }
}

void leave(void)
{
    door = 0;                           /* one store is one step, so this needs no exchange */
}

int work(void *how)
{
    for (int i = 0; i < ROUNDS; i++) {
        enter((int)how);
        int value = counter;            /* counter++, but slowly */
        think();
        counter = value + 1;
        leave();
    }
    return 0;
}

/* Two threads add to the counter at the same time. */
void race(char *title, int how)
{
    printf("%-19s ", title);
    fflush(stdout);
    door = 0;
    counter = 0;
    in_vain = 0;
    int began = clock();
    int first = thread_start(work, (void *)how);
    int second = thread_start(work, (void *)how);
    if (first < 0 || second < 0) {
        printf("the threads could not be started\n");
        exit(1);
    }
    thread_join(first);
    thread_join(second);
    int ms = clock() - began;
    printf("counter %6d, %4d ms", counter, ms);
    if (how != TWO_STEPS) {
        printf(", %6d times in vain", in_vain);
    }
    if (counter == 2 * ROUNDS) {
        printf(": correct\n");
    } else {
        printf(": %d lost\n", 2 * ROUNDS - counter);
    }
}

int main(void)
{
    printf("Two threads add 1 to the same counter, %d times together.\n\n", 2 * ROUNDS);
    race("look, then close", TWO_STEPS);
    race("exchange", EXCHANGE);
    race("exchange and yield", POLITE);
    return 0;
}
