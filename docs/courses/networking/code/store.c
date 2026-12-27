/* STORE - a small server that keeps words under names.   STORE [customers]
   The lines it understands:  SET name word   GET name   LIST   QUIT
   It ends after the given number of customers (default 2). */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>
#include <inet.h>

#define SLOTS 8

static char names[SLOTS][12];
static char words[SLOTS][40];

static int find(const char *name)
{
    int i;
    for (i = 0; i < SLOTS; i++) {
        if (names[i][0] != 0 && strcmp(names[i], name) == 0) {
            return i;
        }
    }
    return -1;
}

static void serve(struct tcp *t)
{
    char line[100];
    char word[14];      /* 11 letters, the two signs that end a line, and a 0 */
    char *rest;
    int i;
    int slot;

    tcp_puts(t, "STORE ready\r\n");
    while (tcp_gets(t, line, sizeof(line)) == 1) {
        rest = strchr(line, ' ');
        if (rest != NULL) {
            *rest = 0;
            rest++;
        }
        if (strcmp(line, "QUIT") == 0) {
            tcp_puts(t, "BYE\r\n");
            return;
        } else if (strcmp(line, "LIST") == 0) {
            for (i = 0; i < SLOTS; i++) {
                if (names[i][0] != 0) {
                    snprintf(word, sizeof(word), "%s\r\n", names[i]);
                    tcp_puts(t, word);
                }
            }
            tcp_puts(t, ".\r\n");
        } else if (strcmp(line, "GET") == 0 && rest != NULL) {
            slot = find(rest);
            if (slot < 0) {
                tcp_puts(t, "NONE\r\n");
            } else {
                tcp_puts(t, words[slot]);
                tcp_puts(t, "\r\n");
            }
        } else if (strcmp(line, "SET") == 0 && rest != NULL && strchr(rest, ' ') != NULL) {
            char *value = strchr(rest, ' ');
            *value = 0;
            value++;
            slot = find(rest);
            for (i = 0; slot < 0 && i < SLOTS; i++) {
                if (names[i][0] == 0) {
                    slot = i;
                }
            }
            if (slot < 0 || strlen(rest) > 11 || strlen(value) > 39) {
                tcp_puts(t, "ERROR no room\r\n");
            } else {
                strcpy(names[slot], rest);
                strcpy(words[slot], value);
                tcp_puts(t, "OK\r\n");
            }
        } else {
            tcp_puts(t, "ERROR what?\r\n");
        }
    }
}

int main(int argc, char **argv)
{
    static struct tcp t;
    char text[16];
    int customers = argc > 1 ? atoi(argv[1]) : 2;
    int listener = tcp_listen(7000);

    if (listener < 0) {
        printf("%s\n", inet_error(listener));
        return 1;
    }
    printf("STORE waits at port 7000 for %d customers\n", customers);
    while (customers-- > 0 && tcp_accept(listener, &t, -1) == 1) {
        printf("%s has called from port %d\n", inet_text(t.ip, text), t.port);
        serve(&t);
        tcp_close(&t);
    }
    dos_close(listener);
    return 0;
}
