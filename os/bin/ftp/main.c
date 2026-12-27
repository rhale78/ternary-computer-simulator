/* FTP - gets files from another computer and puts files there.   FTP address [user]   (RFC 959) */
#include <ctype.h>
#include <inet.h>
#include "../net/part.c"                   /* a file on its way in */

#define TEXT 400

static struct tcp c;                       /* the commands */
static struct tcp d;                       /* the files */
static int  how = -1;                      /* INET_BYTES, INET_LINES, or -1: the name of the file decides */
static char answer[TEXT];                  /* the last line the server has said */

static void show(const char *text)
{
    while (*text) {
        putchar(*text < ' ' || *text == 127 ? ' ' : *text);          /* nobody else moves our cursor */
        text++;
    }
    putchar('\n');
}

/* The number of the answer, or 0 when the connection has gone. An answer of several lines begins with "220-". */
static int listen_to(void)
{
    int code = 0;
    do {
        int result = tcp_gets(&c, answer, TEXT);
        if (result <= 0) {
            printf("The server has gone: %s\n", result ? inet_error(result) : "it has closed the connection");
            tcp_abort(&c);
            return 0;
        }
        show(answer);
        if (isdigit(answer[0]) && isdigit(answer[1]) && isdigit(answer[2]) && (code == 0 || atoi(answer) == code)) {
            code = atoi(answer);
            if (answer[3] != '-') {
                return code;
            }
        }
    } while (1);
}

static int say(const char *command, const char *what)
{
    static char text[TEXT];
    snprintf(text, TEXT, *what ? "%s %s\r\n" : "%s\r\n", command, what);
    if (strpbrk(what, "\r\n") || tcp_puts(&c, text) < 0) {
        return 0;
    }
    return listen_to();
}

/* The server tells a port for the second connection. Its address we know already, whatever it says. */
static int open_data(void)
{
    char *p;
    int numbers[6];
    int result;
    if (say("PASV", "") != 227) {
        return 0;
    }
    p = answer + 3;
    while (*p && !isdigit(*p)) {
        p++;
    }
    for (int i = 0; i < 6; i++) {
        numbers[i] = isdigit(*p) ? strtol(p, &p, 10) : -1;
        if (numbers[i] < 0 || numbers[i] > 255 || i < 5 && *p++ != ',') {
            printf("The server has told no port\n");
            return 0;
        }
    }
    result = tcp_connect(&d, c.ip, numbers[4] * 256 + numbers[5], 20000);
    if (result < 0) {
        printf("The second connection: %s\n", inet_error(result));
        return 0;
    }
    return 1;
}

/* Opens the second connection and says the command. 1: the file may go. */
static int begin(const char *command, const char *what, int type)
{
    int code;
    if (say("TYPE", type == INET_BYTES ? "I" : "A") != 200 || !open_data()) {
        return 0;
    }
    code = say(command, what);
    if (code / 100 != 1) {
        tcp_abort(&d);
        return 0;
    }
    return 1;
}

static int type_for(const char *name)
{
    return how >= 0 ? how : inet_kind(name) == INET_TEXT ? INET_LINES : INET_BYTES;
}

static void dir(const char *path)
{
    if (begin("LIST", path, INET_LINES)) {
        static char line[TEXT];
        while (tcp_gets(&d, line, TEXT) > 0) {
            show(line);
        }
        tcp_close(&d);
        listen_to();
    }
}

static void get(const char *from, const char *to)
{
    static struct part part;
    char why[LINE];
    char full[PATH_MAX];
    int count;
    if (*to == 0) {
        to = path_name(from);
    }
    path_full(full, to);
    if (path_isdir(full)) {
        path_join(full, full, path_name(from));
    }
    if (!part_begin(&part, full, why)) {
        printf("%s: %s\n", full, why);
        return;
    }
    if (!begin("RETR", from, type_for(from))) {
        part_give_up(&part);
        return;
    }
    count = tcp_take(&d, part.file, type_for(from));
    if (count < 0) {
        tcp_abort(&d);
    } else {
        tcp_close(&d);
    }
    if (listen_to() / 100 != 2 || count < 0) {
        part_give_up(&part);
        printf("%s has not come completely%s%s\n", from, count < 0 ? ": " : "", count < 0 ? inet_error(count) : "");
    } else if (!part_finish(&part, why)) {
        printf("%s: %s\n", full, why);
    } else {
        printf("%s, %d trytes\n", full, count);
    }
}

static void put(const char *from, const char *to)
{
    int type = type_for(from);
    int count;
    FILE *f = path_isdir(from) ? NULL : fopen(from, "r");
    if (f == NULL) {
        printf("%s cannot be read\n", from);
        return;
    }
    count = inet_measure(f, type);
    if (count < 0) {
        printf(count == E_INVALID ? "%s has trytes that are no bytes. CONVERT makes a .TRB file of it\n" : "%s cannot be read\n", from);
    } else if (begin("STOR", *to ? to : path_name(from), type)) {
        count = tcp_put(&d, f, type);
        if (count < 0) {
            tcp_abort(&d);
        } else {
            count = tcp_close(&d) < 0 ? -1 : count;
        }
        if (listen_to() / 100 == 2 && count >= 0) {
            printf("%d bytes sent\n", count);
        } else {
            printf("%s has not arrived\n", from);
        }
    }
    fclose(f);
}

/* 0: it was the last one. */
static int obey(char *line)
{
    char *words[3] = { "", "", "" };
    int count = 0;
    for (char *p = strtok(line, " \t"); p && count < 3; p = strtok(NULL, " \t")) {
        words[count++] = p;
    }
    if (count == 0) {
        return 1;
    }
    if (stricmp(words[0], "QUIT") == 0 || stricmp(words[0], "EXIT") == 0 || stricmp(words[0], "BYE") == 0) {
        return 0;
    }
    if (stricmp(words[0], "DIR") == 0 || stricmp(words[0], "LS") == 0) {
        dir(words[1]);
    } else if (stricmp(words[0], "CD") == 0 && count > 1) {
        say("CWD", words[1]);
    } else if (stricmp(words[0], "PWD") == 0 || stricmp(words[0], "CD") == 0) {
        say("PWD", "");
    } else if (stricmp(words[0], "MD") == 0 && count > 1) {
        say("MKD", words[1]);
    } else if (stricmp(words[0], "GET") == 0 && count > 1) {
        get(words[1], words[2]);
    } else if (stricmp(words[0], "PUT") == 0 && count > 1) {
        put(words[1], words[2]);
    } else if (stricmp(words[0], "TEXT") == 0) {
        how = INET_LINES;
    } else if (stricmp(words[0], "BYTES") == 0) {
        how = INET_BYTES;
    } else if (stricmp(words[0], "AUTO") == 0) {
        how = -1;
    } else {
        printf("DIR [path]  CD path  PWD  GET path [to]  PUT file [to]  MD path  QUIT\n"
               "TEXT  BYTES  AUTO: how files are sent. AUTO goes by the ending of the name\n");
    }
    return 1;
}

/* A line from the keyboard that does not show, or an ordinary one from a file. */
static void read_password(char *to, int size)
{
    int length = 0;
    int key;
    if (!isatty(0)) {
        if (fgets(to, size, stdin) == NULL) {
            *to = 0;
        }
        to[strcspn(to, "\n")] = 0;
        return;
    }
    fflush(stdout);
    while ((key = KEY_CHAR(dos_readkey(KEY_WAIT))) != KEY_ENTER && key != '\n') {
        if (key == KEY_BACKSPACE && length > 0) {
            length--;
        } else if (key >= ' ' && length < size - 1) {
            to[length++] = key;
        }
    }
    to[length] = 0;
    putchar('\n');
}

static int log_in(char *user)
{
    char password[81];
    int code = say("USER", user ? user : "anonymous");
    if (code == 331) {
        if (user) {
            printf("Password (everybody on the way can read it): ");
            read_password(password, sizeof(password));
        } else {
            strcpy(password, "guest");
        }
        code = say("PASS", password);
        memset(password, 0, sizeof(password));
    }
    return code / 100 == 2;
}

int main(int argc, char **argv)
{
    static char line[TEXT];
    char ip[4];
    int result;
    if (help_wanted(argc, argv, "FTP")) {
        return 0;
    }
    if (argc < 2 || argc > 3) {
        fprintf(stderr, "FTP address [user], for example FTP ANNA\n");
        return 2;
    }
    if (!inet_address(argv[1], ip) && stricmp(argv[1], "LOCALHOST") != 0 && !inet_plugged("")) {
        return 1;
    }
    result = inet_resolve(argv[1], ip);
    if (result == 0) {
        result = tcp_connect(&c, ip, 21, 20000);
    }
    if (result < 0) {
        fprintf(stderr, "%s: %s\n", argv[1], inet_error(result));
        return 1;
    }
    if (listen_to() != 220 || !log_in(argv[2])) {
        tcp_close(&c);
        return 1;
    }
    while (c.error == 0) {
        printf("ftp> ");
        fflush(stdout);
        if (fgets(line, TEXT, stdin) == NULL) {
            break;
        }
        line[strcspn(line, "\n")] = 0;
        if (!obey(line)) {
            break;
        }
    }
    if (c.error == 0) {
        say("QUIT", "");
        tcp_close(&c);
    }
    return 0;
}
