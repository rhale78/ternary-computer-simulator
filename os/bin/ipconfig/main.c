/* IPCONFIG - the addresses of this computer, and three switches:
   /SERIAL ON|OFF        TCP/IP over the serial line
   /ROUTE ON|OFF         passes datagrams on between the serial line and the network
   /VIA address|OFF      the station that does so for us */
#include <stdio.h>
#include <string.h>
#include <dos.h>
#include <inet.h>

#define PATIENCE 2500        /* milliseconds: a hello comes every second */

static void other_side(const char *ip, char *text)
{
    char other[4];
    memcpy(other, ip, 4);
    other[3] = 3 - ip[3];
    inet_text(other, text);
}

static int switch_on(void)
{
    struct inetlink link;
    struct serialinfo info;
    struct procinfo p;
    char text[16];
    int result = dos_serialip(1);
    if (result == E_EXISTS) {
        printf("The serial line is on already. IPCONFIG shows the address\n");
        return 0;
    }
    if (result == E_DENIED) {
        dos_serialinfo(&info);
        for (int i = 0; dos_procinfo(i, &p) > 0; i++) {
            if (p.pid == info.pid) {
                fprintf(stderr, "%s has the serial port. Try again when it has ended\n", p.name);
            }
        }
        return 1;
    }
    if (result < 0) {
        perror("IPCONFIG");
        return 1;
    }
    for (int i = 0; i < PATIENCE / 100; i++) {
        dos_sleep(100);
        if (dos_inetinfo(INET_LINKS, 2, &link) == 1 && link.up) {
            printf("The serial line is on. This is %s", inet_text(link.ip, text));
            other_side(link.ip, text);
            printf(", the other side is %s\n", text);
            return 0;
        }
    }
    printf("The serial line is on, but nobody has answered yet.\nThe other computer needs IPCONFIG /SERIAL ON, too. IPCONFIG shows when it is there\n");
    return 0;
}

static int route(int on)
{
    dos_inetroute(INET_ROUTER, on);
    if (on) {
        printf("This computer passes TCP/IP on between the serial line and the network.\n"
               "Whoever holds the other end of the cable reaches every station that has typed\n"
               "IPCONFIG /VIA with the address of this one\n");
    } else {
        printf("This computer passes nothing on\n");
    }
    return 0;
}

static int set_via(const char *address)
{
    char ip[4];
    char text[16];
    int off = stricmp(address, "OFF") == 0;
    if (!off && (!inet_address(address, ip) || ip[0] != 10 || ip[1] != 18 || ip[2] != 0 || ip[3] < 1
                 || dos_inetroute(INET_VIA, ip[3]) < 0)) {
        fprintf(stderr, "IPCONFIG /VIA needs the address of another station, 10.18.0.1 to 10.18.0.13, or OFF\n");
        return 2;
    }
    if (off) {
        dos_inetroute(INET_VIA, 0);
        printf("No station leads to a serial line\n");
    } else {
        printf("10.18.1.1 and 10.18.1.2 are reached through %s,\nif IPCONFIG /ROUTE is ON there\n", inet_text(ip, text));
    }
    return 0;
}

int main(int argc, char **argv)
{
    int via;
    struct inetlink link;
    struct netinfo info;
    char text[16];
    if (help_wanted(argc, argv, "IPCONFIG")) {
        return 0;
    }
    if (argc == 3 && stricmp(argv[1], "/SERIAL") == 0) {
        if (stricmp(argv[2], "ON") == 0) {
            return switch_on();
        }
        if (stricmp(argv[2], "OFF") == 0) {
            dos_serialip(0);
            printf("TCP/IP over the serial line is off\n");
            return 0;
        }
    }
    if (argc == 3 && stricmp(argv[1], "/ROUTE") == 0 && (stricmp(argv[2], "ON") == 0 || stricmp(argv[2], "OFF") == 0)) {
        return route(stricmp(argv[2], "ON") == 0);
    }
    if (argc == 3 && stricmp(argv[1], "/VIA") == 0) {
        return set_via(argv[2]);
    }
    if (argc > 1) {
        fprintf(stderr, "IPCONFIG alone shows the addresses. The switches are IPCONFIG /SERIAL ON or OFF,\n"
                        "IPCONFIG /ROUTE ON or OFF, IPCONFIG /VIA address or OFF. HELP IPCONFIG tells more\n");
        return 2;
    }
    dos_netinfo(&info);
    for (int i = 0; dos_inetinfo(INET_LINKS, i, &link) == 1; i++) {
        printf(i ? "\n%s\n" : "%s\n", link.name);
        if (!link.up) {
            printf(i == 2 ? "  nobody answers at the other end\n" : "  nothing is plugged in\n");
            continue;
        }
        printf("  Address        %s\n", inet_text(link.ip, text));
        printf("  Mask           %s\n", inet_text(link.mask, text));
        if (link.gateway[0]) {
            printf("  Gateway        %s\n", inet_text(link.gateway, text));
            printf("  Names          %s\n", inet_text(link.gateway, text));
            printf("  Station        %d%s%s\n", info.station, *info.name ? ", called " : ", without a name", info.name);
        }
        if (i == 2) {
            other_side(link.ip, text);
            printf("  Other side     %s\n", text);
        }
        if (i == 2 && info.station == 0) {
            printf("  Stations       10.18.0.1 to 10.18.0.13 through the other side, if it passes on\n");
        }
        via = dos_inetroute(INET_VIA, -1);
        if (i == 0 && via > 0) {
            printf("  Serial line    of another computer: through 10.18.0.%d\n", via);
        }
        printf("  Largest        %d bytes in one datagram\n", link.mtu);
    }
    if (dos_inetroute(INET_ROUTER, -1) == 1) {
        printf("\nPasses on        yes, %d datagrams until now\n", dos_inetroute(INET_PASSED, -1));
    }
    return 0;
}
