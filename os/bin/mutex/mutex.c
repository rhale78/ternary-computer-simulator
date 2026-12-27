/* MUTEX - lists the mutexes that programs share by name, and unlocks one whose program has ended. */
#include <stdio.h>
#include <string.h>
#include <dos.h>
#include <thread.h>

static int unlock(const char *name)
{
    struct mutexinfo m;
    for (int i = 0; mutex_info(i, &m) > 0; i++) {
        if (stricmp(m.name, name) == 0) {
            int handle = mutex_open(name, 0);
            int result = handle < 0 ? handle : mutex_give(handle);
            if (result == 0) {
                printf("%s is unlocked\n", m.name);
            } else if (m.owner == 0) {
                printf("%s is not locked\n", m.name);
                return 0;
            } else if (result == E_DENIED) {
                fprintf(stderr, "Program or thread %d has %s and still runs. PS shows it, KILL ends a program\n", m.owner, m.name);
            } else {
                fprintf(stderr, "MUTEX: %s\n", strerror(result));
            }
            return result != 0;
        }
    }
    fprintf(stderr, "There is no mutex called %s\n", name);
    return 1;
}

static void list(void)
{
    struct mutexinfo m;
    int i;
    for (i = 0; mutex_info(i, &m) > 0; i++) {
        char state[41];
        if (i == 0) {
            printf("Name             State                           Open  Waiting  Stays\n");
        }
        if (m.owner > 0) {
            sprintf(state, "locked by %d", m.owner);
        } else {
            strcpy(state, m.owner ? "locked, its program has ended" : "free");
        }
        printf("%-16s %-30s %5d %8d  %s\n", m.name, state, m.opened, m.waiting, m.stays ? "yes" : "no");
    }
    if (i == 0) {
        printf("No program has a mutex with a name\n");
    }
}

int main(int argc, char **argv)
{
    if (help_wanted(argc, argv, "MUTEX")) {
        return 0;
    }
    if (argc == 1) {
        list();
        return 0;
    }
    if (argc == 3 && stricmp(argv[1], "/U") == 0) {
        return unlock(argv[2]);
    }
    fprintf(stderr, "MUTEX lists them, MUTEX /U name unlocks one\n");
    return 1;
}
