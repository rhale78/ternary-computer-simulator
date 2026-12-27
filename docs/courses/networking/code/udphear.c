/* UDPHEAR - waits for UDP datagrams at port 4000, shows them and answers "got it". "stop" ends it.   UDPHEAR */
#include <stdio.h>
#include <string.h>
#include <dos.h>
#include <inet.h>

int main(void)
{
    char ip[4];
    char text[16];
    char card[INET_BLOCK + 1];
    int port;
    int count;
    int stop = 0;
    int handle = udp_open(4000);

    if (handle < 0) {
        printf("%s\n", inet_error(handle));
        return 1;
    }
    printf("waiting at UDP port 4000\n");
    while (!stop) {
        count = udp_receive(handle, ip, &port, card, INET_BLOCK, -1);
        if (count < 0) {
            break;
        }
        card[count] = 0;
        printf("from %s, port %d: %s\n", inet_text(ip, text), port, card);
        udp_send(handle, ip, port, "got it", 6);
        stop = strcmp(card, "stop") == 0;
    }
    dos_close(handle);
    return 0;
}
