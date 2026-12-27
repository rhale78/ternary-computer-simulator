/* WATCH1 - sends 40 pieces and shows what TCP knows about the way there.   WATCH1 address */
#include <stdio.h>
#include <dos.h>
#include <inet.h>

int main(int argc, char **argv)
{
    static struct tcp t;
    static char piece[1000];
    char ip[4];
    int start;
    int error = argc != 2 ? INET_NONAME : inet_resolve(argv[1], ip);
    if (error == 0) {
        error = tcp_connect(&t, ip, 7001, 5000);
    }
    if (error) {
        printf("%s\n", inet_error(error));
        return 1;
    }
    printf("a struct tcp has %d trytes\n", sizeof(struct tcp));
    printf("  piece  congestion  window  on its way  round trip  segments  repeated\n");
    start = dos_millis();
    for (int i = 1; i <= 40; i++) {
        tcp_write(&t, piece, 1000);
        if (i <= 6 || i % 10 == 0) {
            printf("%7d %11d %7d %11d %8d ms %9d %9d\n", i, t.congestion, t.window, t.next - t.acked, t.round_trip, t.segments, t.repeats);
        }
    }
    tcp_close(&t);
    printf("40000 bytes in %d ms\n", dos_millis() - start);
    return 0;
}
