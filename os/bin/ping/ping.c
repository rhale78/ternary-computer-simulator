/* PING - does another computer answer, and how fast?   PING station|address|name [times]
   A station is asked by the kernel's own protocol, everything else by ICMP. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>
#include <net.h>
#include <inet.h>

#define SIZE    81                         /* trytes of data that go there and come back */
#define PATIENT 5000                       /* milliseconds; a computer whose circuits are being computed is slow */
#define PAUSE   500

/* Sends one question and waits for its answer. Returns the milliseconds, or -1 when nothing came, or an error below that. */
static int once(int handle, int station, int number)
{
    static struct netmsg m;
    int start;
    int gone;
    m.station = station;
    m.port = NET_KERNEL;
    m.length = SIZE;
    m.data[0] = NET_PING;
    m.data[1] = number;
    for (int i = 2; i < SIZE; i++) {
        m.data[i] = i * i + number;
    }
    start = dos_millis();
    if (dos_netsend(handle, &m) < 0) {
        return -1;
    }
    while ((gone = dos_millis() - start) < PATIENT) {
        int result = dos_netrecv(handle, &m, PATIENT - gone);
        int right = result == 1 && m.station == station && m.length == SIZE && m.data[0] == NET_PONG && m.data[1] == number;
        if (result < 0) {
            return result - 1;
        }
        for (int i = 2; right && i < SIZE; i++) {
            right = m.data[i] == i * i + number;
        }
        if (right) {
            return dos_millis() - start;
        }
    }
    return -1;
}

/* PING 10.18.0.2, PING ANNA, PING example.org */
static int ping_address(const char *who, int times)
{
    static struct inetmsg m;
    char ip[4];
    char text[16];
    int answers = 0;
    int result = 0;
    int handle;
    if (!inet_address(who, ip)) {
        if (stricmp(who, "LOCALHOST") != 0 && !net_plugged()) {
            return 1;
        }
        result = inet_resolve(who, ip);
    }
    if (result == INET_NONAME && strchr(who, '.') == NULL) {
        fprintf(stderr, "Nobody here is called %s. NET shows who is there\n", who);
        return 1;
    }
    if (result < 0) {
        fprintf(stderr, "%s: %s\n", who, inet_error(result));
        return 1;
    }
    if (!inet_plugged(ip)) {
        return 1;
    }
    handle = dos_inetopen(INET_ICMP, 0, NULL, 0);
    if (handle < 0) {
        fprintf(stderr, "PING: %s\n", inet_error(handle));
        return 1;
    }
    for (int i = 0; i < times; i++) {
        result = inet_echo(handle, ip, i, 64, PATIENT, &m);
        if (result >= 0) {
            answers++;
            printf("%s answers: %d bytes there and back in %d ms, time to live %d\n", inet_text(ip, text), INET_ECHO, result, m.ttl);
        } else if (m.error) {
            printf("%s says: %s\n", inet_text(m.ip, text), m.error / 256 == 11 ? "the way is too long" : inet_error(result));
        } else if (result == INET_TIMEOUT) {
            printf("No answer from %s\n", inet_text(ip, text));
        } else {
            printf("%s: %s\n", inet_text(ip, text), inet_error(result));
            break;                                 /* it did not even begin */
        }
        if (i < times - 1 && result != INET_TIMEOUT) {
            dos_sleep(PAUSE);
        }
    }
    printf("%d sent, %d answered\n", times, answers);
    dos_close(handle);
    return answers == 0;
}

int main(int argc, char **argv)
{
    int times = argc == 3 ? atoi(argv[2]) : 4;
    int answers = 0;
    int station;
    int handle;
    if (help_wanted(argc, argv, "PING")) {
        return 0;
    }
    if (argc < 2 || argc > 3 || times < 1 || times > 9841) {
        fprintf(stderr, "PING address [times], for example PING 2, PING ANNA or PING 10.18.0.254\n");
        return 2;
    }
    if (argv[1][strspn(argv[1], "0123456789")]) {
        return ping_address(argv[1], times);
    }
    if (!net_plugged()) {
        return 1;
    }
    station = net_find(argv[1]);
    if (station < 0) {
        fprintf(stderr, "Stations have the numbers 1 to 13, not %s\n", argv[1]);
        return 1;
    }
    handle = dos_netopen(0);
    if (handle < 0) {
        fprintf(stderr, "PING: %s\n", strerror(handle));
        return 1;
    }
    for (int i = 0; i < times; i++) {
        int result = once(handle, station, i);
        if (result < -1) {
            break;
        }
        if (result < 0) {
            printf("No answer from station %d\n", station);
        } else {
            answers++;
            printf("Station %d answers: %d trytes there and back in %d ms\n", station, SIZE, result);
            if (i < times - 1) {
                dos_sleep(PAUSE);
            }
        }
    }
    printf("%d sent, %d answered\n", times, answers);
    dos_close(handle);
    return answers == 0;
}
