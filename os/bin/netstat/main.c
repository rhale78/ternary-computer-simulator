/* NETSTAT - which program has which port of TCP/IP, who talks with whom, and what has come and gone. */
#include <stdio.h>
#include <string.h>
#include <dos.h>
#include <inet.h>

static const char *program(int pid)
{
    static struct procinfo info;
    for (int i = 0; dos_procinfo(i, &info) > 0; i++) {
        if (info.pid == pid) {
            return info.name;
        }
    }
    return "";
}

static void show_port(struct inetport *p)
{
    char other[24] = "anybody";
    char *kind = p->protocol == INET_TCP ? "TCP" : p->protocol == INET_UDP ? "UDP" : "ICMP";
    if (p->other) {
        inet_text(p->ip, other);
        sprintf(other + strlen(other), ":%d", p->other);
    }
    printf("%-5s %5d  %-21s  %-12s %4d", kind, p->port, other, p->protocol == INET_TCP ? tcp_state(p->state) : "-", p->waiting);
    if (p->pid) {
        printf("  %5d %s\n", p->pid, program(p->pid));
    } else {
        printf("      - has ended\n");
    }
}

/* Only while it is switched on. */
static void show_line(void)
{
    struct inetlink link;
    struct serialinfo info;
    char text[16];
    if (dos_inetinfo(INET_LINKS, 2, &link) != 1) {
        return;
    }
    dos_serialinfo(&info);
    if (link.up) {
        printf("Serial line: %s talks with ", inet_text(link.ip, text));
        link.ip[3] = 3 - link.ip[3];
        printf("%s\n", inet_text(link.ip, text));
    } else {
        printf("Serial line: on, nobody answers\n");
    }
    printf("             %d trytes received, %d sent, %d damaged, %d lost\n", info.received, info.sent, info.damaged, info.lost);
}

int main(int argc, char **argv)
{
    struct inetport port;
    struct inetcounts c;
    int i = 0;
    if (help_wanted(argc, argv, "NETSTAT")) {
        return 0;
    }
    if (argc > 1) {
        fprintf(stderr, "NETSTAT has no parameters\n");
        return 2;
    }
    while (dos_inetinfo(INET_PORTS, i, &port) == 1) {
        if (i++ == 0) {
            printf("Kind   Port  Other side             State     Waiting  Program\n");
        }
        show_port(&port);
    }
    if (i == 0) {
        printf("Nobody uses a port of TCP/IP\n");
    }
    dos_inetinfo(INET_COUNTS, 0, &c);
    printf("\nDatagrams: %d received, %d sent\n", c.received, c.sent);
    printf("Dropped: %d damaged, %d fragments, %d with an address that cannot be true,\n", c.damaged, c.fragments, c.strange);
    printf("         %d for a port that nobody has, %d because a program was too slow\n", c.nobody, c.full);
    show_line();
    return 0;
}
