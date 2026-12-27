/* inet.c - TCP/IP, as far as it belongs into the kernel: IP datagrams, ICMP, and who has which port.
 *
 *      a program            <inet.h>: names, connections, what TCP does with its numbers and clocks
 *      inet.c               ports of ICMP, UDP and TCP; checks what comes, answers what no program has to know
 *      inetwire.c           bytes: headers, check sums, packing
 *      net.c                frames; an IP datagram is the data of a frame between the ports 4 of two stations
 *      serialip.c           the other way out: the serial line, with frames of its own
 *
 * With both ways out this computer can be a router: IPCONFIG /ROUTE ON, and pass_on() below. It is off after every start.
 *
 * What arrives may have been made by somebody who wants to harm us. So the interrupt handler only puts the frame into a
 * short queue. A process of the kernel looks at them, one after the other, and takes turns with the programs: however
 * many come, the programs go on, and what finds no place is lost, as in any network. It never waits for anything but the
 * next frame, not even for room to answer.
 *
 * TCP itself is in the program that uses it. The kernel watches the numbers of every connection that go by, so it can
 * send the reset when the program dies, and keep the last state, TIME_WAIT, when the program has ended in order.
 *
 * Nothing here is touched by an interrupt except the queue `came`; and in the kernel nobody else runs until we sleep. */
#include "kernel.h"
#include "inetwire.h"

#define NINET       27                  /* open ports, with those that are left over */
#define NPARCEL     54
#define QUEUE       9                   /* messages that may wait at one port. When parcels run short, it is 2, then 1 */
#define WAITING     9                   /* frames that nobody has looked at yet */
#define NRECENT     54                  /* twice as many as a TERN-1 can remember connections */
#define TTL         64
#define FIRST_FREE  49152               /* ports above this are given to programs that do not care about the number */
#define LINGER      (30 * HZ)           /* how long a connection is remembered after its end */

struct parcel { struct parcel *next; struct inetmsg m; };

struct inport {
    int protocol;                       /* 0: this line is free */
    int port;
    int bound;                          /* only from and to: */
    char ip[4];
    int other;
    int state;                          /* TCP_... */
    int console, pid;
    int until;                          /* the program has gone; the line is free from this tick on */
    char next[4], wanted[4];            /* TCP: the numbers behind what we have sent and what we have acknowledged */
    int count;
    struct parcel *first, *last;
};

static struct inport inports[NINET];
static struct parcel *spare;
static int spares;
static struct packet *came, *came_last;
static int came_count;
static struct proc *worker;
static struct inetcounts counts;
static int next_id;
static int recent[NRECENT];                     /* the free ports that were given out last */
static int recent_at;
static char in[ROOM], out[ROOM];        /* never in use while somebody sleeps */
static char nobody[4];
static char loopback[4] = { 127, 0, 0, 1 }, network[4] = { 10, 18, 0, 0 };

static char line_net[4] = { 10, 18, 1, 0 };

static int routing;                     /* 1: we pass datagrams on between the line and the network */
static int passed;                      /* so many until now */
static int via;                         /* the station that does so for us, or 0 */

static int own_station(void) { return __in(PORT_STATION); }

static int same_ip(char *a, char *b)
{
    return *(int *)a == *(int *)b && *(int *)(a + 2) == *(int *)(b + 2);
}

static void copy_ip(char *to, char *from)
{
    *(int *)to = *(int *)from;
    *(int *)(to + 2) = *(int *)(from + 2);
}

/* ---------------------------------------------------------------- numbers of 32 bits, as 4 bytes */

static void number_add(char *to, char *from, int n)
{
    n += wire_get(from + 2);
    wire_put(to, (wire_get(from) + n / 65536) % 65536);
    wire_put(to + 2, n % 65536);
}

/* Is a behind b? They go round in a circle, so "behind" is the shorter half of it. */
static int number_later(char *a, char *b)
{
    int high = wire_get(a) - wire_get(b);
    int low = wire_get(a + 2) - wire_get(b + 2);
    if (low < 0) {
        low += 65536;
        high--;
    }
    if (high < 0) {
        high += 65536;
    }
    return high < 32768 && (high || low);
}

/* ---------------------------------------------------------------- sending */

/* Where the serial line leads, 10.18.1.0/30. This never goes to the network, also when the line is off. */
static int is_line(char *ip)
{
    return ip[0] == 10 && ip[1] == 18 && ip[2] == 1 && ip[3] < 4;
}

/* As wire_way(), with the serial line. Who has only the line sends what is for a station to the other side, which may be a
   router; who has only the network, what is for a line to the station `via`. */
#define WAY_LINE -3
#define WAY_DEAD -4                     /* it is off, or nobody answers */
static int way_to(char *to)
{
    int side = serialip_side();
    if (!is_line(to)) {
        int way = wire_way(to, own_station());
        return way > 0 && way < GATEWAY && own_station() == 0 && side > 0 ? WAY_LINE : way;
    }
    if (side < 0 && via && (to[3] == 1 || to[3] == 2)) {
        return via;
    }
    return side <= 0 ? WAY_DEAD : to[3] == side ? WAY_SELF : to[3] == 3 - side ? WAY_LINE : WAY_NOWHERE;
}

/* The address we have on the way to that one. */
static void own_ip(char *ip, char *to)
{
    int way;
    if (to[0] == 127) {
        copy_ip(ip, to);
        return;
    }
    way = way_to(to);
    if (way == WAY_LINE || way == WAY_SELF && is_line(to)) {
        copy_ip(ip, line_net);
        ip[3] = serialip_side();
        return;
    }
    copy_ip(ip, network);
    ip[3] = own_station();
}

void inet_arrive(struct packet *p);

/* Sends out[], in which the part behind the header stands already. p is ours, or NULL: then it is lost. */
static void ship(struct packet *p, char *from, char *to, int protocol, int ttl, int length)
{
    int way = way_to(to);
    if (p == NULL) {
        return;
    }
    if (way == WAY_DEAD) {
        net_free(p);
        return;
    }
    if (protocol == P_ICMP || protocol == P_UDP || protocol == P_TCP) {
        wire_seal(from, to, protocol, out + IPHEAD, length);
    }
    next_id = (next_id + 1) % 65536;
    wire_head(out, from, to, protocol, ttl, next_id, length);
    p->length = NETHEAD + wire_pack(p->data + NETHEAD, out, IPHEAD + length);
    counts.sent++;
    if (way == WAY_SELF) {
        p->local = FROM_SELF;
        inet_arrive(p);
    }
    else if (way == WAY_LINE) {
        serialip_ship(p);
    }
    else {
        net_ship(p, way);
    }
}

/* An answer of the kernel. When there is no packet for it, there is no answer. */
static void answer(struct heard *h, int protocol, int length)
{
    char from[4];
    char to[4];
    copy_ip(to, h->from);
    if (way_to(h->to) == WAY_SELF) {
        copy_ip(from, h->to);
    }
    else {
        own_ip(from, to);                       /* it was for somebody else, and we are the router */
    }
    ship(net_packet(0), from, to, protocol, TTL, length);
}

/* Tells the sender what was wrong with his datagram, and shows him its beginning. An error never gets an error back, or
   two computers could go on for ever. */
static void complain(struct heard *h, char *datagram, int type, int code, int size)
{
    char *b = out + IPHEAD;
    int quoted = h->body - datagram + 8;
    if (h->protocol == P_ICMP && h->body[0] != 8 && h->body[0] != 0) {
        return;
    }
    if (quoted > h->body - datagram + h->length) {
        quoted = h->body - datagram + h->length;
    }
    b[0] = type;
    b[1] = code;
    wire_put(b + 4, 0);
    wire_put(b + 6, size);
    kcopy(b + 8, datagram, quoted);
    answer(h, P_ICMP, 8 + quoted);
}

static void tcp_head(char *b, int from_port, int to_port, char *sequence, char *wanted, int flags)
{
    kfill(b, 0, 10);
    wire_put(b, from_port);
    wire_put(b + 2, to_port);
    copy_ip(b + 4, sequence);
    copy_ip(b + 8, wanted);
    b[12] = 80;
    b[13] = flags;
}

/* The answer to a segment that belongs to no connection, as RFC 793 wants it. */
static void reset(struct heard *h)
{
    char *b = h->body;
    char behind[4];
    int length = h->length - b[12] / 16 * 4 + b[13] % 2 + b[13] / 2 % 2;         /* FIN and SYN count, too */
    if (b[13] / 4 % 2) {
        return;                                 /* never answer a reset */
    }
    number_add(behind, b + 4, length);
    if (b[13] / 16 % 2) {
        tcp_head(out + IPHEAD, wire_get(b + 2), wire_get(b), b + 8, nobody, T_RST);
    }
    else {
        tcp_head(out + IPHEAD, wire_get(b + 2), wire_get(b), nobody, behind, T_RST + T_ACK);
    }
    answer(h, P_TCP, 20);
}

/* ---------------------------------------------------------------- ports */

/* A line that nobody uses, or the oldest of those that only remember a connection. */
static struct inport *free_line(void)
{
    struct inport *old = NULL;
    for (int i = 0; i < NINET; i++) {
        struct inport *p = &inports[i];
        if (p->protocol == 0) {
            return p;
        }
        if (p->until && (old == NULL || p->until < old->until)) {
            old = p;
        }
    }
    return old;
}

/* Lines whose time is over go away when somebody looks. */
static int in_use(struct inport *p)
{
    if (p->until && p->until <= ticks) {
        p->protocol = 0;
        p->until = 0;
    }
    return p->protocol;
}

/* Who gets it: the port that talks with exactly this other side, else the one that is open for everybody. */
static struct inport *find_line(int protocol, int port, char *ip, int other)
{
    struct inport *any = NULL;
    for (int i = 0; i < NINET; i++) {
        struct inport *p = &inports[i];
        if (in_use(p) != protocol || p->port != port) {
            continue;
        }
        if (!p->bound) {
            any = p;
        }
        else if (p->other == other && same_ip(p->ip, ip)) {
            return p;
        }
    }
    return any;
}

/* Puts a message into the queue of a port. A port that is not read may not take the room of all others. */
static void deliver(struct inport *p, struct heard *h, int port, int error, char *data, int length)
{
    struct parcel *new = spare;
    if (new == NULL || p->count >= (spares > 2 * QUEUE ? QUEUE : spares > QUEUE ? 2 : 1)) {
        counts.full++;
        return;
    }
    spare = new->next;
    spares--;
    new->next = NULL;
    copy_ip(new->m.ip, h->from);
    new->m.port = port;
    new->m.ttl = h->ttl;
    new->m.error = error;
    new->m.length = length;
    kcopy(new->m.data, data, length);
    if (p->count++ == 0) {
        p->first = new;
    }
    else {
        p->last->next = new;
    }
    p->last = new;
    wakeup(p);
    con_stir(&consoles[p->console]);            /* its program may be waiting for a key or for this */
}

static struct parcel *fetch(struct inport *p)
{
    struct parcel *old = p->first;
    if (old == NULL) {
        return NULL;
    }
    p->first = old->next;
    p->count--;
    return old;
}

static void put_back(struct parcel *old)
{
    old->next = spare;
    spare = old;
    spares++;
}

/* ---------------------------------------------------------------- what has arrived */

/* Somebody could not deliver what we have sent, and quotes it. The quotation can be as wrong as everything else. */
static void hear_error(struct heard *h)
{
    char *quote = h->body + 8;
    int length = h->length - 8;
    int head = length < IPHEAD ? 0 : quote[0] % 16 * 4;
    int from_port;
    int to_port;
    char own[4];
    struct inport *p;
    if (head < IPHEAD || quote[0] / 16 != 4 || length < head + 8) {
        counts.damaged++;
        return;
    }
    own_ip(own, quote + 16);
    from_port = wire_get(quote + head);
    to_port = wire_get(quote + head + 2);
    if (quote[9] == P_ICMP) {
        from_port = wire_get(quote + head + 4);
        to_port = wire_get(quote + head + 6);
    }
    p = same_ip(own, quote + 12) ? find_line(quote[9], from_port, quote + 16, to_port) : NULL;
    if (p == NULL || p->until || quote[9] == P_TCP && !p->bound) {
        counts.nobody++;
        return;
    }
    deliver(p, h, to_port, h->body[0] * 256 + h->body[1], quote, length);
}

static void hear_icmp(struct heard *h, int everybody)
{
    char *b = h->body;
    struct inport *p;
    if (b[0] == 8 && !everybody) {
        kcopy(out + IPHEAD, b, h->length);
        out[IPHEAD] = 0;
        answer(h, P_ICMP, h->length);
    }
    else if (b[0] == 0) {
        p = find_line(P_ICMP, wire_get(b + 4), h->from, 0);
        if (p) {
            deliver(p, h, wire_get(b + 6), 0, b + 8, h->length - 8);
        }
    }
    else if (b[0] == 3 || b[0] == 11 || b[0] == 12) {
        hear_error(h);
    }
}

static void hear_udp(struct heard *h, char *datagram, int everybody)
{
    char *b = h->body;
    struct inport *p = find_line(P_UDP, wire_get(b + 2), h->from, wire_get(b));
    if (p) {
        deliver(p, h, wire_get(b), 0, b + 8, h->length - 8);
        return;
    }
    counts.nobody++;
    if (!everybody) {
        complain(h, datagram, 3, 3, 0);
    }
}

/* The program has gone and its connection was closed in order. If the other side has not heard our last ACK, it says its
   FIN again. A SYN with a higher number begins a new connection. Returns 1 when the line is free for that. */
static int hear_late(struct inport *p, struct heard *h)
{
    char *b = h->body;
    if (b[13] / 2 % 2 && b[13] / 16 % 2 == 0 && number_later(b + 4, p->wanted)) {
        p->protocol = 0;
        p->until = 0;
        return 1;
    }
    if (b[13] / 4 % 2 == 0 && (b[13] % 4 || h->length > b[12] / 16 * 4)) {
        tcp_head(out + IPHEAD, p->port, p->other, p->next, p->wanted, T_ACK);
        answer(h, P_TCP, 20);
    }
    return 0;
}

static void hear_tcp(struct heard *h, int everybody)
{
    char *b = h->body;
    int from_port = wire_get(b);
    int port = wire_get(b + 2);
    struct inport *p;
    if (everybody || from_port == 0) {
        counts.strange++;
        return;
    }
    p = find_line(P_TCP, port, h->from, from_port);
    if (p && p->until) {
        if (!hear_late(p, h)) {
            return;
        }
        p = find_line(P_TCP, port, h->from, from_port);
    }
    if (p && (p->bound || p->state == TCP_LISTEN && b[13] % 32 / 2 == T_SYN / 2 && b[13] % 2 == 0)) {
        deliver(p, h, from_port, 0, b, h->length);      /* a listener only wants to know who begins */
        return;
    }
    if (p == NULL) {
        counts.nobody++;
    }
    reset(h);
}

/* Can it be true that this has come from there, and is it for us? An address is believed only on the way that our answer
   would take. So the other side of the line speaks for itself, and for the stations when we have no other way to them. An
   address of a line comes from the network only through the router that IPCONFIG /VIA has named. */
static int can_be(struct heard *h, int from, int station, int way)
{
    if (from == FROM_SELF) {
        return 1;
    }
    if (from == FROM_LINE) {
        return is_line(h->to) && way == WAY_SELF && way_to(h->from) == WAY_LINE;
    }
    if (is_line(h->from)) {
        return !is_line(h->to) && h->to[0] != 127 && way == WAY_SELF && way_to(h->from) == station;
    }
    return !is_line(h->to) && wire_fits(h->from, station) && h->to[0] != 127 && (way == WAY_SELF || way == 0);
}

/* ---------------------------------------------------------------- the router */

/* Is it a datagram of a neighbour for the other side of this computer? Never one for everybody, and nothing from the gateway:
   nobody in the Internet reaches the line. */
static int for_others(struct heard *h, int from, int station, int way)
{
    if (!routing || h->to[0] == 127 || way == 0 || way == WAY_NOWHERE) {
        return 0;
    }
    if (from == FROM_LINE) {
        return is_line(h->from) && !is_line(h->to) && way_to(h->from) == WAY_LINE;
    }
    return from == FROM_NET && station < GATEWAY && wire_fits(h->from, station) && is_line(h->to) && (h->to[3] == 1 || h->to[3] == 2);
}

/* A datagram goes from the line to a station or from a station to the line, and never back to where it came from. So it can
   go round in no circle, even without the time to live. The line does not lead to the gateway: that is only for the stations
   the user of the gateway knows about. */
static void pass_on(struct heard *h, int from, int way)
{
    struct packet *p;
    if (from == FROM_LINE && way == GATEWAY) {
        complain(h, in, 3, 13, 0);
    }
    else if (from == FROM_LINE ? way <= 0 : way != WAY_LINE) {
        complain(h, in, 3, 1, 0);               /* nobody at the other end, or one of our own addresses on the other side */
    }
    else if (h->ttl <= 1) {
        complain(h, in, 11, 0, 0);
    }
    else if (way == WAY_LINE && serialip_full() || (p = net_packet(0)) == NULL) {
        counts.full++;
    }
    else {
        in[8] = h->ttl - 1;
        wire_put(in + 10, 0);
        wire_put(in + 10, wire_fold(wire_sum(0, in, h->body - in)));
        p->length = NETHEAD + wire_pack(p->data + NETHEAD, in, wire_get(in + 2));
        passed++;
        if (way == WAY_LINE) {
            serialip_ship(p);
        }
        else {
            net_ship(p, way);
        }
    }
}

/* One frame, or one datagram of our own that never leaves the computer. */
static void hear(struct packet *p)
{
    struct heard h;
    int station = p->data[1];
    int to_all = p->local == FROM_NET && p->data[0] == 0;
    int local = p->local;
    int length = wire_unpack(in, p->data + NETHEAD, p->length - NETHEAD);
    int result;
    int way;
    int others;
    net_free(p);
    result = length < 0 ? WIRE_LENGTH : wire_read(in, length, &h);
    if (result != WIRE_GOOD && result != WIRE_LONG) {
        if (result == WIRE_FRAGMENT) {
            counts.fragments++;
        }
        else {
            counts.damaged++;
        }
        return;
    }
    way = way_to(h.to);
    others = !to_all && for_others(&h, local, station, way);
    if (!others && !can_be(&h, local, station, way)) {
        counts.strange++;
        return;
    }
    counts.received += !others;
    if (result == WIRE_LONG) {
        if (way) {
            complain(&h, in, 3, 4, MTU);
        }
        return;
    }
    if (others) {
        pass_on(&h, local, way);
        return;
    }
    if (h.protocol == P_ICMP) {
        hear_icmp(&h, way == 0);
    }
    else if (h.protocol == P_UDP) {
        hear_udp(&h, in, way == 0);
    }
    else if (h.protocol == P_TCP) {
        hear_tcp(&h, way == 0);
    }
    else if (way) {
        complain(&h, in, 3, 2, 0);
    }
}

/* From the interrupt handlers, or from ship(). */
void inet_arrive(struct packet *p)
{
    int f = irq_off();
    if (worker == NULL || came_count >= WAITING) {
        counts.full++;
        net_free(p);
    }
    else {
        p->next = NULL;
        if (came_count++ == 0) {
            came = p;
        }
        else {
            came_last->next = p;
        }
        came_last = p;
        wakeup(&came);
    }
    irq_restore(f);
}

static void inet_process(void)
{
    for (;;) {
        struct packet *p;
        int f = irq_off();
        while (came_count == 0) {
            sleep_on(&came, 0);
        }
        p = came;
        came = p->next;
        came_count--;
        irq_restore(f);
        hear(p);
        if (need_resched) {                     /* the others want their turn, too */
            f = irq_off();
            schedule();
            irq_restore(f);
        }
    }
}

int inet_pid(void) { return worker->pid; }

/* When the first program wants to use it, or when there is a cable. A computer without either has no need for it. */
int inet_begin(void)
{
    struct parcel *all;
    struct proc *p;
    if (worker) {
        return 0;
    }
    p = proc_new("TCPIP", 0);
    if (p == NULL) {
        return E_NOMEM;
    }
    p->parent = 1;
    scopy(p->cwd, "C:\\", PATHMAX);
    all = (struct parcel *)kalloc(NPARCEL * sizeof(struct parcel));
    for (int i = 0; i < NPARCEL; i++) {
        put_back(&all[i]);
    }
    next_id = __in(PORT_RANDOM) % 32768 + 32768;
    worker = p;
    proc_start_kernel(p, inet_process);
    return 0;
}

/* ---------------------------------------------------------------- system calls */

static int good_ip(char *ip)
{
    return !bad_source(ip, 4) && ip[0] >= 0 && ip[0] <= 255 && ip[1] >= 0 && ip[1] <= 255
        && ip[2] >= 0 && ip[2] <= 255 && ip[3] >= 0 && ip[3] <= 255;
}

/* Not to be guessed, and none of those given out last: the other side may still remember the old connection, and would
   take the SYN of the new one for a late one of the old. */
static int random_port(void)
{
    int n;
    int i;
    do {
        n = __in(PORT_RANDOM) % 16384;
        n = FIRST_FREE + (n < 0 ? -n : n);
        for (i = 0; i < NRECENT && recent[i] != n; i++) {
        }
    } while (i < NRECENT);
    return n;
}

/* May this program have the port? One port can have several lines: one that listens and one for each connection, but all
   of the same program. A connection that is only remembered is in nobody's way unless it is the very same one. */
static int port_taken(int protocol, int port, char *ip, int other)
{
    for (int i = 0; i < NINET; i++) {
        struct inport *p = &inports[i];
        if (in_use(p) != protocol || p->port != port) {
            continue;
        }
        if (p->until ? ip && p->other == other && same_ip(p->ip, ip)
            : p->pid != this_program->pid || (ip ? p->bound && p->other == other && same_ip(p->ip, ip) : !p->bound)) {
            return 1;
        }
    }
    return 0;
}

/* Returns the place in the table. ip NULL: from anybody. */
int inet_open(int protocol, int port, char *ip, int other)
{
    struct inport *p;
    if (protocol != INET_ICMP && protocol != INET_TCP && protocol != INET_UDP || port < 0 || port > 65535
        || ip && (!good_ip(ip) || other < 1 || other > 65535)) {
        return E_INVALID;
    }
    if (inet_begin() < 0) {
        return E_NOMEM;
    }
    if (port && port_taken(protocol, port, ip, other)) {
        return E_EXISTS;
    }
    p = free_line();
    if (p == NULL) {
        return E_MANYOPEN;
    }
    while (port == 0) {
        port = random_port();                   /* there are always some left: the table is much shorter */
        if (find_line(protocol, port, nobody, 0) || port_taken(protocol, port, ip, other)) {
            port = 0;
        }
        else {
            recent[recent_at] = port;
            recent_at = (recent_at + 1) % NRECENT;
        }
    }
    kfill(p, 0, sizeof(struct inport) / 2);
    p->protocol = protocol;
    p->port = port;
    p->console = current->console;
    p->pid = this_program->pid;
    if (ip) {
        p->bound = 1;
        copy_ip(p->ip, ip);
        p->other = other;
    }
    return p - inports;
}

void inet_close(int index)
{
    struct inport *p = &inports[index];
    struct parcel *old;
    while ((old = fetch(p)) != NULL) {
        put_back(old);
    }
    if (p->protocol == INET_TCP && p->bound && p->state == TCP_TIME_WAIT) {
        p->pid = 0;
        p->until = ticks + LINGER;
        return;
    }
    if (p->protocol == INET_TCP && p->bound && p->state >= TCP_SYN_RECEIVED) {
        char from[4];
        own_ip(from, p->ip);
        tcp_head(out + IPHEAD, p->port, p->other, p->next, p->wanted, T_RST + T_ACK);
        ship(net_packet(0), from, p->ip, P_TCP, TTL, 20);
    }
    p->protocol = 0;
}

static int are_bytes(char *p, int count)
{
    while (count-- > 0) {
        if (*p < 0 || *p > 255) {
            return 0;
        }
        p++;
    }
    return 1;
}

/* Remembers how far a connection is. What is sent a second time changes nothing. */
static void note_numbers(struct inport *p, char *b, int length)
{
    char behind[4];
    if (b[13] / 4 % 2) {
        return;                                 /* it may be about another connection */
    }
    number_add(behind, b + 4, length - b[12] / 16 * 4 + b[13] % 2 + b[13] / 2 % 2);
    if (p->state <= TCP_LISTEN || b[13] / 2 % 2 || number_later(behind, p->next)) {
        copy_ip(p->next, behind);
    }
    if (b[13] / 16 % 2) {
        copy_ip(p->wanted, b + 8);
    }
}

int inet_send(int index, struct inetmsg *m)
{
    struct inport *p = &inports[index];
    struct packet *new;
    char *b = out + IPHEAD;
    char from[4];
    char to[4];
    int port = p->bound ? p->other : m->port;
    int ttl = m->ttl ? m->ttl : TTL;
    int length = m->length;                     /* another thread could change it while we wait for room */
    int head = p->protocol == INET_TCP ? 0 : 8;
    int way;
    if (length < 0 || length > INET_DATA - head || ttl < 1 || ttl > 255 || port < 0 || port > 65535
        || port == 0 && p->protocol != INET_ICMP || !p->bound && (p->protocol == INET_TCP || !good_ip(m->ip))) {
        return E_INVALID;
    }
    copy_ip(to, p->bound ? p->ip : m->ip);
    new = way_to(to) == WAY_LINE && serialip_wait() < 0 ? NULL : net_packet(1);
    if (new == NULL) {
        return E_INTR;
    }
    kcopy(b + head, m->data, length);           /* from here on nobody sleeps, so out[] is ours */
    way = way_to(to);
    if (!are_bytes(b + head, length) || p->protocol == INET_TCP && (length < 20 || b[12] / 16 < 5 || b[12] / 16 * 4 > length)) {
        net_free(new);
        return E_INVALID;
    }
    if (way == WAY_NOWHERE || way == WAY_DEAD || way != WAY_SELF && way != WAY_LINE && own_station() == 0) {
        net_free(new);
        return way == WAY_NOWHERE ? E_NOTFOUND : E_FAILED;
    }
    own_ip(from, to);
    if (p->protocol == INET_TCP) {
        wire_put(b, p->port);
        wire_put(b + 2, port);
        note_numbers(p, b, length);
    }
    else if (p->protocol == INET_UDP) {
        wire_put(b, p->port);
        wire_put(b + 2, port);
        wire_put(b + 4, 8 + length);
    }
    else {
        b[0] = 8;
        b[1] = 0;
        wire_put(b + 4, p->port);
        wire_put(b + 6, port);
    }
    ship(new, from, to, p->protocol, ttl, head + length);
    return 0;
}

/* Sleeps until a message comes, at most ms milliseconds, or for ever when ms is negative. 1 when there was one, else 0. */
int inet_receive(int index, struct inetmsg *m, int ms)
{
    struct inport *p = &inports[index];
    struct parcel *new;
    int f = irq_off();
    int until = ms < 0 ? NEVER : ticks + ms / 10 + (ms % 10 > 0);
    int result = 0;
    while (p->count == 0 && ticks < until && result == 0) {
        current->wake_at = until;
        result = sleep_on(p, 1);
        current->wake_at = 0;
    }
    irq_restore(f);
    new = result < 0 ? NULL : fetch(p);
    if (new == NULL) {
        return result;
    }
    kcopy(m, &new->m, sizeof(struct inetmsg) - INET_DATA + new->m.length);
    put_back(new);
    return 1;
}

int inet_state(int index, int state)
{
    struct inport *p = &inports[index];
    if (p->protocol != INET_TCP || state < TCP_CLOSED || state > TCP_TIME_WAIT || p->bound == (state == TCP_LISTEN)) {
        return E_INVALID;
    }
    p->state = state;
    return 0;
}

/* The ways out. The serial line is only there while it is switched on. */
static int tell_link(int index, struct inetlink *to)
{
    if (index > 2 || index == 2 && serialip_side() < 0) {
        return 0;
    }
    kfill(to, 0, sizeof(struct inetlink) / 2);
    to->mtu = MTU;
    if (index == 0) {
        scopy(to->name, "NET", sizeof(to->name));
        to->up = own_station() > 0;
        copy_ip(to->ip, network);
        to->ip[3] = own_station();
        to->mask[0] = to->mask[1] = to->mask[2] = 255;
        copy_ip(to->gateway, network);
        to->gateway[3] = 254;
    }
    else if (index == 2) {
        scopy(to->name, "SERIAL", sizeof(to->name));
        to->up = serialip_side() > 0;
        copy_ip(to->ip, line_net);
        to->ip[3] = serialip_side();
        to->mask[0] = to->mask[1] = to->mask[2] = 255;
        to->mask[3] = 252;
    }
    else {
        scopy(to->name, "LOOPBACK", sizeof(to->name));
        to->up = 1;
        copy_ip(to->ip, loopback);
        to->mask[0] = 255;
    }
    return 1;
}

static int tell_port(int index, struct inetport *to)
{
    for (int i = 0; i < NINET; i++) {
        struct inport *p = &inports[i];
        if (in_use(p) && index-- == 0) {
            to->protocol = p->protocol;
            to->port = p->port;
            copy_ip(to->ip, p->ip);
            to->other = p->other;
            to->state = p->state;
            to->waiting = p->count;
            to->pid = p->pid;
            return 1;
        }
    }
    return 0;
}

/* Asks or sets how datagrams go. value -1 only asks. Returns what holds now, or an error. */
int inet_route(int what, int value)
{
    int way;
    if (what == INET_WAY) {
        char *to = (char *)value;
        if (bad_source(to, 4)) {
            return E_INVALID;
        }
        way = way_to(to);
        return to[0] == 127 ? 1 : way == WAY_LINE || is_line(to) && way <= 0 ? 2 : 0;
    }
    if (what == INET_PASSED) {
        return passed;
    }
    if (what == INET_ROUTER && value >= -1 && value <= 1) {
        if (value >= 0) {
            routing = value;
        }
        return routing;
    }
    if (what == INET_VIA && value >= -1 && value < GATEWAY && (value <= 0 || value != own_station())) {
        if (value >= 0) {
            via = value;
        }
        return via;
    }
    return E_INVALID;
}

int inet_info(int what, int index, void *to)
{
    int size = what == INET_COUNTS ? sizeof(struct inetcounts) : what == INET_LINKS ? sizeof(struct inetlink) : sizeof(struct inetport);
    if (what < INET_COUNTS || what > INET_PORTS || index < 0 || bad_buffer(to, size)) {
        return E_INVALID;
    }
    if (what == INET_LINKS) {
        return tell_link(index, to);
    }
    if (what == INET_PORTS) {
        return tell_port(index, to);
    }
    if (index > 0) {
        return 0;
    }
    *(struct inetcounts *)to = counts;
    return 1;
}
