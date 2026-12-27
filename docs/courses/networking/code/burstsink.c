/* BURSTSINK - waits at port 7001, reads all that comes and prints the size of every read.   BURSTSINK */
#include <stdio.h>
#include <dos.h>
#include <inet.h>

int main(void)
{
    static struct tcp t;
    char part[500];
    int count;
    int reads = 0;
    int total = 0;
    int start;
    int listener = tcp_listen(7001);

    if (listener < 0 || tcp_accept(listener, &t, -1) != 1) {
        return 1;
    }
    start = dos_millis();
    while (dos_millis() - start < 3000) {      /* three seconds: serve the connection, but read nothing */
        tcp_wait(&t, 0);
        dos_sleep(20);
    }
    while ((count = tcp_read(&t, part, sizeof(part))) > 0) {
        reads++;
        total += count;
        printf("read %d: %d bytes\n", reads, count);
    }
    printf("%d bytes in %d reads\n", total, reads);
    tcp_close(&t);
    dos_close(listener);
    return 0;
}
