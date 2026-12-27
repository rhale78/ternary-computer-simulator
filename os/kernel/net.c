/* net.c - the network: frames from and to the controller U16, and the ports of programs.
 *
 * A frame carries one datagram. Its first four trytes are addresses, the rest is what the program wants to say:
 *
 *      [0] to station   [1] from station   [2] to port   [3] from port   [4...] data
 *
 * A station is a computer, a port is a mailbox of a program in it. Station 0 stands for everybody. Port 1 belongs
 * to the kernel itself, which answers PING and the question who is there, so even a computer where nobody types
 * can be found. Nothing here promises that a datagram arrives; <net.h> builds a reliable stream on top.
 *
 * Received frames are packets in the queue of a port, frames to be sent are packets in one queue for all. The
 * interrupt handler works on both queues, so everybody else touches them only with interrupts off. */
#include "kernel.h"

#define PORT_CONTROL  106
#define PORT_COMMAND  108
#define PORT_ADDRESS  109
#define PORT_LENGTH   110
#define PORT_STATUS   111
#define PORT_ERRORS   112
#define SEND          1
#define FETCH         -1
#define LISTEN        1         /* interrupt while a received frame waits in the chip */
#define TELL          3         /* interrupt while the sender is at rest */

#define NPACKET       54
#define SPARE         18        /* so many packets are kept for what arrives */
#define NPORT         9
#define QUEUE         9         /* datagrams that may wait at one port */
#define FIRST_FREE    101       /* ports above this are given to programs that do not care about the number */

struct queue  { struct packet *first; struct packet *last; int count; };
struct port   { int number; int console; struct queue arrived; };

static struct queue unused, outgoing;
static struct port ports[NPORT];
static struct netinfo state;    /* what netinfo() tells: counters and our name */
static int next_free;

static void put(struct queue *q, struct packet *p)
{
    p->next = NULL;
    if (q->count++ == 0) q->first = p;
    else q->last->next = p;
    q->last = p;
}

static struct packet *take(struct queue *q)
{
    struct packet *p = q->first;
    if (p == NULL) return NULL;
    q->first = p->next;
    q->count--;
    return p;
}

static void give_back(struct packet *p)
{
    put(&unused, p);
    if (unused.count == SPARE + 1) wakeup(&unused);
}

/* ---------------------------------------------------------------- the chip */

/* The chip copies a frame over the bus by itself and is quick about it: 120 moves for the longest one. Until it is done
   the packet belongs to it. (Until 2026-12-26 a copy took no time.) */
static void wait_for_copy(void)
{
    while (__trit(__in(PORT_STATUS), 3) == 1) {
    }
}

static void feed_chip(void)
{
    while (outgoing.count && __trit(__in(PORT_STATUS), 2) == 1) {
        struct packet *p = take(&outgoing);
        __out(PORT_ADDRESS, (int)p->data);
        __out(PORT_LENGTH, p->length);
        __out(PORT_COMMAND, SEND);
        wait_for_copy();
        state.sent++;
        give_back(p);
    }
    __out(PORT_CONTROL, outgoing.count ? LISTEN + TELL : LISTEN);
}

/* The chip forgets its counters when they are read, so they are added up here. */
static void look_for_errors(void)
{
    int errors = __in(PORT_ERRORS);
    state.damaged += errors % 27;
    state.lost += errors / 27;
}

/* ---------------------------------------------------------------- where datagrams go */

static struct port *find_port(int number)
{
    for (int i = 0; i < NPORT; i++) {
        if (ports[i].number == number) return &ports[i];
    }
    return NULL;
}

static void deliver(struct packet *p);

/* To the wire, or straight back when it is for ourselves. */
static void post(struct packet *p)
{
    int own = __in(PORT_STATION);
    p->data[1] = own;
    if (own == 0) give_back(p);
    else if (p->data[0] == own) deliver(p);
    else put(&outgoing, p);
}

static void turn_round(struct packet *p)
{
    int port = p->data[2];
    p->data[0] = p->data[1];
    p->data[2] = p->data[3];
    p->data[3] = port;
}

/* Port 1: what the kernel answers by itself. It never answers an answer, or two kernels would talk for ever. */
static void answer(struct packet *p)
{
    int question = p->length > NETHEAD ? p->data[NETHEAD] : 0;
    if (question == NET_PING) p->data[NETHEAD] = NET_PONG;
    else if (question == NET_WHO) {
        p->data[NETHEAD] = NET_IAM;
        scopy(p->data + NETHEAD + 1, state.name, sizeof(state.name));
        p->length = NETHEAD + 1 + slen(state.name);
    }
    else {
        give_back(p);
        return;
    }
    turn_round(p);
    post(p);
}

/* A datagram for this computer. If no program has the port open, an empty one goes back and says so; nobody
   answers an empty one, and nobody answers for a port when everybody was asked. */
static void deliver(struct packet *p)
{
    int number = p->length >= NETHEAD ? p->data[2] : 0;
    if (number == NET_INET) {                   /* TCP/IP: inet.c has ports of its own and answers for itself */
        p->local = FROM_NET;
        inet_arrive(p);
        return;
    }
    struct port *port = number > NET_KERNEL ? find_port(number) : NULL;
    if (number == NET_KERNEL) answer(p);
    else if (port && port->arrived.count < QUEUE) {
        put(&port->arrived, p);
        wakeup(port);
        con_stir(&consoles[port->console]);     /* its program may be waiting for a key or for this */
    }
    else if (port == NULL && number > NET_KERNEL && p->data[0] && p->length > NETHEAD) {
        turn_round(p);
        p->length = NETHEAD;
        post(p);
    }
    else {
        if (port) state.lost++;                 /* the program does not keep up */
        give_back(p);
    }
}

void net_interrupt(void)
{
    static struct packet nowhere;
    int length;
    while ((length = __in(PORT_LENGTH)) > 0) {
        struct packet *p = take(&unused);
        struct packet *to = p ? p : &nowhere;
        __out(PORT_ADDRESS, (int)to->data);
        __out(PORT_COMMAND, FETCH);
        wait_for_copy();
        if (p) {
            state.received++;
            p->length = length - 1;             /* without the check */
            deliver(p);
        }
        else state.lost++;
    }
    look_for_errors();
    feed_chip();
}

/* ---------------------------------------------------------------- system calls */

int net_info(struct netinfo *info)
{
    int f = irq_off();
    look_for_errors();
    state.station = __in(PORT_STATION);
    *info = state;
    irq_restore(f);
    return 0;
}

int net_name(char *name)
{
    int n = slen(name);
    if (n >= sizeof(state.name)) return E_INVALID;
    for (int i = 0; i < n; i++) {
        if (name[i] <= ' ' || name[i] == 127) return E_INVALID;
    }
    int f = irq_off();
    scopy(state.name, name, sizeof(state.name));
    irq_restore(f);
    return 0;
}

/* Gives a port to the program: the one with this number, or any for 0. Returns its place in the table. */
int net_open(int number)
{
    if (number < 0 || number == NET_KERNEL || number == NET_INET || number > 9841) return E_INVALID;
    if (number && find_port(number)) return E_EXISTS;
    struct port *port = find_port(0);
    if (port == NULL) return E_MANYOPEN;
    while (number == 0) {
        /* always another one: an answer that comes late must not reach the next program */
        next_free = next_free < FIRST_FREE || next_free == 9841 ? FIRST_FREE : next_free + 1;
        if (find_port(next_free) == NULL) number = next_free;
    }
    port->console = current->console;
    port->number = number;
    return port - ports;
}

void net_close(int index)
{
    struct packet *p;
    int f = irq_off();
    ports[index].number = 0;
    while ((p = take(&ports[index].arrived)) != NULL) give_back(p);
    irq_restore(f);
}

/* For inet.c. With `wait` it sleeps until there is one; without, some are left for everybody else. */
struct packet *net_packet(int wait)
{
    int f = irq_off();
    struct packet *p = NULL;
    int result = 0;
    while (wait && unused.count <= SPARE && result == 0) result = sleep_on(&unused, 1);
    if (result == 0 && unused.count > SPARE / 2) p = take(&unused);
    irq_restore(f);
    return p;
}

struct packet *net_arriving(void)
{
    int f = irq_off();
    struct packet *p = take(&unused);
    irq_restore(f);
    return p;
}

void net_free(struct packet *p)
{
    int f = irq_off();
    give_back(p);
    irq_restore(f);
}

void net_ship(struct packet *p, int station)
{
    int f = irq_off();
    p->data[0] = station;
    p->data[2] = p->data[3] = NET_INET;
    post(p);
    feed_chip();
    irq_restore(f);
}

/* The caller has looked at the length. It counts from before we sleep: another thread can change the message meanwhile. */
int net_send(int index, struct netmsg *m)
{
    int length = m->length;
    if (m->station < 0 || m->station > NET_STATIONS || m->port < 1 || m->port > 9841) return E_INVALID;
    if (__in(PORT_STATION) == 0) return E_FAILED;
    int f = irq_off();
    while (unused.count <= SPARE) {
        if (sleep_on(&unused, 1) < 0) {
            irq_restore(f);
            return E_INTR;
        }
    }
    struct packet *p = take(&unused);
    p->data[0] = m->station;
    p->data[2] = m->port;
    p->data[3] = ports[index].number;
    kcopy(p->data + NETHEAD, m->data, length);
    p->length = NETHEAD + length;
    post(p);
    feed_chip();
    irq_restore(f);
    return 0;
}

/* Sleeps until a datagram comes, at most ms milliseconds, or for ever when ms is negative. 1 when there was one, else 0. */
int net_receive(int index, struct netmsg *m, int ms)
{
    struct port *port = &ports[index];
    int f = irq_off();
    int until = ms < 0 ? NEVER : ticks + ms / 10 + (ms % 10 > 0);
    int result = 0;
    while (port->arrived.count == 0 && ticks < until && result == 0) {
        current->wake_at = until;
        result = sleep_on(port, 1);
        current->wake_at = 0;
    }
    struct packet *p = result < 0 ? NULL : take(&port->arrived);
    if (p) {
        m->station = p->data[1];
        m->port = p->data[3];
        m->length = p->length - NETHEAD;
        kcopy(m->data, p->data + NETHEAD, m->length);
        give_back(p);
        result = 1;
    }
    irq_restore(f);
    return result;
}

void net_init(void)
{
    struct packet *all = (struct packet *)kalloc(NPACKET * sizeof(struct packet));
    for (int i = 0; i < NPACKET; i++) give_back(&all[i]);
    __out(PORT_CONTROL, LISTEN);
}
