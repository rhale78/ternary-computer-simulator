/* check.c - LINK TEST and LINK ECHO. */
#include "link.h"

#define COUNT 729

static char sent[COUNT];
static char back[COUNT];

/* Sends all of it as fast as the wire takes it, and collects what comes back. The queue of the kernel holds all of it. */
static int go_round(int *duration)
{
    int in = 0;
    int start = now();
    line_send(sent, COUNT);
    *duration = 0;
    line_wanted = COUNT;
    while (in < COUNT) {
        int tryte = line_get(PATIENT / 2);
        if (tryte == SILENT) {
            break;
        }
        if (tryte != DAMAGED) {            /* the errors are counted later */
            back[in++] = tryte;
            *duration = now() - start;
        }
    }
    return in;
}

/* After a lost tryte everything is one place further on, so a few places ahead are tried as well. */
static void compare(int count, int *lost, int *wrong)
{
    int i = 0;
    *lost = 0;
    *wrong = 0;
    for (int k = 0; k < count && i < COUNT; k++, i++) {
        int ahead = 0;
        while (ahead < 27 && i + ahead < COUNT && sent[i + ahead] != back[k]) {
            ahead++;
        }
        if (ahead == 27 || i + ahead == COUNT) {
            (*wrong)++;
        } else {
            *lost += ahead;
            i += ahead;
        }
    }
    *lost += COUNT - i;
}

static int find_echo(void)
{
    int number;
    int word;
    for (int i = 0; i < 3; i++) {
        line_say(SAY_HELLO, i);
        word = line_hear(&number, 100);
        if (word == SAY_HELLO) {
            return 1;
        }
        if (word == CANCELLED) {
            return 0;
        }
    }
    fprintf(stderr, "Nobody answers. Type LINK ECHO on the other computer.\n");
    return 0;
}

int link_test(int in_chip)
{
    int cable = in_chip ? LOOPBACK : line_cable();
    int seed = now();
    int count;
    int duration;
    int lost;
    int wrong;
    struct serialinfo first;
    struct serialinfo info;
    if (cable == UNPLUGGED) {
        fprintf(stderr, "Nothing is plugged into the serial socket. Choose the loopback plug or the cable in the settings\n"
                        "of the web page. LINK TEST CHIP tests the chip without the socket.\n");
        return 1;
    }
    if (!line_open(in_chip) || cable == CONNECTED && !find_echo()) {
        return 1;
    }
    for (int i = 0; i < COUNT; i++) {
        seed = seed * 1093 + 547;
        sent[i] = seed >> 9;
    }
    printf("Sending %d trytes %s\n", COUNT, in_chip ? "round inside the chip" :
           cable == LOOPBACK ? "through the loopback plug" : "to the other computer and back");
    line_flush();
    dos_serialinfo(&first);
    count = go_round(&duration);
    dos_serialinfo(&info);
    compare(count, &lost, &wrong);
    printf("%d came back, %d wrong, %d lost\nThe chip counted %d damaged and %d lost trytes\n",
           count, wrong, lost, info.damaged - first.damaged, info.lost - first.lost);
    if (count > 0 && duration > 0) {
        printf("%d trytes per second; the wire can carry %d\n", __in(PORT_CLOCK) * count / (duration / 1000 + 1),
               __in(PORT_CLOCK) * 1000 / (FRAME * USUAL_RATE));
    }
    return wrong || lost ? 1 : 0;
}

int link_echo(void)
{
    int total = 0;
    if (!line_ready("ECHO") || !line_open(0)) {
        return 1;
    }
    printf("Whatever arrives goes back. Esc ends.\n");
    while (1) {
        int tryte;
        line_wanted = COUNT / 9;
        tryte = line_get(SECOND / 10);
        if (tryte == SILENT) {
            if (cancelled()) {
                break;
            }
        } else if (tryte != DAMAGED) {
            line_put(tryte);               /* they go out together, before the next look at the line */
            total++;
        }
    }
    printf("%d trytes went back\n", total);
    return 0;
}
