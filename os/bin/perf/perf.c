/* PERF - where does the time of a program go?   PERF program [arguments] */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>
#include <thread.h>
#include <watch.h>

#define CYCLES 9                           /* behind the nine counters of the chip */
#define SOME_TIME 2000                     /* milliseconds: often enough up to 190 MHz, because a counter has 18 trits */

/* A sum may be longer than a counter. */
struct sum { int thousands; int rest; };
static struct sum sums[CYCLES + 1];
static int before[CYCLES + 1];
static int counted;
static mutex_t lock;

static void read_cycles(void) { asm("MFS A, CYC\n ST [counted], A"); }

static void look(int counts)
{
    mutex_lock(&lock);
    for (int i = 0; i <= CYCLES; i++) {
        int now;
        if (i == CYCLES) {
            read_cycles();
            now = counted;
        } else {
            now = bus_count(i - 4);
        }
        if (counts) {
            int more = now - before[i];         /* right, even when the counter has begun again */
            sums[i].thousands += more / 1000;
            sums[i].rest += more % 1000;
            sums[i].thousands += sums[i].rest / 1000;
            sums[i].rest %= 1000;
        }
        before[i] = now;
    }
    mutex_unlock(&lock);
}

static int look_again(void *unused)
{
    for (;;) {
        dos_sleep(SOME_TIME);
        look(1);
    }
    return 0;
}

static void show(const char *name, int which)
{
    char text[20];
    int thousands = sums[which].thousands;
    if (thousands >= 1000000) {
        sprintf(text, "%d,%03d,%03d,%03d", thousands / 1000000, thousands / 1000 % 1000, thousands % 1000, sums[which].rest);
    } else if (thousands >= 1000) {
        sprintf(text, "%d,%03d,%03d", thousands / 1000, thousands % 1000, sums[which].rest);
    } else if (thousands) {
        sprintf(text, "%d,%03d", thousands, sums[which].rest);
    } else {
        sprintf(text, "%d", sums[which].rest);
    }
    printf("  %-24s%16s", name, text);
}

static float value(int which) { return sums[which].thousands * 1000.0f + sums[which].rest; }

static void show_part(const char *name, int which)
{
    float all = value(CYCLES);
    show(name, which);
    printf("  %5.1f %%\n", all > 0 ? 100 * value(which) / all : 0.0f);
}

static void show_each(const char *name, int which)
{
    float instructions = value(0);
    show(name, which);
    printf("  %7.2f for 100 instructions\n", instructions > 0 ? 100 * value(which) / instructions : 0.0f);
}

int main(int argc, char **argv)
{
    char path[PATH_MAX];
    int pid;
    int code;
    int start;
    if (help_wanted(argc, argv, "PERF")) {
        return 0;
    }
    if (argc < 2) {
        printf("Usage: PERF program [arguments]\n");
        return 2;
    }
    if (!path_program(argv[1], path)) {
        fprintf(stderr, "PERF: there is no program %s\n", argv[1]);
        return 1;
    }
    if (bus_start() < 0) {
        fprintf(stderr, "PERF: another program uses the bus watcher\n");
        return 1;
    }
    start = dos_millis();
    look(0);
    pid = spawn_with(path, argv + 1, SPAWN_FOREGROUND, NULL);
    if (pid < 0) {
        fprintf(stderr, "PERF: %s: %s\n", path, strerror(pid));
        return 1;
    }
    thread_start(look_again, NULL);
    code = dos_wait(pid);
    look(1);
    bus_stop();
    start = dos_millis() - start;
    printf("\n%s  %d.%03d s, exit code %d\n", path, start / 1000, start % 1000, code);
    show("Cycles", CYCLES);
    printf("\n");
    show("Instructions", BUS_INSTRUCTIONS + 4);
    printf("  %7.2f cycles each\n", value(0) > 0 ? (value(CYCLES) - value(BUS_ASLEEP + 4)) / value(0) : 0.0f);
    show_part("Asleep", BUS_ASLEEP + 4);
    show_part("Waiting for memory", BUS_WAITS + 4);
    show_part("Bus lent to other chips", BUS_LENT + 4);
    show_each("Fetches over the bus", BUS_FETCHES + 4);
    show_each("Loads over the bus", BUS_READS + 4);
    show_each("Stores", BUS_WRITES + 4);
    show_each("Ports", BUS_PORTS + 4);
    printf("The system and other programs that ran meanwhile are in these numbers.\n");
    return code;
}
