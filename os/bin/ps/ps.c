/* PS - lists the running programs, and the threads of those that have more than one. */
#include <stdio.h>
#include <string.h>
#include <dos.h>
#include <thread.h>

#define MOST 27                            /* lines in the table of the kernel */

static struct threadinfo threads[MOST];
static int still[MOST];                    /* its program can never go on */
static int count;

static char *state_name(int state)
{
    switch (state) {
    case PROC_READY:    return "ready";
    case PROC_RUNNING:  return "running";
    case PROC_SLEEPING: return "sleeping";
    case PROC_WAITING:  return "waiting";
    case PROC_ENDED:    return "ended";
    }
    return "?";
}

static struct threadinfo *find(int number)
{
    for (int i = 0; i < count; i++) {
        if (threads[i].thread == number) {
            return &threads[i];
        }
    }
    return NULL;
}

static char *shared_name(int address)
{
    static struct mutexinfo m;
    for (int i = 0; mutex_info(i, &m) > 0; i++) {
        if (m.address == address) {
            return m.name;
        }
    }
    return "";
}

/* What a thread does, or what it waits for when the kernel knows that. At most 27 characters, 40 with a long name */
static void describe(struct threadinfo *t, char *text)
{
    switch (t->waits) {
    case WAITS_MUTEX:     sprintf(text, t->holder ? "waits for mutex of %d" : "waits for mutex", t->holder); break;
    case WAITS_SEMAPHORE: strcpy(text, "waits for semaphore"); break;
    case WAITS_CONDITION: strcpy(text, "waits for condition"); break;
    case WAITS_THREAD:    sprintf(text, "waits for the end of %d", t->holder); break;
    case WAITS_OTHERS:    strcpy(text, "waits for the others to end"); break;
    case WAITS_SHARED:    sprintf(text, t->holder ? "mutex %s of %d" : "mutex %s", shared_name(t->address), t->holder); break;
    default:              strcpy(text, state_name(t->state));
    }
}

/* Follows who waits for whom. When that leads back to the first one, none of them will ever go on. */
static int in_circle(struct threadinfo *first)
{
    struct threadinfo *t = first;
    for (int steps = 0; t && t->holder && steps < count; steps++) {
        t = find(t->holder);
        if (t == first) {
            return 1;
        }
    }
    return 0;
}

static void show_threads(int program)
{
    int others = 0;
    int stuck = 0;
    int all = 0;
    for (int i = 0; i < count; i++) {
        others += threads[i].program == program && (threads[i].thread != program || still[i] || threads[i].waits == WAITS_SHARED);
        all += threads[i].program == program && still[i];
    }
    if (others == 0) {
        return;
    }
    for (int i = 0; i < count; i++) {
        struct threadinfo *t = &threads[i];
        if (t->program == program && (t->thread != program || t->waits)) {
            char text[41];
            describe(t, text);
            printf("%5d   %-11s %-27s %7d.%02d\n", t->thread, t->thread == program ? "main thread" : "thread", text,
                   t->ticks / 100, t->ticks % 100);
        }
        stuck += t->program == program && in_circle(t);
    }
    if (stuck) {
        printf("      Deadlock:");
        for (int i = 0; i < count; i++) {
            struct threadinfo *t = &threads[i];
            if (t->program == program && in_circle(t)) {
                printf(" %d waits for %d%c", t->thread, t->holder, --stuck ? ',' : '.');
            }
        }
        printf(" None of them can go on.\n");
    } else if (all) {
        printf("      Deadlock: all threads wait, and nobody is left to wake them.\n");
    }
}

int main(int argc, char **argv)
{
    struct procinfo p;
    if (help_wanted(argc, argv, "PS")) {
        return 0;
    }
    while (count < MOST) {
        int found = thread_info(count, &threads[count]);
        if (found <= 0) {
            break;
        }
        still[count++] = found == 2;
    }
    printf("  Pid Parent Screen State      Address     Size   CPU time  Name\n");
    for (int i = 0; dos_procinfo(i, &p) > 0; i++) {
        /* A tick is a hundredth of a second. */
        printf("%5d %6d %6d %-9s %8d %8d %7d.%02d  %s\n", p.pid, p.parent, p.console + 1, state_name(p.state),
               p.base, p.size, p.ticks / 100, p.ticks % 100, p.name);
        show_threads(p.pid);
    }
    return 0;
}
