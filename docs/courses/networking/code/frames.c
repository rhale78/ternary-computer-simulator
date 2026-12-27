/* FRAMES - prints the counters of the network chip as the kernel keeps them. It sends nothing itself. */
#include <stdio.h>
#include <dos.h>

int main(void)
{
    struct netinfo info;

    dos_netinfo(&info);
    if (info.station == 0) {
        printf("no cable\n");
        return 1;
    }
    printf("station %d %s: %d sent, %d received, %d damaged, %d lost\n",
           info.station, info.name, info.sent, info.received, info.damaged, info.lost);
    return 0;
}
