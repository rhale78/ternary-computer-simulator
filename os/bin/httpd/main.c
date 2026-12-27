/* HTTPD - a small web server: shows others the files of one directory.   HTTPD folder [port]
   One request after the other, each on a connection of its own (HTTP/1.0). Only GET and HEAD. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>
#include <inet.h>

#define LINE     600                       /* longest line of a request */
#define PATIENT  10000                     /* milliseconds for a whole request, so that nobody can hold the only place */
#define MOST_LINES 100

static char root[PATH_MAX];
static struct tcp t;
static char line[LINE];
static char page[4000];                    /* the head of an answer, and small pages */
static int  only_head;

/* A line without its end. 1, 0: it is too long, -1: nothing came in time, or no more. */
static int read_line(char *to, int size, int until)
{
    int length = 0;
    while (1) {
        char c;
        int left = until - dos_millis();
        if (left <= 0 || !tcp_wait(&t, left) || tcp_read(&t, &c, 1) != 1) {
            return -1;
        }
        if (c == '\n') {
            break;
        }
        if (length == size - 1) {
            return 0;
        }
        to[length++] = c;
    }
    if (length > 0 && to[length - 1] == '\r') {
        length--;
    }
    to[length] = 0;
    return 1;
}

static void head(int code, const char *word, const char *type, int length, const char *more)
{
    snprintf(page, sizeof(page), "HTTP/1.0 %d %s\r\nServer: TernDOS\r\nConnection: close\r\nContent-Type: %s\r\nContent-Length: %d\r\n%s\r\n",
        code, word, type, length, more);
    tcp_puts(&t, page);
}

static int refuse(int code, const char *word, const char *more)
{
    char text[100];
    sprintf(text, "%d %s\n", code, word);
    head(code, word, "text/plain", strlen(text), more);
    if (!only_head) {
        tcp_puts(&t, text);
    }
    return code;
}

/* "/A%20B/C.TXT?x" to "A B\C.TXT". 0 when it cannot be the name of something here. */
static int decode(const char *from, char *to, int size)
{
    char *start = to;
    if (*from++ != '/') {
        return 0;
    }
    while (*from && *from != '?' && *from != '#') {
        int c = *from++;
        if (c == '%') {
            if (!isxdigit(from[0]) || !isxdigit(from[1])) {
                return 0;
            }
            c = 0;
            for (int i = 0; i < 2; i++) {
                int digit = toupper(*from++);
                c = c * 16 + digit - (digit > '9' ? 'A' - 10 : '0');
            }
            if (c == '/') {
                return 0;                  /* written like this it is part of a name, and no name has one */
            }
        }
        if (c <= ' ' || c > 126 || c == '\\' || to - start >= size - 1) {
            return 0;
        }
        *to++ = c == '/' ? '\\' : c;
    }
    *to = 0;
    return 1;
}

static const char *type_of(const char *name)
{
    static const char *const types[][2] = {
        { ".HTM", "text/html; charset=utf-8" }, { ".HTML", "text/html; charset=utf-8" }, { ".CSS", "text/css; charset=utf-8" },
        { ".PNG", "image/png" }, { ".GIF", "image/gif" }, { ".JPG", "image/jpeg" }, { ".BMP", "image/bmp" },
    };
    for (int i = 0; i < 7; i++) {
        if (stricmp(path_extension(name), types[i][0]) == 0) {
            return types[i][1];
        }
    }
    return inet_kind(name) == INET_TEXT ? "text/plain; charset=utf-8" : "application/octet-stream";
}

static int is_hidden(const char *full)
{
    struct dirent entry;
    return dos_stat(full, &entry) >= 0 && __trit(entry.attr, 2) == 1;
}

static int send_file(const char *full)
{
    int how = inet_kind(full);
    int length;
    int sent;
    FILE *f = fopen(full, "r");
    if (f == NULL) {
        return refuse(404, "Not Found", "");
    }
    length = inet_measure(f, how);
    if (length < 0) {                      /* trytes that are no bytes: a program or a picture of this computer */
        fclose(f);
        return refuse(500, length == E_INVALID ? "This file has trytes that are no bytes" : "The file cannot be read", "");
    }
    head(200, "OK", type_of(full), length, "");
    if (!only_head) {
        sent = tcp_put(&t, f, how);
        if (sent != length) {              /* an end in order would say that this was all */
            tcp_abort(&t);
        }
    }
    fclose(f);
    return 200;
}

/* A name inside a page: & is written differently there, and in an address many more characters are. */
static void add_name(char *to, const char *name, int address)
{
    to += strlen(to);
    while (*name) {
        if (address && !isalnum(*name) && !strchr("._-~", *name)) {
            to += sprintf(to, "%%%02X", *name++);
        } else if (*name == '&') {
            to += sprintf(to, "&amp;");
            name++;
        } else {
            *to++ = *name++;
        }
    }
    *to = 0;
}

/* Its length is not known before; the end of the connection is the end of the page. */
static int send_list(const char *full, const char *path)
{
    struct dirent entry;
    char name[17];
    int index = 0;
    tcp_puts(&t, "HTTP/1.0 200 OK\r\nServer: TernDOS\r\nConnection: close\r\nContent-Type: text/html; charset=utf-8\r\n\r\n");
    if (only_head) {
        return 200;
    }
    strcpy(page, "<!DOCTYPE html>\n<title>/");
    add_name(page, path, 0);
    strcat(page, "</title>\n<h1>/");
    add_name(page, path, 0);
    strcat(page, *path ? "</h1>\n<ul>\n<li><a href=\"../\">..</a>\n" : "</h1>\n<ul>\n");
    while (dos_readdir(full, index++, &entry) > 0) {
        int folder = __trit(entry.attr, 0) == 1;
        if (__trit(entry.attr, 2) == 1) {
            continue;
        }
        entry_name(&entry, name);
        strcat(page, "<li><a href=\"");
        add_name(page, name, 1);
        strcat(page, folder ? "/\">" : "\">");
        add_name(page, name, 0);
        strcat(page, folder ? "/</a>\n" : "</a>\n");
        if (strlen(page) > sizeof(page) - 300) {
            if (tcp_puts(&t, page) < 0) {
                return 200;
            }
            *page = 0;
        }
    }
    strcat(page, "</ul>\n");
    tcp_puts(&t, page);
    return 200;
}

/* Answers one request whose first line is in `line`. Returns the code of the answer. */
static int answer(char *asked)
{
    char path[PATH_MAX];
    char full[PATH_MAX];
    char more[PATH_MAX * 3 + 20];
    char *target = strchr(asked, ' ');
    char *version = target ? strchr(target + 1, ' ') : NULL;
    int length;
    if (version == NULL || strncmp(version + 1, "HTTP/1.", 7) != 0) {
        return refuse(400, "Bad Request", "");
    }
    *target++ = 0;
    *version = 0;
    only_head = strcmp(asked, "HEAD") == 0;
    if (!only_head && strcmp(asked, "GET") != 0) {
        return refuse(405, "Method Not Allowed", "Allow: GET, HEAD\r\n");
    }
    if (!decode(target, path, PATH_MAX)) {
        return refuse(404, "Not Found", "");
    }
    length = strlen(path);
    if (length > 0 && path[length - 1] == '\\') {
        path[length - 1] = 0;              /* /DOCS/ is the directory DOCS */
        if (length == 1) {
            return refuse(404, "Not Found", "");
        }
    }
    if (!path_inside(root, path, full) || path_hidden(root, path)) {
        return refuse(404, "Not Found", "");
    }
    if (!path_isdir(full)) {
        return length > 0 && target[strcspn(target, "?#") - 1] == '/' ? refuse(404, "Not Found", "") : send_file(full);
    }
    if (*path && target[strcspn(target, "?#") - 1] != '/') {     /* without the / the links in its page would lead wrong */
        target[strcspn(target, "?#")] = 0;
        snprintf(more, sizeof(more), "Location: %s/\r\n", target);
        return refuse(301, "Moved Permanently", more);
    }
    for (int i = 0; i < 2; i++) {
        char index[PATH_MAX];
        path_join(index, full, i ? "INDEX.HTML" : "INDEX.HTM");
        if (path_exists(index) && !path_isdir(index) && !is_hidden(index)) {
            return send_file(index);
        }
    }
    return send_list(full, path);
}

static void serve(void)
{
    static char asked[LINE];
    char who[16];
    int until = dos_millis() + PATIENT;
    int lines = 0;
    int code;
    int result = read_line(asked, LINE, until);
    only_head = 0;
    if (result < 0) {
        return;                            /* it has said nothing */
    }
    for (int i = 0; asked[i]; i++) {       /* it will be shown on our screen */
        asked[i] = asked[i] < ' ' || asked[i] > 126 ? '?' : asked[i];
    }
    while (result > 0 && ++lines <= MOST_LINES && (result = read_line(line, LINE, until)) > 0 && *line) {
    }
    if (result < 0) {
        return;
    }
    strlcpy(line, asked, 60);
    code = result == 0 || lines > MOST_LINES ? refuse(400, "Bad Request", "") : answer(asked);
    printf("%s  %d  %s\n", inet_text(t.ip, who), code, line);
}

int main(int argc, char **argv)
{
    char ip[4];
    char text[16];
    int port = argc == 3 ? atoi(argv[2]) : 80;
    int listener;
    int result;
    if (help_wanted(argc, argv, "HTTPD")) {
        return 0;
    }
    if (argc < 2 || argc > 3 || port < 1 || port > 65535) {
        fprintf(stderr, "HTTPD folder [port], for example HTTPD C:\\WEB\n");
        return 2;
    }
    if (!path_isdir(argv[1])) {
        fprintf(stderr, "%s is not a directory\n", argv[1]);
        return 1;
    }
    path_full(root, argv[1]);
    listener = tcp_listen(port);
    if (listener < 0) {
        fprintf(stderr, "HTTPD: %s\n", inet_error(listener));
        return 1;
    }
    inet_own(ip);
    printf("http://%s", inet_text(ip, text));
    printf(port == 80 ? "/" : ":%d/", port);
    printf(" shows %s. Everybody on the network can read what is in it.\nCtrl+C ends it.\n", root);
    while ((result = tcp_accept(listener, &t, -1)) >= 0) {
        if (result == 1) {
            t.patience = PATIENT;
            serve();
            tcp_close(&t);
        }
    }
    fprintf(stderr, "HTTPD: %s\n", inet_error(result));
    return 1;
}
