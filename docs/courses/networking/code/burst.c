/* BURST - shows that TCP has no messages.
   BURST serve              waits at port 7001, writes "one", "two" and "three" with three calls, and ends
   BURST read address       connects, and prints the size of everything that one call of tcp_read brings
   BURST send address [n]   connects, writes n pieces of 10 bytes (default 20), with a number in each, and ends */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>
#include <inet.h>

int main(int argc, char **argv)
{
    static struct tcp t;
    char ip[4];
    char part[100];
    int count;
    int listener;
    int i;
    int reads = 0;
    int pieces = argc > 3 ? atoi(argv[3]) : 20;

    if (argc == 2 && strcmp(argv[1], "serve") == 0) {
        listener = tcp_listen(7001);
        if (listener < 0 || tcp_accept(listener, &t, -1) != 1) {
            return 1;
        }
        if (strcmp(argv[1], "serve") == 0) {
            tcp_write(&t, "one\r\n", 5);
            tcp_write(&t, "two\r\n", 5);
            tcp_write(&t, "three\r\n", 7);
        }
        tcp_close(&t);
        dos_close(listener);
        return 0;
    }
    if (argc >= 3 && inet_resolve(argv[2], ip) == 0 && tcp_connect(&t, ip, 7001, 10000) == 0) {
        if (strcmp(argv[1], "send") == 0) {
            for (i = 0; i < pieces; i++) {
                snprintf(part, sizeof(part), "piece %02d\r\n", i % 100);
                tcp_write(&t, part, 10);
            }
            tcp_close(&t);
            printf("wrote %d pieces of 10 bytes\n", pieces);
            return 0;
        }
        while ((count = tcp_read(&t, part, sizeof(part))) > 0) {
            reads++;
            printf("read %d: %d bytes\n", reads, count);
        }
        tcp_close(&t);
        return 0;
    }
    printf("use: BURST serve | BURST read address | BURST send address\n");
    return 1;
}
