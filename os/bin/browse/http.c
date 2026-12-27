/* http.c - asks a server for a page: HTTP/1.1, one question for each connection.
   This version of BROWSE reads http only.

   What is told to a server: the address, the name BROWSE and what a form sends. Not from which page somebody comes, no
   cookies, nothing about the computer. */
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <stdio.h>
#include <inet.h>
#include "page.h"

#define HOPS       9                   /* redirects in a row */
#define HEAD_MOST  27000               /* bytes of heads, chunk lines and trailers in one answer */
#define CONNECT_MS 15000
#define SILENCE    60000               /* so long a server may say nothing */
#define LINE_MOST  (URL_MOST + 60)

static struct tcp t;
static int open;                       /* t is a connection */
static int stopped;                    /* the user has pressed Esc: it stays so until the next page */
static char in[1458];
static int in_at;
static int in_count;
static int fuss;                       /* bytes that are not the page */

static int chunked;
static int left;                       /* bytes to come of the page or of the chunk; -1: until the end */
static int ended;

static int stop(void)
{
    stopped = stopped || ui_stop();
    return stopped;
}

/* --- bytes --- */

/* The next byte of the answer, or -1. */
static int more(void)
{
    if (in_at >= in_count) {
        in_at = 0;
        in_count = 0;
        if (stop()) {
            return -1;
        }
        in_count = tcp_read(&t, in, sizeof(in));
        if (in_count <= 0) {
            return -1;
        }
    }
    return in[in_at++];
}

/* A line without its end. Its length, also when that did not fit into `line`, or -1. */
static int get_line(char *line, int size)
{
    int length = 0;
    int c;
    while ((c = more()) != '\n') {
        if (c < 0 || ++fuss > HEAD_MOST) {
            return -1;
        }
        if (length < size - 1) {
            line[length] = c;
        }
        length++;
    }
    fuss++;
    if (length > 0 && length < size && line[length - 1] == '\r') {
        length--;
    }
    line[length < size ? length : size - 1] = 0;
    return length;
}

/* --- what went wrong --- */

static int failed(struct answer *a, const char *why)
{
    http_close();
    if (stopped) {
        a->how = P_STOPPED;
        a->why[0] = 0;
    } else {
        strlcpy(a->why, why, sizeof(a->why));
    }
    return 0;
}

static int failed_at(struct answer *a, const char *format, const char *what)
{
    char why[sizeof(a->why)];
    snprintf(why, sizeof(why), format, what);
    return failed(a, why);
}

static int not_reached(struct answer *a, int error)
{
    char ip[4];
    char place[PLACE_MOST];
    char why[sizeof(a->why)];
    url_place(place, a->url);
    if (strncmp(place, "127.", 4) != 0 && strnicmp(place, "localhost", 9) != 0 && !inet_own(ip)) {
        error = E_FAILED;              /* the true reason: there is no cable */
    }
    snprintf(why, sizeof(why), "%s cannot be reached: %s.", place, inet_error(error));
    return failed(a, why);
}

/* --- the way there --- */

static int connect(struct answer *a, int kind, const char *host, int port)
{
    char ip[4];
    char place[PLACE_MOST];
    char what[PLACE_MOST + 20];
    int result;
    if (kind == URL_HTTPS) {
        return failed(a, "This version of BROWSE reads http only, not https.");
    }
    sprintf(what, "Looking for %s", url_place(place, a->url));
    ui_wait(what, 0, -1);
    result = inet_resolve(host, ip);
    if (result == 0 && !stop()) {
        result = tcp_connect(&t, ip, port, CONNECT_MS);
        open = result == 0;
    }
    return open ? 1 : not_reached(a, result);
}

static int ask(struct answer *a, const char *host, int port, int usual, const char *path, const char *form)
{
    int size = strlen(path) + strlen(host) + 400;
    char *all = malloc(size);
    char *p = all;
    int result;
    if (all == NULL) {
        return failed(a, "There is not enough memory.");
    }
    p += sprintf(p, "%s %s HTTP/1.1\r\nHost: %s", form ? "POST" : "GET", path, host);
    if (port != usual) {
        p += sprintf(p, ":%d", port);
    }
    p += sprintf(p, "\r\nUser-Agent: BROWSE/1.0 (TernDOS)\r\nAccept: text/html, text/plain;q=0.9, */*;q=0.5\r\n"
        "Accept-Encoding: identity\r\nConnection: close\r\n");
    if (form) {
        p += sprintf(p, "Content-Type: application/x-www-form-urlencoded\r\nContent-Length: %d\r\n", strlen(form));
    }
    p += sprintf(p, "\r\n");
    result = tcp_write(&t, all, p - all);
    free(all);
    if (form && result > 0) {
        tcp_puts(&t, form);
    }
    return 1;                          /* if that went wrong, there is no answer either, and that is noticed */
}

/* --- the head of the answer --- */

/* The value when the line has this name, or NULL. */
static char *value_of(char *line, const char *name)
{
    int length = strlen(name);
    if (strnicmp(line, name, length) != 0 || line[length] != ':') {
        return NULL;
    }
    line += length + 1;
    while (*line == ' ' || *line == '\t') {
        line++;
    }
    for (length = strlen(line); length > 0 && line[length - 1] <= ' '; length--) {
        line[length - 1] = 0;
    }
    return line;
}

static void read_kind(struct answer *a, const char *value)
{
    int length = strcspn(value, "; ,");
    const char *p = stristr(value, "charset=");
    length = length < ANSWER_KIND - 1 ? length : ANSWER_KIND - 1;
    memcpy(a->kind, value, length);
    a->kind[length] = 0;
    clean_text(a->kind);
    strlwr(a->kind);
    if (p) {
        p += 8 + (p[8] == '"' || p[8] == '\'');
        length = strcspn(p, "\"'; ,");
        if (length < sizeof(a->charset)) {
            memcpy(a->charset, p, length);
            a->charset[length] = 0;
            clean_text(a->charset);
        }
    }
}

static int read_length(const char *value)
{
    int length = strspn(value, "0123456789");
    return length == 0 || length > 8 || value[length] ? -1 : atoi(value);
}

/* 1, or 0 and a->why. next: where the answer sends us, or "". */
static int hear_head(struct answer *a, char *next)
{
    char *line = malloc(LINE_MOST);
    char packed[31];
    char place[PLACE_MOST];
    int count;
    if (line == NULL) {
        return failed(a, "There is not enough memory.");
    }
    fuss = 0;
    do {
        count = get_line(line, LINE_MOST);
        a->code = 0;
        a->word[0] = a->kind[0] = a->charset[0] = 0;
        a->length = -1;
        chunked = 0;
        packed[0] = 0;
        *next = 0;
        if (count < 0 && fuss == 0) {
            free(line);
            return failed_at(a, t.error < 0 && t.error != INET_RESET ? "%s says nothing." : "%s has ended the connection without an answer.",
                url_place(place, a->url));
        }
        if (fuss > HEAD_MOST) {
            break;
        }
        if (strncmp(line, "HTTP/1.", 7) != 0 || count < 12 || line[8] != ' ' || strspn(line + 9, "0123456789") != 3) {
            free(line);
            return failed_at(a, "What %s answers is not HTTP: it may be another kind of server.", url_place(place, a->url));
        }
        a->code = atoi(line + 9);
        if (line[12] == ' ') {
            strlcpy(a->word, line + 13, sizeof(a->word));
            clean_text(a->word);
        }
        while ((count = get_line(line, LINE_MOST)) > 0) {
            char *value;
            if ((value = value_of(line, "Content-Type"))) {
                read_kind(a, value);
            } else if ((value = value_of(line, "Content-Length"))) {
                a->length = read_length(value);
            } else if ((value = value_of(line, "Transfer-Encoding")) || (value = value_of(line, "Content-Encoding"))) {
                if (stricmp(value, "chunked") == 0) {
                    chunked = 1;
                } else if (*value && stricmp(value, "identity") != 0) {
                    value[strcspn(value, ",; ")] = 0;
                    strlcpy(packed, value, sizeof(packed));
                }
            } else if (*next == 0 && (value = value_of(line, "Location"))) {
                if (count >= URL_MOST) {
                    strcpy(next, " ");           /* nobody can go there */
                } else {
                    strlcpy(next, value, URL_MOST);
                }
            }
        }
    } while (count == 0 && a->code / 100 == 1);
    free(line);
    if (count < 0 || fuss > HEAD_MOST) {
        return failed_at(a, fuss > HEAD_MOST ? "The head of the answer does not end. BROWSE has given up."
            : "%s has broken off in the middle of its answer.", url_place(place, a->url));
    }
    if (packed[0]) {
        clean_text(packed);
        return failed_at(a, "The server has packed the page (%s) although BROWSE has asked it not to.", packed);
    }
    if (a->code == 204 || a->code == 205 || a->code == 304) {
        a->length = 0;
        chunked = 0;
    }
    a->length = chunked ? -1 : a->length;
    left = chunked ? 0 : a->length;
    ended = left == 0 && !chunked;
    return 1;
}

/* --- redirects --- */

/* Where the answer leads, if the user agrees. 1, or 0 and a->why. */
int http_stay;

static int follow(struct answer *a, const char *next, const char **form)
{
    char *to = malloc(URL_MOST);
    char part[PART_MOST];
    char place[PLACE_MOST];
    char shown[62];
    char text[240];
    int kind;
    int agreed = 1;
    if (to == NULL) {
        return failed(a, "There is not enough memory.");
    }
    kind = *next == ' ' ? URL_LONG : url_resolve(to, part, a->url, next);
    if (kind != URL_HTTP && kind != URL_HTTPS) {
        free(to);
        if (kind == URL_FORBIDDEN) {
            return failed(a, "The page leads to a file of this computer. A page of the network may not do that.");
        }
        if (kind == URL_LONG) {
            return failed(a, "The page leads on to an address that is too long.");
        }
        strlcpy(shown, next, sizeof(shown));
        clean_text(shown);
        return failed_at(a, "The page leads on to %s, and BROWSE cannot go there.", shown);
    }
    if (a->code <= 303) {
        *form = NULL;                  /* what the form has sent is there: now we read what came of it */
    }
    url_place(place, to);
    if (http_stay && !url_same_host(to, a->url)) {
        free(to);
        return failed_at(a, "It leads on to another place: %s", place);
    }
    if (agreed && *form && !url_same_host(to, a->url)) {
        snprintf(text, sizeof(text), "The server wants the form to be sent to somebody else:\n%s\nSend it there?", place);
        agreed = ui_ask("Another place", text, "&Send|&Do not send") == 0;
    }
    if (agreed) {
        strcpy(a->url, to);
        if (part[0]) {
            strcpy(a->part, part);
        }
    }
    free(to);
    return agreed ? 1 : failed_at(a, "You have not gone on to %s.", place);
}

int http_open(struct answer *a, const char *url, const char *part, const char *form)
{
    char *host = malloc(HOST_MOST + URL_MOST);
    char *next = host + HOST_MOST;
    int result = 0;
    http_close();
    stopped = 0;
    if (a->url != url) {
        strlcpy(a->url, url, URL_MOST);
    }
    if (a->part != part) {
        strlcpy(a->part, part, PART_MOST);
    }
    a->how = 0;
    a->taken = 0;
    a->code = 0;
    a->posted = 0;
    a->length = -1;
    a->why[0] = a->word[0] = a->kind[0] = a->charset[0] = 0;
    if (host == NULL) {
        return failed(a, "There is not enough memory.");
    }
    inet_break = stop;
    for (int hops = 0; ; hops++) {
        const char *path;
        int port;
        int kind = url_split(a->url, host, &port, &path);
        a->posted = form != NULL;      /* follow() clears it when a redirect makes a GET of it */
        if (!connect(a, kind, host, port) || !ask(a, host, port, kind == URL_HTTPS ? 443 : 80, path, form)) {
            break;
        }
        ui_wait("Waiting for the answer", 0, -1);
        t.patience = SILENCE;
        if (!hear_head(a, next)) {
            break;
        }
        if (*next == 0 || a->code != 301 && a->code != 302 && a->code != 303 && a->code != 307 && a->code != 308) {
            result = 1;
            break;
        }
        http_close();
        inet_break = stop;
        if (hops == HOPS) {
            failed(a, "The page leads from one address to the next without an end.");
            break;
        }
        if (!follow(a, next, &form)) {
            break;
        }
    }
    free(host);
    return result;
}

/* --- the page --- */

/* The line before a chunk. 0: something is wrong with it. */
static int next_chunk(void)
{
    char line[20];
    char *end;
    int size;
    if (get_line(line, sizeof(line)) < 0) {
        return 0;
    }
    size = strspn(line, "0123456789abcdefABCDEF");
    if (size == 0 || size > 7) {
        return 0;
    }
    left = strtol(line, &end, 16);
    if (left < 0) {                    /* seven digits can be more than a word holds */
        return 0;
    }
    if (left == 0) {
        while ((size = get_line(line, sizeof(line))) > 0) {         /* trailers are for nobody */
        }
        ended = 1;
    }
    return 1;
}

int http_read(struct answer *a, char *to, int most)
{
    int count = 0;
    char line[4];
    if (!open || a->how) {
        return 0;
    }
    if (chunked && left == 0 && !ended && !next_chunk()) {
        a->how = stopped ? P_STOPPED : P_BROKEN;
    }
    if (ended || a->how) {
        return 0;
    }
    count = more();
    if (count < 0) {
        if (stopped) {
            a->how = P_STOPPED;
        } else if (left >= 0 || t.error) {
            a->how = P_BROKEN;
        }
        ended = 1;
        return 0;
    }
    in_at--;
    count = in_count - in_at;
    count = count < most ? count : most;
    count = left >= 0 && left < count ? left : count;
    memcpy(to, in + in_at, count);
    in_at += count;
    a->taken += count;
    if (left >= 0) {
        left -= count;
        if (left == 0) {
            if (!chunked) {
                ended = 1;
            } else if (get_line(line, sizeof(line)) != 0) {         /* there has to be an empty line behind a chunk */
                a->how = stopped ? P_STOPPED : P_BROKEN;
            }
        }
    }
    return count;
}

void http_close(void)
{
    if (open) {
        if (ended && !stopped) {
            tcp_close(&t);
        } else {
            tcp_abort(&t);
        }
    }
    open = 0;
    in_at = in_count = 0;
    ended = 0;
    inet_break = NULL;
}
