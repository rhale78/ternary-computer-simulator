/* TELNET - types at another computer.   TELNET address [port]
   As long as the other side does not want to echo, a line is typed here and goes when Enter is pressed. Then every key goes
   at once, and what is on the screen comes from there. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>
#include <inet.h>
#include "protocol.h"
#include "terminal.h"                      /* 2026-12-26: its screen and its keys are there now, for other programs, too */

#define PIECE 500
#define LINE  240
#define GLANCE 30                          /* milliseconds between two looks at the keyboard */

static struct tcp t;
static struct commands commands;
static char got[PIECE];
static char line[LINE];
static int  length;
static int  they_echo;
static int  ahead;                         /* we have agreed to OPTION_AHEAD: bit by bit, both directions */
static int  we_ahead;

static void tell(int verb, int option)
{
    char m[3];
    m[0] = IAC;
    m[1] = verb;
    m[2] = option;
    tcp_write(&t, m, 3);
}

/* Agrees to echo and to single characters, and to nothing else. An answer only to what changes something, or two such
   programs would answer each other for ever. */
static void agree(void)
{
    int option = commands.option;
    int *now = option == OPTION_ECHO ? &they_echo : &ahead;
    if (commands.verb == WILL || commands.verb == WONT) {
        int on = commands.verb == WILL;
        if (option != OPTION_ECHO && option != OPTION_AHEAD) {
            if (on) {
                tell(DONT, option);
            }
        } else if (*now != on) {
            *now = on;
            tell(on ? DO : DONT, option);
        }
    } else if (option == OPTION_AHEAD) {
        if (we_ahead != (commands.verb == DO)) {
            we_ahead = commands.verb == DO;
            tell(we_ahead ? WILL : WONT, option);
        }
    } else if (commands.verb == DO) {
        tell(WONT, option);
    }
}

/* What has come. 0: the other side has ended. */
static int hear(void)
{
    int count = tcp_read(&t, got, PIECE);
    int kept = 0;
    if (count <= 0) {
        printf(count ? "\n%s\n" : "\nThe other side has closed the connection\n", inet_error(count));
        return 0;
    }
    for (int i = 0; i < count; i++) {
        int c = next_byte(&commands, got[i]);
        if (c == GOT_OPTION) {
            agree();
        } else if (c > 0) {                /* 0 is only a filling */
            got[kept++] = c;
        }
    }
    terminal_show(got, kept, stdout);
    return 1;
}

static void send_text(const char *text, int count)
{
    char coded[3 * LINE];
    int size = inet_encode(coded, text, count, INET_TEXT);
    if (size > 0) {
        tcp_write(&t, coded, size);        /* no byte of UTF-8 is 255, so none looks like a command */
    }
}

/* One key while lines are typed here. */
static void edit(int c)
{
    if (c == KEY_ENTER || c == '\n') {
        putchar('\n');
        send_text(line, length);
        send_text("\r\n", 2);
        length = 0;
    } else if (c == KEY_BACKSPACE) {
        if (length > 0) {
            length--;
            fputs("\b \b", stdout);
        }
    } else if ((c >= ' ' || c == KEY_TAB) && c != 127 && length < LINE - 2) {
        line[length++] = c;
        putchar(c);
    }
    fflush(stdout);
}

/* 0: the user wants to leave. */
static int press(int key)
{
    char m[TERMINAL_KEY];
    int c = terminal_char(key);
    if (terminal_leaves(key)) {
        return 0;
    }
    if (!they_echo) {
        if (c == 3) {
            m[0] = IAC;
            m[1] = IP;
            length = 0;
            tcp_write(&t, m, 2);
        } else {
            edit(c);
        }
        return 1;
    }
    if (length > 0) {                      /* typed before the other side wanted single keys */
        send_text(line, length);
        length = 0;
    }
    if (c == KEY_ENTER || c == '\n') {
        send_text("\r\n", 2);
    } else {
        int count = terminal_key(key, m);
        if (count > 0) {
            tcp_write(&t, m, count);
        }
    }
    return 1;
}

int main(int argc, char **argv)
{
    char ip[4];
    char text[16];
    int port = argc == 3 ? atoi(argv[2]) : 23;
    int result;
    int going = 1;
    if (help_wanted(argc, argv, "TELNET")) {
        return 0;
    }
    if (argc < 2 || argc > 3 || port < 1 || port > 65535) {
        fprintf(stderr, "TELNET address [port], for example TELNET ANNA\n");
        return 2;
    }
    if (!isatty(0) || !isatty(1)) {
        fprintf(stderr, "TELNET needs the keyboard and the screen\n");
        return 2;
    }
    if (!inet_address(argv[1], ip) && stricmp(argv[1], "LOCALHOST") != 0 && !inet_plugged("")) {
        return 1;
    }
    result = inet_resolve(argv[1], ip);
    if (result == 0) {
        result = tcp_connect(&t, ip, port, 20000);
    }
    if (result < 0) {
        fprintf(stderr, "%s: %s\n", argv[1], inet_error(result));
        return 1;
    }
    printf("Connected with %s. F10 ends it.\nEverybody on the way can read what you type.\n", inet_text(ip, text));
    dos_breakmode(0);                      /* Ctrl+C is for the program there */
    while (going && t.error == 0) {
        int key;
        while (going && (key = dos_readkey(KEY_NOWAIT)) != 0) {
            going = press(key);
        }
        if (going && tcp_wait(&t, GLANCE)) {
            going = hear();
        }
    }
    dos_breakmode(1);
    printf("\e[0m");
    tcp_close(&t);
    return 0;
}
