/* UDPSAY - sends one UDP datagram and waits three seconds for an answer.   UDPSAY address port text */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <inet.h>

int main(int argc, char **argv)
{
    char ip[4];
    char from[4];
    char answer[INET_BLOCK + 1];
    char text[16];
    int port;
    int count;
    int error = argc != 4 ? INET_NONAME : inet_resolve(argv[1], ip);
    int handle;

    if (error) {
        printf("use: UDPSAY address port text\n");
        return 1;
    }
    handle = udp_open(0);
    if (udp_send(handle, ip, atoi(argv[2]), argv[3], strlen(argv[3])) < 0) {
        printf("could not send\n");
        return 1;
    }
    count = udp_receive(handle, from, &port, answer, INET_BLOCK, 3000);
    if (count >= 0) {
        answer[count] = 0;
        printf("answer from %s, port %d: %s\n", inet_text(from, text), port, answer);
    } else {
        printf("%s\n", inet_error(count));
    }
    udp_close(handle);
    return 0;
}
