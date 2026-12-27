/* DGFLOOD - sends numbered datagrams as fast as it can.   DGFLOOD station port count */
#include <stdio.h>
#include <stdlib.h>
#include <dos.h>

int main(int argc, char **argv)
{
    static struct netmsg out;
    int handle;
    int count;
    int i;
    int refused = 0;

    if (argc != 4) {
        printf("use: DGFLOOD station port count\n");
        return 1;
    }
    handle = dos_netopen(0);
    count = atoi(argv[3]);
    out.station = atoi(argv[1]);
    out.port = atoi(argv[2]);
    out.length = 1;
    for (i = 1; i <= count; i++) {
        out.data[0] = i;
        if (dos_netsend(handle, &out) < 0) {
            refused++;
        }
    }
    printf("sent %d datagrams, %d refused\n", count, refused);
    dos_close(handle);
    return 0;
}
