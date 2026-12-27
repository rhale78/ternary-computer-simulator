/* SINK - takes everything that comes at port 7001 and throws it away; for WATCH1. */
#include <stdio.h>
#include <inet.h>

int main(void)
{
    static struct tcp t;
    static char part[2000];
    int all = 0;
    int count;
    if (tcp_accept(tcp_listen(7001), &t, -1) == 1) {
        while ((count = tcp_read(&t, part, 2000)) > 0) {
            all += count;
        }
        tcp_close(&t);
        printf("SINK: %d bytes\n", all);
    }
    return 0;
}
