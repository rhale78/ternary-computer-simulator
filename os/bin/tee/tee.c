/* TEE - passes on what it reads and writes it into files, too.   command | TEE name [name ...] [/A] */
#include <stdio.h>
#include <tools.h>

#define ROOM 729
#define MOST 9

int main(int argc, char **argv)
{
    static char buffer[ROOM];
    int handles[MOST];
    char *names[MOST];
    int count = 0;
    int failed = 0;
    int length;
    if (help_wanted(argc, argv, "TEE")) {
        return 0;
    }
    if (tool_switches(argc, argv, "A", "TEE") < 0) {
        return 2;
    }
    for (int i = 1; i < argc; i++) {
        if (argv[i] == NULL) {
            continue;
        }
        if (count == MOST) {
            fprintf(stderr, "TEE writes at most %d files\n", MOST);
            return 2;
        }
        names[count] = argv[i];
        handles[count] = dos_open(argv[i], tool_has('A') ? O_APPEND : O_CREATE);
        if (handles[count] < 0) {
            tool_error(argv[i], handles[count]);
            failed = 1;
        } else {
            count++;
        }
    }
    if (count == 0) {
        if (!failed) {
            fprintf(stderr, "TEE needs the name of a file:  command | TEE name    Try HELP TEE\n");
        }
        return 2;
    }
    while ((length = dos_read(0, buffer, ROOM)) > 0) {
        int listening = 0;
        for (int i = 0; i < count; i++) {
            int result = handles[i] < 0 ? 0 : dos_write(handles[i], buffer, length);
            if (handles[i] >= 0 && result < length) {
                tool_error(names[i], result < 0 ? result : E_DISKFULL);
                dos_discard(handles[i]);   /* the others and the screen still get everything */
                handles[i] = -1;
                failed = 1;
            }
            listening += handles[i] >= 0;
        }
        /* The next program in the pipe may have seen enough. The files are for later. */
        if (dos_write(1, buffer, length) < length && listening == 0) {
            break;
        }
    }
    for (int i = 0; i < count; i++) {
        int result = handles[i] < 0 ? 0 : dos_close(handles[i]);
        if (result < 0) {
            tool_error(names[i], result);
            failed = 1;
        }
    }
    return failed;
}
