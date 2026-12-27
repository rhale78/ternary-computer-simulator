/* HEAR1 - waits for postcards (UDP) at port 4000 and answers each one, until somebody sends "stop". */
#include <stdio.h>
#include <string.h>
#include <inet.h>

int main(void)
{
    char ip[4];
    char text[16];
    char card[INET_BLOCK + 1];
    int port;
    int count;
    int handle = udp_open(4000);
    if (handle < 0) {
        printf("%s\n", inet_error(handle));
        return 1;
    }
    do {
        count = udp_receive(handle, ip, &port, card, INET_BLOCK, -1);
        if (count < 0) {
            break;
        }
        card[count] = 0;
        printf("from %s, port %d: %s\n", inet_text(ip, text), port, card);
        udp_send(handle, ip, port, "got it", 6);
    } while (strcmp(card, "stop") != 0);
    udp_close(handle);
    return 0;
}
