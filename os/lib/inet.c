/* inet.c - addresses, names, and datagrams of UDP (inet.h). TCP is in inettcp.c. */
#include <inet.h>
#include <net.h>
#include <dos.h>
#include <stdio.h>
#include <string.h>
#include <stdlib.h>
#include <ctype.h>

int (*inet_break)(void);

const char *inet_error(int error)
{
    switch (error) {
    case E_FAILED:         return "no cable leads there, or IPCONFIG /SERIAL is not ON at both ends";
    case E_NOTFOUND:       return "nobody has that address";
    case E_EXISTS:         return "another program has that port";
    case INET_TIMEOUT:     return "no answer";
    case INET_REFUSED:     return "nobody listens at that port";
    case INET_RESET:       return "the other side has broken off";
    case INET_UNREACHABLE: return "there is no way to that address";
    case INET_PROHIBITED:  return "the gateway does not allow that";
    case INET_SHUT:        return "the gateway does not allow that, or nobody answers there";
    case INET_NONAME:      return "nobody has that name";
    }
    return strerror(error);
}

/* ---------------------------------------------------------------- addresses */

int inet_address(const char *text, char *ip)
{
    char found[4];
    for (int i = 0; i < 4; i++) {
        int n = 0;
        int digits = 0;
        while (*text >= '0' && *text <= '9' && digits < 3) {
            n = n * 10 + *text++ - '0';
            digits++;
        }
        if (digits == 0 || n > 255 || *text != (i < 3 ? '.' : 0)) {
            return 0;
        }
        text++;
        found[i] = n;
    }
    memcpy(ip, found, 4);
    return 1;
}

char *inet_text(const char *ip, char *text)
{
    sprintf(text, "%d.%d.%d.%d", ip[0], ip[1], ip[2], ip[3]);
    return text;
}

int inet_on_line(const char *ip)
{
    return ip[0] == 10 && ip[1] == 18 && ip[2] == 1 && ip[3] < 4;
}

/* The link knows it. The order is that of the kernel: 0 the network, 1 the loopback, 2 the serial line while it is on. */
static int link_address(int index, char *ip)
{
    struct inetlink link;
    if (dos_inetinfo(INET_LINKS, index, &link) != 1 || !link.up) {
        return 0;
    }
    memcpy(ip, link.ip, 4);
    return 1;
}

int inet_own(char *ip)
{
    return link_address(0, ip) || link_address(2, ip) || !link_address(1, ip);
}

int inet_own_to(char *ip, const char *to)
{
    int way = dos_inetroute(INET_WAY, (int)to);
    return link_address(way < 0 ? 0 : way, ip);
}

int inet_plugged(const char *ip)
{
    struct inetlink link;
    if (*ip == 0 || dos_inetroute(INET_WAY, (int)ip) != 2) {        /* "" stands for the gateway */
        return ip[0] == 127 || net_plugged() > 0;
    }
    if (dos_inetinfo(INET_LINKS, 2, &link) != 1) {
        fprintf(stderr, "The serial line is not on. IPCONFIG /SERIAL ON begins, on both computers.\n");
        return 0;
    }
    if (!link.up) {
        fprintf(stderr, "Nobody answers on the serial line. The other computer needs IPCONFIG /SERIAL ON, too.\n");
    }
    return link.up;
}

/* ---------------------------------------------------------------- UDP */

int udp_open(int port)
{
    return dos_inetopen(INET_UDP, port, NULL, 0);
}

void udp_close(int handle)
{
    dos_close(handle);
}

int udp_send(int handle, const char *ip, int port, const void *data, int count)
{
    struct inetmsg m;
    if (count < 0 || count > INET_BLOCK) {
        return E_INVALID;
    }
    memcpy(m.ip, ip, 4);
    m.port = port;
    m.ttl = 0;
    m.length = count;
    memcpy(m.data, data, count);
    return dos_inetsend(handle, &m);
}

/* What ICMP says, as one of our errors. */
int __inet_reason(int error)
{
    switch (error) {
    case 3 * 256 + 3:
        return INET_REFUSED;
    case 3 * 256 + 9:
    case 3 * 256 + 10:
    case 3 * 256 + 13:
        return INET_PROHIBITED;
    }
    return INET_UNREACHABLE;
}

int udp_receive(int handle, char *ip, int *port, void *to, int most, int milliseconds)
{
    struct inetmsg m;
    int result = dos_inetrecv(handle, &m, milliseconds);
    if (result <= 0) {
        return result < 0 ? result : INET_TIMEOUT;
    }
    *port = m.port;
    if (m.error) {
        memcpy(ip, m.data + 16, 4);                  /* where our datagram was to go */
        return __inet_reason(m.error);
    }
    memcpy(ip, m.ip, 4);
    result = m.length < most ? m.length : most;
    memcpy(to, m.data, result);
    return result;
}

/* ---------------------------------------------------------------- echo */

int inet_echo(int handle, const char *ip, int number, int ttl, int milliseconds, struct inetmsg *m)
{
    int start = dos_millis();
    int result;
    memcpy(m->ip, ip, 4);
    m->port = number;
    m->ttl = ttl;
    m->length = INET_ECHO;
    for (int i = 0; i < INET_ECHO; i++) {
        m->data[i] = (number + i * 7) % 256;
    }
    result = dos_inetsend(handle, m);
    m->error = 0;
    while (result >= 0) {
        int gone = dos_millis() - start;
        int right;
        result = gone < milliseconds ? dos_inetrecv(handle, m, milliseconds - gone) : 0;
        if (result == 0) {
            m->error = 0;
            return INET_TIMEOUT;
        }
        if (result < 0 || m->port != number) {
            continue;                                /* a late answer to an earlier question */
        }
        if (m->error) {
            return __inet_reason(m->error);
        }
        right = m->length == INET_ECHO && memcmp(m->ip, ip, 4) == 0;
        for (int i = 0; right && i < INET_ECHO; i++) {
            right = m->data[i] == (number + i * 7) % 256;
        }
        if (right) {
            return dos_millis() - start;
        }
    }
    m->error = 0;
    return result;
}

/* ---------------------------------------------------------------- names: DNS, RFC 1035 */

#define DNS_PORT 53
#define NAMEMAX  255

/* "www.example.org" as 3www7example3org0. Returns its length, or 0 when it cannot be a name. */
static int put_name(char *to, const char *name)
{
    char *start = to;
    if (strlen(name) > NAMEMAX - 2) {
        return 0;
    }
    while (*name) {
        const char *end = strchr(name, '.');
        int length = end ? end - name : strlen(name);
        if (length < 1 || length > 63) {
            return 0;
        }
        *to++ = length;
        for (int i = 0; i < length; i++) {
            if (name[i] <= ' ' || name[i] > 126) {
                return 0;
            }
            *to++ = name[i];
        }
        name += length + (end != NULL);              /* a point at the very end is allowed */
    }
    *to++ = 0;
    return to - start;
}

/* The place behind a name, or 0. A name can end with a pointer to an earlier one; we never follow it, so none can lead us
   round in a circle. */
static int skip_name(const char *d, int at, int count)
{
    while (at < count) {
        if (d[at] == 0) {
            return at + 1;
        }
        if (d[at] >= 192) {
            return at + 2 <= count ? at + 2 : 0;
        }
        if (d[at] > 63) {
            return 0;
        }
        at += d[at] + 1;
    }
    return 0;
}

static int two(const char *p)
{
    return p[0] * 256 + p[1];
}

/* Is this the answer to our question q? 0 and the address, an error, or 1: it is something else, wait for a better one.
   Everything in it may be a lie, above all the lengths and the counts. */
int __dns_answer(const char *d, int count, const char *q, int asked, char *ip)
{
    int at = asked;
    int records;
    if (count < asked || memcmp(d, q, 2) || d[2] / 128 != 1 || two(d + 4) != 1) {
        return 1;
    }
    for (int i = 12; i < asked; i++) {               /* the question comes back, perhaps with other capital letters */
        if (tolower(d[i]) != tolower(q[i])) {
            return 1;
        }
    }
    switch (d[3] % 16) {
    case 0:
        break;
    case 3:
        return INET_NONAME;
    case 5:
        return INET_PROHIBITED;
    default:
        return INET_UNREACHABLE;
    }
    records = two(d + 6);
    while (records-- > 0) {
        int length;
        at = skip_name(d, at, count);
        if (at == 0 || at + 10 > count) {
            break;
        }
        length = two(d + at + 8);
        if (length > count - at - 10) {
            break;
        }
        if (two(d + at) == 1 && two(d + at + 2) == 1 && length == 4) {
            memcpy(ip, d + at + 10, 4);
            return 0;
        }
        at += 10 + length;
    }
    return INET_NONAME;
}

int inet_ask(const char *name, char *ip)
{
    static const char gateway[4] = { 10, 18, 0, 254 };
    static char q[NAMEMAX + 20];
    static char answer[INET_BLOCK];
    int length = put_name(q + 12, name);
    int id = dos_random() % 32768 + 32768;           /* an answer has to know it and our port: nobody can guess both */
    int handle;
    int result = INET_TIMEOUT;
    if (length < 2) {
        return INET_NONAME;
    }
    handle = udp_open(0);
    if (handle < 0) {
        return handle;
    }
    memset(q, 0, 12);
    q[0] = id / 256;
    q[1] = id % 256;
    q[2] = 1;                                        /* please ask others for us */
    q[5] = 1;                                        /* one question */
    length += 12;
    q[length++] = 0;                                 /* for an address */
    q[length++] = 1;
    q[length++] = 0;                                 /* in the Internet */
    q[length++] = 1;
    for (int wait = 1000; wait <= 4000 && result == INET_TIMEOUT; wait *= 2) {
        int until = dos_millis() + wait;
        int left = wait;
        result = udp_send(handle, gateway, DNS_PORT, q, length);
        if (result < 0) {
            break;
        }
        result = INET_TIMEOUT;
        while (left > 0) {
            char from[4];
            int port;
            int count;
            if (inet_break && inet_break()) {
                result = E_INTR;
                break;
            }
            count = udp_receive(handle, from, &port, answer, INET_BLOCK, inet_break && left > 100 ? 100 : left);
            left = until - dos_millis();
            if (count == INET_TIMEOUT) {
                continue;                            /* 2026-12-26: was break; now inet_break may cut the time into pieces */
            }
            if (count < 0) {
                result = count == INET_REFUSED ? INET_UNREACHABLE : count;
                break;
            }
            if (port == DNS_PORT && memcmp(from, gateway, 4) == 0) {
                count = __dns_answer(answer, count, q, length, ip);
                if (count <= 0) {
                    result = count;
                    break;
                }
            }
        }
    }
    udp_close(handle);
    return result;
}

int inet_resolve(const char *name, char *ip)
{
    static const char ours[4] = { 10, 18, 0, 0 };
    int station;
    if (inet_address(name, ip)) {
        return 0;
    }
    if (strchr(name, '.')) {
        return inet_ask(name, ip);
    }
    if (stricmp(name, "LOCALHOST") == 0) {
        inet_address("127.0.0.1", ip);
        return 0;
    }
    station = net_find(name);                        /* the neighbours know their names themselves */
    if (station < 0) {
        return station == E_NOTFOUND ? INET_NONAME : station;
    }
    memcpy(ip, ours, 4);
    ip[3] = station;
    return 0;
}
