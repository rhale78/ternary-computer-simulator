/* SILENT - a customer that says nothing, and one that measures how long it has to wait.
   SILENT hold address seconds     calls the server at port 7000 and keeps the call open without a word
   SILENT probe address            calls the server and prints how many milliseconds passed from the call until its greeting came */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>
#include <inet.h>

int main(int argc, char **argv)
{
    static struct tcp t;
    static struct netmsg msg;
    char ip[4];
    char line[100];
    int start;

    start = dos_millis();
    if (argc < 3 || inet_resolve(argv[2], ip) != 0 || tcp_connect(&t, ip, 7000, 60000) != 0) {
        printf("use: SILENT hold address seconds | SILENT probe address\n");
        return 1;
    }
    if (strcmp(argv[1], "hold") == 0) {
        dos_netrecv(dos_netopen(0), &msg, 1000 * (argc > 3 ? atoi(argv[3]) : 10));      /* only a clock */
        printf("held the call for %d ms\n", dos_millis() - start);
        tcp_close(&t);
        return 0;
    }
    if (tcp_gets(&t, line, sizeof(line)) == 1) {
        printf("greeting after %d ms: %s\n", dos_millis() - start, line);
    }
    tcp_puts(&t, "QUIT\r\n");
    tcp_close(&t);
    return 0;
}
