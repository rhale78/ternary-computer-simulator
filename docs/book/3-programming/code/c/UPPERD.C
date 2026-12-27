/* UPPERD - a server: sends every line back in capital letters. An empty line ends the conversation.   UPPERD times */
#include <stdio.h>
#include <stdlib.h>
#include <ctype.h>
#include <dos.h>
#include <inet.h>

int main(int argc, char **argv)
{
    static struct tcp t;
    char line[200];
    char text[16];
    int times = argc > 1 ? atoi(argv[1]) : 1;
    int listener = tcp_listen(7000);
    if (listener < 0) {
        printf("%s\n", inet_error(listener));
        return 1;
    }
    while (times-- > 0 && tcp_accept(listener, &t, -1) == 1) {
        printf("%s has called from port %d\n", inet_text(t.ip, text), t.port);
        while (tcp_gets(&t, line, 200) == 1 && *line) {
            for (int i = 0; line[i]; i++) {
                line[i] = toupper(line[i]);
            }
            tcp_puts(&t, line);
            tcp_puts(&t, "\r\n");
        }
        tcp_close(&t);
    }
    dos_close(listener);
    return 0;
}
