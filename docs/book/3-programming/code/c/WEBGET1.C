/* WEBGET1 - gets a page from a web server and shows it with its head.   WEBGET1 address path */
#include <stdio.h>
#include <inet.h>

int main(int argc, char **argv)
{
    static struct tcp t;
    char ip[4];
    char part[500];
    char request[300];
    int count;
    int error = argc != 3 ? INET_NONAME : inet_resolve(argv[1], ip);
    if (error == 0) {
        error = tcp_connect(&t, ip, 80, 10000);
    }
    if (error) {
        printf("%s\n", inet_error(error));
        return 1;
    }
    snprintf(request, 300, "GET %s HTTP/1.0\r\nHost: %s\r\n\r\n", argv[2], argv[1]);
    tcp_puts(&t, request);
    while ((count = tcp_read(&t, part, 500)) > 0) {
        printf("%.*s", count, part);
    }
    if (count < 0) {
        printf("\n%s\n", inet_error(count));
    }
    tcp_close(&t);
    return 0;
}
