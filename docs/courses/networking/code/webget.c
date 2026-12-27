/* WEBGET - asks a web server for a page and prints the answer as it comes, with its head.
   WEBGET address path [method]       the method is GET (the default) or HEAD */
#include <stdio.h>
#include <string.h>
#include <inet.h>

int main(int argc, char **argv)
{
    static struct tcp t;
    char ip[4];
    char part[500];
    char request[300];
    int count;
    int total = 0;
    int error = argc < 3 ? INET_NONAME : inet_resolve(argv[1], ip);

    if (error == 0) {
        error = tcp_connect(&t, ip, 80, 10000);
    }
    if (error) {
        printf("%s\n", inet_error(error));
        return 1;
    }
    snprintf(request, sizeof(request), "%s %s HTTP/1.0\r\nHost: %s\r\n\r\n", argc > 3 ? argv[3] : "GET", argv[2], argv[1]);
    tcp_puts(&t, request);
    while ((count = tcp_read(&t, part, sizeof(part))) > 0) {
        printf("%.*s", count, part);
        total += count;
    }
    printf("\n[%d bytes came back]\n", total);
    tcp_close(&t);
    return 0;
}
