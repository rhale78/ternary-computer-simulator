/* PHILO.C - five philosophers at a round table. Each has a plate, and between two plates lies one fork. To eat, a philosopher
   needs both forks beside the plate. Edsger Dijkstra gave this exercise to his students in 1965; the philosophers came later,
   from Tony Hoare.

   PHILO        everybody takes the left fork first. Sooner or later all five hold a left fork and wait for the right
                one, which the neighbour holds and will not give back. Nobody ever eats again: a deadlock.
   PHILO SAFE   the forks have numbers, and everybody takes the one with the lower number first. For four of them that is
                the left one, for the last the right one. So the five can never all wait in a circle.

   Every philosopher is a thread and every fork a mutex. Any key ends main, and with it the program and all its threads.
   While they are stuck, look at the view "Operating system" of the simulator, or press Alt+F2 and type PS. */

#include <string.h>
#include <conio.h>
#include <dos.h>
#include <time.h>
#include <thread.h>

#define SEATS 5

#define PAPER ATTR(WHITE, DARKGREEN)
#define TITLE ATTR(YELLOW, DARKGREEN)

char *names[SEATS] = { "Plato", "Hypatia", "Kant", "Arendt", "Confucius" };
mutex_t forks[SEATS];                   /* fork i lies to the left of philosopher i, and to the right of i - 1 */
mutex_t desk;                           /* for the screen and the variables below */
int meals[SEATS];
int last_change;                        /* when somebody did something */
int safe;

/* One line for each philosopher. */
void show(int seat, char *what, int attr)
{
    mutex_lock(&desk);
    con_printf(2, 5 + 2 * seat, PAPER, "%-10s thread %-4d", names[seat], thread_self());
    con_field(26, 5 + 2 * seat, 36, what, attr);
    con_printf(64, 5 + 2 * seat, PAPER, "%4d meals", meals[seat]);
    last_change = clock();
    mutex_unlock(&desk);
}

/* Up to twice this time, by chance. The remainder of a random number can be negative. */
void pause(int average)
{
    dos_sleep(average + dos_random() % average);
}

int philosopher(void *own)
{
    int seat = (int)own;
    int first = seat;                               /* the left fork */
    int second = (seat + 1) % SEATS;                /* the right one */
    if (safe && first > second) {
        first = second;
        second = seat;
    }
    for (;;) {
        show(seat, "thinks", PAPER);
        pause(300);
        show(seat, "is hungry", TITLE);
        mutex_lock(&forks[first]);
        show(seat, first == seat ? "has the left fork, wants the right" : "has the right fork, wants the left", ATTR(BLACK, YELLOW));
        dos_sleep(200);                             /* reaches for the other one */
        mutex_lock(&forks[second]);
        meals[seat]++;
        show(seat, "eats", ATTR(BLACK, LIGHTGREEN));
        pause(150);
        mutex_unlock(&forks[second]);
        mutex_unlock(&forks[first]);
    }
}

int main(int argc, char **argv)
{
    safe = argc > 1 && stricmp(argv[1], "SAFE") == 0;
    if (con_open() < 0) {
        return 1;
    }
    dos_breakmode(0);                   /* Ctrl+C is a key like the others, so that the screen gets cleaned up */
    con_cursor(0, 0, CURSOR_HIDDEN);
    con_fill(0, 0, con.cols, con.rows, ' ', PAPER);
    con_text(2, 1, "Five philosophers, five forks", TITLE);
    con_text(2, 2, safe ? "The fork with the lower number first." : "The left fork first.", PAPER);
    con_text(2, 23, safe ? "Ctrl+C or any other key ends." : "Ctrl+C or any other key ends. PHILO SAFE goes on for ever.", PAPER);
    last_change = clock();
    for (int i = 0; i < SEATS; i++) {
        if (thread_start(philosopher, (void *)i) < 0) {
            con_close();
            return 1;
        }
    }
    while (!con_keyready()) {           /* the main thread only watches */
        dos_sleep(200);
        mutex_lock(&desk);
        int quiet = clock() - last_change;
        con_field(2, 17, 70, quiet < 2000 ? "" : "Nobody moves any more. Everybody has one fork and waits for the other.", TITLE);
        con_field(2, 18, 70, quiet < 2000 ? "" : "This is a deadlock.", TITLE);
        mutex_unlock(&desk);
    }
    con_key();
    con_close();
    return 0;                           /* the philosophers are not asked */
}
