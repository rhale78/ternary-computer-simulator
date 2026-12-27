/* TRACERT - which computers pass a datagram on, on its way to another one?   TRACERT address
   Every datagram has a time to live. Each computer on the way takes one off, and the one that comes to 0 throws the datagram
   away and says so. So 1, 2, 3 ... make one after the other tell its address. */
#include <stdio.h>
#include <string.h>
#include <dos.h>
#include <inet.h>

#define MOST    30                         /* computers on the way */
#define TRIES   3
#define PATIENT 3000
#define PAUSE   110                        /* the gateway answers ten questions a second */

int main(int argc, char **argv)
{
    static struct inetmsg m;
    char ip[4];
    char text[16];
    int number = 0;
    int over = 0;
    int result;
    int handle;
    if (help_wanted(argc, argv, "TRACERT")) {
        return 0;
    }
    if (argc != 2) {
        fprintf(stderr, "TRACERT address, for example TRACERT 10.18.0.254 or TRACERT example.org\n");
        return 2;
    }
    if (!inet_address(argv[1], ip)) {
        if (stricmp(argv[1], "LOCALHOST") != 0 && !inet_plugged("")) {
            return 1;
        }
        result = inet_resolve(argv[1], ip);
        if (result < 0) {
            fprintf(stderr, "%s: %s\n", argv[1], inet_error(result));
            return 1;
        }
    }
    if (!inet_plugged(ip)) {
        return 1;
    }
    handle = dos_inetopen(INET_ICMP, 0, NULL, 0);
    if (handle < 0) {
        fprintf(stderr, "TRACERT: %s\n", inet_error(handle));
        return 1;
    }
    printf("The way to %s, at most %d computers:\n", inet_text(ip, text), MOST);
    for (int ttl = 1; ttl <= MOST && !over; ttl++) {
        char who[16] = "no answer";
        int refused = 0;
        printf("%2d", ttl);
        for (int i = 0; i < TRIES; i++) {
            int start = dos_millis();
            result = inet_echo(handle, ip, number++, ttl, PATIENT, &m);
            if (result < 0 && result != INET_TIMEOUT && m.error == 0) {
                printf("  %s\n", inet_error(result));
                dos_close(handle);
                return 1;
            }
            if (result == INET_TIMEOUT) {
                printf("       *");
                fflush(stdout);
                continue;
            }
            inet_text(m.ip, who);
            printf(" %4d ms", dos_millis() - start);
            fflush(stdout);
            if (result >= 0) {
                over = 1;                  /* it is the one we were looking for */
            } else if (m.error / 256 != 11) {
                refused = result;
                over = 2;
                break;
            }
            dos_sleep(PAUSE);
        }
        printf("  %s%s%s\n", who, refused ? " says: " : "", refused ? inet_error(refused) : "");
    }
    dos_close(handle);
    return over != 1;
}
