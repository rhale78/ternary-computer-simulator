/* LOCKS.C - why programs that share something need a lock.

   Two processes add 1 to the same counter, 9,000 times each. TernDOS switches between them whenever a time
   slice is over, and that can be just after one of them has read the counter and before it has written the
   new value. Then the other one's work is overwritten and lost.

   The same race runs three times: without a lock, with interrupts switched off, and with a lock made of
   nothing but ordinary memory. Gary Peterson published that one in 1981. */

#include <stdio.h>
#include <stdlib.h>
#include <dos.h>

#define ROUNDS 9000
#define THINKING 27                     /* the longer this takes, the easier it is to be interrupted there */

struct shared {
    volatile int counter;
    volatile int want[2];               /* 1: this process wants to go in */
    volatile int turn;                  /* who has to wait when both want */
    volatile int notes[2];              /* scratch paper; without it the compiler would drop the thinking */
};

void enter(struct shared *s, int method, int me)
{
    int other = 1 - me;

    if (method == 1) {
        asm("DI");                      /* no interrupts, no switching: only the kernel should do this */
    }
    if (method == 2) {
        s->want[me] = 1;
        s->turn = other;                /* after you */
        while (s->want[other] && s->turn == other) {
            dos_yield();
        }
    }
}

void leave(struct shared *s, int method, int me)
{
    if (method == 1) {
        asm("EI");
    }
    if (method == 2) {
        s->want[me] = 0;
    }
}

/* What each of the two processes does. */
int worker(struct shared *s, int method, int me)
{
    int i;
    int value;
    int pause;

    for (i = 0; i < ROUNDS; i++) {
        enter(s, method, me);
        value = s->counter;                         /* read */
        for (pause = 0; pause < THINKING; pause++) {
            s->notes[me] = pause;                   /* think */
        }
        s->counter = value + 1;                     /* write */
        leave(s, method, me);
    }
    return 0;
}

int main(int argc, char **argv)
{
    static char *titles[3] = { "without a lock", "interrupts off", "Peterson's lock" };
    struct shared *s;
    char self[PATH_MAX];                /* where this program lies on the disk */
    char address[12];
    char method[2];
    asm(".equ __trusted, 1");           /* two processes share memory, and DI is an instruction of the kernel */
    int first;
    int second;
    int i;

    if (argc == 4) {
        /* Started by ourselves. There is no memory protection, so an address is all we need to share. */
        return worker((struct shared *)atoi(argv[1]), argv[2][0] - '0', argv[3][0] - '0');
    }

    path_program(argv[0], self);
    s = malloc(sizeof(struct shared));
    sprintf(address, "%d", (int)s);
    method[1] = 0;
    printf("Two processes count to %d together.\n\n", 2 * ROUNDS);
    for (i = 0; i < 3; i++) {
        s->counter = 0;
        s->want[0] = 0;
        s->want[1] = 0;
        s->turn = 0;
        method[0] = '0' + i;
        printf("%-16s ", titles[i]);
        fflush(stdout);
        first  = spawnl(P_NOWAIT, self, "LOCKS", address, method, "0", NULL);
        second = spawnl(P_NOWAIT, self, "LOCKS", address, method, "1", NULL);
        if (first < 0 || second < 0) {
            printf("the processes could not be started\n");
            return 1;
        }
        dos_wait(first);
        dos_wait(second);
        printf("%6d", s->counter);
        if (s->counter == 2 * ROUNDS) {
            printf("  correct\n");
        } else {
            printf("  %d additions are lost\n", 2 * ROUNDS - s->counter);
        }
    }
    printf("\nThe kernel has the same problem and the same cure: see System in the web page.\n");
    return 0;
}
