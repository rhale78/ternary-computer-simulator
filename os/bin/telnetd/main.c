/* TELNETD - gives others a prompt on this computer.   TELNETD [port]
   For each visitor, one after the other, it starts COMMAND.EXE whose input and output are pipes. Threads wait at the pipes,
   so that the main one can look after the connection:

       connection -> main -> typist -> pipe -> COMMAND and its programs -> pipe -> reader -> main -> connection           */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>
#include <thread.h>
#include <inet.h>
#include <binary.h>
#include "../telnet/protocol.h"

#define PIECE  400
#define GLANCE 20                          /* milliseconds between two looks at the pipes */
#define SILENCE 60000                      /* then we ask whether the visitor is still there */
#define MARK   -9841                       /* the end of the output; no character */
#define MOST   60                          /* processes the kernel can have */

static struct tcp t;
static struct commands commands;
static struct bintext job;
static char typed[PIECE];                  /* on its way to the shell; belongs to the typist while typed_count is not 0 */
static int  typed_count;
static char shown[PIECE];                  /* and from it; belongs to main while shown_count is not 0 */
static int  shown_count;
static int  all_shown;
static int  over;                          /* the shell has ended */
static int  shell;
static int  in[2];
static int  out[2];
static sem_t something_typed;
static sem_t room_to_show;

static int typist(void *unused)
{
    while (1) {
        sem_wait(&something_typed);
        if (over) {
            return 0;
        }
        dos_write(in[1], typed, typed_count);
        typed_count = 0;
    }
}

static int reader(void *unused)
{
    while (1) {
        int count;
        sem_wait(&room_to_show);
        count = dos_read(out[0], shown, PIECE);
        for (int i = 0; over && i < count; i++) {
            if (shown[i] == MARK) {
                count = i;
                all_shown = 1;
            }
        }
        if (count <= 0) {
            all_shown = 1;
            return 0;
        }
        shown_count = count;
        if (all_shown) {
            return 0;
        }
    }
}

/* The shell may leave programs in the background that still have the pipe, so its end does not come by itself. */
static int watcher(void *unused)
{
    char mark = MARK;
    dos_wait(shell);
    over = 1;
    dos_write(out[1], &mark, 1);
    sem_post(&something_typed);
    return 0;
}

/* Ends what the shell has started, and with `all` the shell too. */
static void stop_programs(int all)
{
    static int found[MOST];
    struct procinfo info;
    int count = 1;
    int before;
    found[0] = shell;
    do {                                   /* children, their children, and so on */
        before = count;
        for (int i = 0; dos_procinfo(i, &info) > 0; i++) {
            int known = 0;
            int ours = 0;
            for (int k = 0; k < count; k++) {
                known |= found[k] == info.pid;
                ours |= found[k] == info.parent;
            }
            if (ours && !known && count < MOST) {
                found[count++] = info.pid;
            }
        }
    } while (count > before);
    for (int i = all ? 0 : 1; i < count; i++) {
        dos_kill(found[i]);
    }
}

static void refuse(int verb, int option)
{
    char m[3];
    m[0] = IAC;
    m[1] = verb;
    m[2] = option;
    tcp_write(&t, m, 3);
}

/* What the visitor has typed. 0: the connection has gone. */
static int hear(void)
{
    static char got[PIECE];
    static char bytes[PIECE + 3];
    static int waiting;
    static int after_cr;
    int room = PIECE - 3;
    int count;
    if (commands.verb < 0) {               /* a new visitor */
        commands.verb = waiting = after_cr = 0;
    }
    count = tcp_read(&t, got, room - waiting);
    if (count <= 0) {
        return 0;
    }
    for (int i = 0; i < count; i++) {
        int c = next_byte(&commands, got[i]);
        if (c == GOT_OPTION && commands.verb == DO) {
            refuse(WONT, commands.option);
        } else if (c == GOT_OPTION && commands.verb == WILL) {
            refuse(DONT, commands.option);
        } else if (c == GOT_COMMAND && commands.verb == IP || c == 3) {
            stop_programs(0);
        } else if (c > 0 && !(c == '\n' && after_cr)) {
            bytes[waiting++] = c == '\r' ? '\n' : c;         /* the end of a line is \r\n, \r0 or only \n */
        }
        if (c >= 0) {
            after_cr = c == '\r';
        }
    }
    count = bin_read_text(typed, PIECE, bytes, waiting, &job);
    waiting -= job.taken;
    memmove(bytes, bytes + job.taken, waiting);
    if (count > 0) {
        typed_count = count;
        sem_post(&something_typed);
    }
    return 1;
}

static void send_shown(void)
{
    static char coded[3 * PIECE];
    int size;
    for (int i = 0; i < shown_count; i++) {
        if (shown[i] < 0) {
            shown[i] = '?';
        }
    }
    size = inet_encode(coded, shown, shown_count, INET_LINES);
    shown_count = 0;
    sem_post(&room_to_show);
    tcp_write(&t, coded, size);
}

/* Ctrl+C at our own keyboard. The programs of the visitor have to end with us, so we do not simply die. */
static int wants_end(void)
{
    int key;
    while (isatty(0) && (key = dos_readkey(KEY_NOWAIT)) != 0) {
        if (key < 0 || HAS_CTRL(key) && KEY_CODE(key) == 'C') {
            return 1;
        }
    }
    return 0;
}

/* 0: TELNETD is to end. */
static int visit(void)
{
    char *argv[3] = { "COMMAND", "/T", NULL };
    int handles[3];
    int threads[3];
    int here = 1;
    int stay = 1;
    int heard = dos_millis();
    if (dos_pipe(in) < 0) {
        tcp_puts(&t, "There is no room for a visitor now\r\n");
        return 1;
    }
    if (dos_pipe(out) < 0) {
        dos_close(in[0]);
        dos_close(in[1]);
        tcp_puts(&t, "There is no room for a visitor now\r\n");
        return 1;
    }
    memset(&commands, 0, sizeof(commands));
    commands.verb = -1;
    memset(&job, 0, sizeof(job));
    job.code = TEXT_UTF8;
    job.replace = '?';
    typed_count = shown_count = all_shown = over = 0;
    something_typed.count = 0;
    room_to_show.count = 1;
    handles[0] = in[0];
    handles[1] = handles[2] = out[1];
    tcp_puts(&t, "TernDOS. You type at another computer now, and what you do happens there.\r\nEXIT ends it.\r\n");
    shell = spawn_with("C:\\COMMAND.EXE", argv, SPAWN_BACKGROUND, handles);
    dos_close(in[0]);
    if (shell < 0) {
        tcp_puts(&t, "COMMAND.EXE cannot be started\r\n");
        dos_close(in[1]);
        dos_close(out[0]);
        dos_close(out[1]);
        return 1;
    }
    threads[0] = thread_start(typist, NULL);
    threads[1] = thread_start(reader, NULL);
    threads[2] = thread_start(watcher, NULL);
    if (threads[0] < 0 || threads[1] < 0 || threads[2] < 0) {
        fprintf(stderr, "TELNETD: there is no memory for a visitor\n");
        stop_programs(1);
        exit(1);
    }
    while (here && !(all_shown && shown_count == 0)) {
        if (shown_count) {
            send_shown();
            heard = dos_millis();
        }
        if (typed_count == 0 && tcp_wait(&t, shown_count ? 0 : GLANCE)) {
            here = hear();
            heard = dos_millis();
        } else if (typed_count) {
            tcp_flush(&t);
            dos_sleep(GLANCE);
        }
        if (dos_millis() - heard > SILENCE) {
            char m[2];
            m[0] = IAC;
            m[1] = NOP;
            tcp_write(&t, m, 2);           /* when nobody confirms that, the connection breaks */
            heard = dos_millis();
        }
        if (wants_end()) {
            here = stay = 0;
        }
        here = here && t.error == 0;
    }
    if (!over) {
        stop_programs(1);
    }
    while (!all_shown || shown_count) {    /* the reader must not wait for us */
        if (shown_count) {
            shown_count = 0;
            sem_post(&room_to_show);
        }
        dos_sleep(GLANCE);
    }
    for (int i = 0; i < 3; i++) {
        thread_join(threads[i]);
    }
    dos_close(in[1]);
    dos_close(out[0]);
    dos_close(out[1]);
    return stay;
}

int main(int argc, char **argv)
{
    char ip[4];
    char text[16];
    int port = argc == 2 ? atoi(argv[1]) : 23;
    int listener;
    int stay = 1;
    int result = 0;
    if (help_wanted(argc, argv, "TELNETD")) {
        return 0;
    }
    if (argc > 2 || port < 1 || port > 65535) {
        fprintf(stderr, "TELNETD [port]\n");
        return 2;
    }
    listener = tcp_listen(port);
    if (listener < 0) {
        fprintf(stderr, "TELNETD: %s\n", inet_error(listener));
        return 1;
    }
    inet_own(ip);
    printf("%s, port %d: everybody on the network can come in now without\n"
           "a password and do all that you can do here: read, change and delete files.\nOne visitor at a time. Ctrl+C ends it.\n",
           inet_text(ip, text), port);
    dos_breakmode(0);
    while (stay && (result = tcp_accept(listener, &t, 200)) >= 0) {
        if (result == 1) {
            printf("%s has come\n", inet_text(t.ip, text));
            t.patience = 20000;
            stay = visit();
            printf("%s has gone\n", inet_text(t.ip, text));
            tcp_close(&t);
        }
        stay = stay && !wants_end();
    }
    dos_close(listener);
    if (result < 0) {
        fprintf(stderr, "TELNETD: %s\n", inet_error(result));
    }
    return result < 0;
}
