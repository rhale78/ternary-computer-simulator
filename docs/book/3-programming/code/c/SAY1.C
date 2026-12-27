/* SAY1 - sends one postcard (UDP) and waits for an answer.   SAY1 address port words */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <inet.h>

int main(int argc, char **argv)
{
    char ip[4];
    char answer[INET_BLOCK + 1];
    int port;
    int count;
    int handle = udp_open(0);
    if (argc != 4 || handle < 0 || inet_resolve(argv[1], ip) != 0) {
        printf("SAY1 address port words\n");
        return 1;
    }
    count = udp_send(handle, ip, atoi(argv[2]), argv[3], strlen(argv[3]));
    if (count >= 0) {
        count = udp_receive(handle, ip, &port, answer, INET_BLOCK, 3000);
    }
    if (count < 0) {
        printf("%s\n", inet_error(count));
        return 1;
    }
    answer[count] = 0;
    printf("the answer: %s\n", answer);
    return 0;
}
