/* FTPD - lets others list and get the files of one directory with FTP, and with /W put files there.   FTPD folder [/W]
   RFC 959, only with PASV: the client opens the second connection. The other way (PORT) a client could make this computer
   connect with a third one. One client after the other. */
#include <stdarg.h>
#include <inet.h>
#include "../net/part.c"                   /* a file on its way in */

#define PATIENT  300000                    /* milliseconds without a command */
#define OPENING  10000                     /* for the second connection */

static char root[PATH_MAX];
static int  writable;
static struct tcp c;                       /* the commands */
static struct tcp d;                       /* the files */
static int  ready;                         /* d is connected */
static int  how;                           /* INET_BYTES or INET_LINES */
static char here[PATH_MAX];                /* where the client is, below root: "" or A\B */
static char who[16];

static int reply(const char *format, ...)
{
    char text[LINE + 40];
    va_list args;
    va_start(args, format);
    vsnprintf(text, sizeof(text) - 2, format, args);
    va_end(args);
    strcat(text, "\r\n");
    return tcp_puts(&c, text);
}

/* What the client means by a path: from here, or from root when it begins with /. .. leads up, but not out of root.
   inside begins at root and full at the drive. */
static int resolve(const char *path, char *inside, char *full)
{
    strcpy(inside, *path == '/' || *path == '\\' ? "" : here);
    while (*path) {
        int length = strcspn(path, "/\\");
        int used = strlen(inside);
        if (length == 2 && path[0] == '.' && path[1] == '.') {
            char *last = strrchr(inside, '\\');
            if (used == 0) {
                return 0;
            }
            *(last ? last : inside) = 0;
        } else if (length > 1 || length == 1 && *path != '.') {
            if (used + length + 2 > PATH_MAX) {
                return 0;
            }
            if (used) {
                inside[used++] = '\\';
            }
            memcpy(inside + used, path, length);
            inside[used + length] = 0;
        }
        path += length;
        path += *path != 0;
    }
    return path_inside(root, inside, full) && !path_hidden(root, inside);
}

static void open_data(void)
{
    char ip[4];
    int until = dos_millis() + OPENING;
    int listener;
    int port;
    int left;
    if (ready) {
        tcp_abort(&d);
        ready = 0;
    }
    inet_own_to(ip, c.ip);
    do {
        port = 49152 + abs(dos_random() % 16384);
        listener = tcp_listen(port);
    } while (listener == E_EXISTS);
    if (listener < 0) {
        reply("425 %s", inet_error(listener));
        return;
    }
    reply("227 Entering Passive Mode (%d,%d,%d,%d,%d,%d)", ip[0], ip[1], ip[2], ip[3], port / 256, port % 256);
    tcp_flush(&c);                         /* nobody looks after c while we wait for d */
    while (!ready && (left = until - dos_millis()) > 0 && tcp_accept(listener, &d, left) == 1) {
        if (memcmp(d.ip, c.ip, 4) == 0) {
            ready = 1;
        } else {
            tcp_abort(&d);                 /* somebody else who wants to have the file */
        }
    }
    dos_close(listener);
}

/* Before a transfer. The client waits for this answer, and it must arrive before we care only for d. */
static int begin(const char *what)
{
    if (!ready) {
        reply("425 Use PASV first");
        return 0;
    }
    reply("150 %s", what);
    tcp_flush(&c);
    return 1;
}

/* After it. count: an error, or how much. */
static void finish(int count)
{
    ready = 0;
    if (count < 0) {
        tcp_abort(&d);                     /* an end in order would say that this was all */
        reply("426 %s", inet_error(count));
        return;
    }
    count = tcp_close(&d);
    if (count < 0) {
        reply("426 %s", inet_error(count));
    } else {
        reply("226 Done");
    }
}

static int show_entry(const struct dirent *entry, const char *name, int names)
{
    static const char *const months = "JanFebMarAprMayJunJulAugSepOctNovDec";
    char text[120];
    int month = entry->date / 100 % 100;
    if (names) {
        sprintf(text, "%s\r\n", name);
    } else {
        month = month < 1 || month > 12 ? 1 : month;
        sprintf(text, "%s 1 tern tern %9d %.3s %2d  %04d %s\r\n", __trit(entry->attr, 0) == 1 ? "drwxr-xr-x" : "-rw-r--r--",
            entry->size, months + 3 * (month - 1), entry->date % 100, entry->date / 10000, name);
    }
    return tcp_puts(&d, text);
}

static void list(const char *path, int names)
{
    struct dirent entry;
    char inside[PATH_MAX];
    char full[PATH_MAX];
    char name[17];
    int index = 0;
    int result = 0;
    if (*path == '-') {                    /* LIST -la, as clients like to send it */
        path = "";
    }
    if (!resolve(path, inside, full) || !path_isdir(full) && dos_stat(full, &entry) < 0) {
        reply("550 There is no such file or directory");
        return;
    }
    if (!begin("The list follows")) {
        return;
    }
    if (!path_isdir(full)) {
        entry_name(&entry, name);
        result = show_entry(&entry, name, names);
    } else {
        while (result >= 0 && dos_readdir(full, index++, &entry) > 0) {
            if (__trit(entry.attr, 2) != 1) {
                entry_name(&entry, name);
                result = show_entry(&entry, name, names);
            }
        }
    }
    finish(result);
}

/* Opens a file for reading, or answers why not. */
static FILE *open_file(const char *path, char *inside)
{
    char full[PATH_MAX];
    struct dirent entry;
    FILE *f = NULL;
    if (resolve(path, inside, full) && !path_isdir(full) && dos_stat(full, &entry) >= 0) {
        f = fopen(full, "r");
    }
    if (f == NULL) {
        reply("550 There is no such file");
    }
    return f;
}

static void send_file(const char *path, int only_size)
{
    char inside[PATH_MAX];
    int count;
    FILE *f = open_file(path, inside);
    if (f == NULL) {
        return;
    }
    count = inet_measure(f, how);
    if (count < 0) {
        reply(count == E_INVALID ? "550 This file has trytes that are no bytes. CONVERT makes a .TRB of it" : "550 %s", inet_error(count));
    } else if (only_size) {
        reply("213 %d", count);
    } else if (begin("The file follows")) {
        count = tcp_put(&d, f, how);
        finish(count);
        printf("%s has got %s, %d bytes\n", who, inside, count < 0 ? 0 : count);
    }
    fclose(f);
}

static void take_file(const char *path)
{
    static struct part part;
    char inside[PATH_MAX];
    char full[PATH_MAX];
    char why[LINE];
    int count;
    if (!writable) {
        reply("550 This directory is for reading only");
        return;
    }
    if (!resolve(path, inside, full) || *inside == 0) {
        reply("553 That name is not allowed");
        return;
    }
    if (!part_begin(&part, full, why)) {
        reply("553 %s", why);
        return;
    }
    if (!begin("Send it")) {
        part_give_up(&part);
        return;
    }
    count = tcp_take(&d, part.file, how);
    if (count < 0) {
        part_give_up(&part);
        printf("%s has stopped in the middle of %s\n", who, inside);
        finish(count);
    } else if (!part_finish(&part, why)) {
        finish(0);
        reply("552 %s", why);
    } else {
        finish(0);
        printf("%s has put %s, %d trytes\n", who, inside, count);
    }
}

static void change(const char *path)
{
    char inside[PATH_MAX];
    char full[PATH_MAX];
    if (!resolve(path, inside, full) || !path_isdir(full)) {
        reply("550 There is no such directory");
        return;
    }
    strcpy(here, inside);
    reply("250 Here we are");
}

static void show_here(void)
{
    char path[PATH_MAX];
    strcpy(path, here);
    for (char *p = path; *p; p++) {
        *p = *p == '\\' ? '/' : *p;
    }
    reply("257 \"/%s\"", path);
}

static void make_directory(const char *path)
{
    char inside[PATH_MAX];
    char full[PATH_MAX];
    if (!writable) {
        reply("550 This directory is for reading only");
    } else if (!resolve(path, inside, full) || *inside == 0 || dos_mkdir(full) < 0) {
        reply("550 That cannot be made");
    } else {
        reply("257 Done");
    }
}

/* One command. 0: it was the last one. */
static int obey(char *line)
{
    char *rest = line + strcspn(line, " ");
    if (*rest) {
        *rest++ = 0;
    }
    if (stricmp(line, "QUIT") == 0) {
        reply("221 Goodbye");
        return 0;
    }
    if (stricmp(line, "USER") == 0) {
        reply("331 Any password will do. It travels readable, so send none that matters");
    } else if (stricmp(line, "PASS") == 0) {
        reply("230 Come in");
    } else if (stricmp(line, "SYST") == 0) {
        reply("215 UNIX Type: L8");               /* the form of our lists. This is what clients look at */
    } else if (stricmp(line, "FEAT") == 0) {
        reply("211-These:\r\n PASV\r\n SIZE\r\n UTF8\r\n211 End");
    } else if (stricmp(line, "NOOP") == 0) {
        reply("200 Yes");
    } else if (stricmp(line, "TYPE") == 0 && (toupper(*rest) == 'A' || toupper(*rest) == 'I')) {
        how = toupper(*rest) == 'A' ? INET_LINES : INET_BYTES;
        reply(how == INET_LINES ? "200 Texts" : "200 Bytes");
    } else if (stricmp(line, "MODE") == 0 && toupper(*rest) == 'S' || stricmp(line, "STRU") == 0 && toupper(*rest) == 'F') {
        reply("200 Yes");
    } else if (stricmp(line, "PASV") == 0) {
        open_data();
    } else if (stricmp(line, "PORT") == 0 || stricmp(line, "EPRT") == 0) {
        reply("502 Use PASV: this computer opens no connections for others");
    } else if (stricmp(line, "LIST") == 0 || stricmp(line, "NLST") == 0) {
        list(rest, toupper(*line) == 'N');
    } else if (stricmp(line, "RETR") == 0) {
        send_file(rest, 0);
    } else if (stricmp(line, "SIZE") == 0) {
        send_file(rest, 1);
    } else if (stricmp(line, "STOR") == 0) {
        take_file(rest);
    } else if (stricmp(line, "MKD") == 0) {
        make_directory(rest);
    } else if (stricmp(line, "CWD") == 0) {
        change(rest);
    } else if (stricmp(line, "CDUP") == 0) {
        change("..");
    } else if (stricmp(line, "PWD") == 0) {
        show_here();
    } else {
        reply("502 That is not known here");
    }
    return 1;
}

static void serve(void)
{
    static char line[LINE];
    c.patience = PATIENT;
    how = INET_LINES;                      /* so it is in RFC 959, until TYPE I */
    ready = 0;
    *here = 0;
    printf("%s has come\n", inet_text(c.ip, who));
    if (reply("220 TernDOS shows a directory for reading%s", writable ? " and writing" : "") < 0) {
        return;
    }
    while (tcp_gets(&c, line, LINE) > 0 && obey(line) && c.error == 0) {
    }
    if (ready) {
        tcp_abort(&d);
    }
    printf("%s has gone\n", who);
}

int main(int argc, char **argv)
{
    char ip[4];
    char text[16];
    char *folder = NULL;
    int listener;
    int result;
    if (help_wanted(argc, argv, "FTPD")) {
        return 0;
    }
    for (int i = 1; i < argc; i++) {
        if (stricmp(argv[i], "/W") == 0) {
            writable = 1;
        } else {
            folder = folder ? "" : argv[i];
        }
    }
    if (folder == NULL || *folder == 0) {
        fprintf(stderr, "FTPD folder [/W], for example FTPD C:\\T\n");
        return 2;
    }
    if (!path_isdir(folder)) {
        fprintf(stderr, "%s is not a directory\n", folder);
        return 1;
    }
    path_full(root, folder);
    listener = tcp_listen(21);
    if (listener < 0) {
        fprintf(stderr, "FTPD: %s\n", inet_error(listener));
        return 1;
    }
    inet_own(ip);
    printf("%s shows %s.\nEverybody on the network can come in without a password\nand read%s the files in it. Ctrl+C ends it.\n",
        inet_text(ip, text), root, writable ? ", replace and add" : "");
    while ((result = tcp_accept(listener, &c, -1)) >= 0) {
        if (result == 1) {
            serve();
            c.patience = OPENING;
            tcp_close(&c);
        }
    }
    fprintf(stderr, "FTPD: %s\n", inet_error(result));
    return 1;
}
