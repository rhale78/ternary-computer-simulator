/* DGECHO - waits at port 100 and sends every datagram back with the letters in capitals.
   "stop" ends it.   DGECHO */
#include <stdio.h>
#include <ctype.h>
#include <string.h>
#include <dos.h>

int main(void)
{
    static struct netmsg in;
    static struct netmsg out;
    static char text[NET_DATA + 1];     /* a full datagram, and the 0 that ends a text */
    int handle = dos_netopen(100);
    int i;
    int stop = 0;

    if (handle < 0) {
        printf("cannot open port 100\n");
        return 1;
    }
    printf("waiting at port 100\n");
    while (!stop) {
        if (dos_netrecv(handle, &in, 60000) != 1) {
            continue;
        }
        memcpy(text, in.data, in.length);
        text[in.length] = 0;
        printf("from station %d, port %d: %s\n", in.station, in.port, text);
        out.station = in.station;
        out.port = in.port;
        out.length = in.length;
        for (i = 0; i < in.length; i++) {
            out.data[i] = toupper(in.data[i]);
        }
        dos_netsend(handle, &out);
        stop = strcmp(text, "stop") == 0;
    }
    dos_close(handle);
    return 0;
}
