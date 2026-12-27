/* DGSAY - sends one datagram and waits one second for the answer.   DGSAY station port text */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>

int main(int argc, char **argv)
{
    static struct netmsg out;
    static struct netmsg in;
    static char text[NET_DATA + 1];     /* a full datagram, and the 0 that ends a text */
    int handle;

    if (argc != 4) {
        printf("use: DGSAY station port text\n");
        return 1;
    }
    handle = dos_netopen(0);
    if (handle < 0) {
        printf("no free port\n");
        return 1;
    }
    out.station = atoi(argv[1]);
    out.port = atoi(argv[2]);
    out.length = strlen(argv[3]);
    if (out.length > NET_DATA) {
        printf("at most %d letters fit into a datagram\n", NET_DATA);
        return 1;
    }
    memcpy(out.data, argv[3], out.length);
    if (dos_netsend(handle, &out) < 0) {
        printf("could not send\n");
        return 1;
    }
    if (dos_netrecv(handle, &in, 1000) == 1) {
        memcpy(text, in.data, in.length);
        text[in.length] = 0;
        printf("answer from station %d, port %d, %d trytes: %s\n", in.station, in.port, in.length, text);
    } else {
        printf("no answer\n");
    }
    dos_close(handle);
    return 0;
}
