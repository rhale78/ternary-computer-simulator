/* TCPCALL - calls a server, sends the given lines one after the other and prints every line that comes back.
   TCPCALL address port line [line ...]   A + in a line is sent as a blank: SET+color+blue. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <inet.h>

int main(int argc, char **argv)
{
    static struct tcp t;
    char ip[4];
    char line[200];
    int i;
    int j;
    int error;

    if (argc < 3) {
        printf("use: TCPCALL address port line ...\n");
        return 1;
    }
    error = inet_resolve(argv[1], ip);
    if (error == 0) {
        error = tcp_connect(&t, ip, atoi(argv[2]), 10000);
    }
    if (error) {
        printf("%s\n", inet_error(error));
        return 1;
    }
    printf("[%s]\n", tcp_state(t.state));
    if (tcp_gets(&t, line, sizeof(line)) == 1) {
        printf("< %s\n", line);
    }
    for (i = 3; i < argc; i++) {
        for (j = 0; argv[i][j] != 0; j++) {
            if (argv[i][j] == '+') {
                argv[i][j] = ' ';
            }
        }
        printf("> %s\n", argv[i]);
        tcp_puts(&t, argv[i]);
        tcp_puts(&t, "\r\n");
        while (tcp_gets(&t, line, sizeof(line)) == 1) {
            printf("< %s\n", line);
            if (strcmp(argv[i], "LIST") != 0 || strcmp(line, ".") == 0) {
                break;
            }
        }
    }
    tcp_close(&t);
    printf("[%s]\n", tcp_state(t.state));
    return 0;
}
