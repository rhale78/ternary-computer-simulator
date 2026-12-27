/* DGCOUNT - opens port 100, does not look at it for a number of seconds, then reads what is there.
   DGCOUNT seconds */
#include <stdio.h>
#include <stdlib.h>
#include <dos.h>

int main(int argc, char **argv)
{
    static struct netmsg in;
    int handle = dos_netopen(100);
    int pause = dos_netopen(0);
    int seconds = argc > 1 ? atoi(argv[1]) : 5;
    int total = 0;
    int first = 0;
    int last = 0;

    printf("not looking for %d seconds\n", seconds);
    dos_netrecv(pause, &in, seconds * 1000);      /* nobody sends to this port: it is only a clock */
    while (dos_netrecv(handle, &in, 300) == 1) {
        total++;
        if (total == 1) {
            first = in.data[0];
        }
        last = in.data[0];
    }
    printf("%d datagrams were waiting: the first was number %d, the last number %d\n", total, first, last);
    dos_close(handle);
    return 0;
}
