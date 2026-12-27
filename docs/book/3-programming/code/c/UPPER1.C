/* UPPER1 - calls UPPERD and shows how the state of the connection changes.   UPPER1 address words ... */
#include <stdio.h>
#include <inet.h>

int main(int argc, char **argv)
{
    static struct tcp t;
    char ip[4];
    char line[200];
    int error = argc < 2 ? INET_NONAME : inet_resolve(argv[1], ip);
    if (error == 0) {
        error = tcp_connect(&t, ip, 7000, 5000);
    }
    if (error) {
        printf("%s\n", inet_error(error));
        return 1;
    }
    printf("%s\n", tcp_state(t.state));
    for (int i = 2; i < argc; i++) {
        tcp_puts(&t, argv[i]);
        tcp_puts(&t, "\r\n");
        tcp_gets(&t, line, 200);
        printf("%s -> %s\n", argv[i], line);
    }
    tcp_puts(&t, "\r\n");
    tcp_end(&t);
    printf("%s\n", tcp_state(t.state));
    while (tcp_wait(&t, 1000) == 0) {
    }
    printf("%s\n", tcp_state(t.state));
    tcp_close(&t);
    return 0;
}
