/* url.c - addresses: what a link means, and what a user means. */
#include <string.h>
#include <ctype.h>
#include <stdio.h>
#include "page.h"

static char work[URL_MOST + 200];      /* the path of an address while it is put together */

int url_kind(const char *url)
{
    if (strncmp(url, "http://", 7) == 0) {
        return URL_HTTP;
    }
    if (strncmp(url, "https://", 8) == 0) {
        return URL_HTTPS;
    }
    return isalpha(url[0]) && url[1] == ':' && url[2] == '\\' ? URL_FILE : URL_BAD;
}

int url_split(const char *url, char *host, int *port, const char **path)
{
    int kind = url_kind(url);
    int length = 0;
    const char *p = url + (kind == URL_HTTPS ? 8 : 7);
    *port = kind == URL_HTTPS ? 443 : 80;
    while (p[length] && p[length] != ':' && p[length] != '/' && length < HOST_MOST - 1) {
        host[length] = p[length];
        length++;
    }
    host[length] = 0;
    p += length;
    if (*p == ':') {
        *port = 0;
        while (isdigit(*++p)) {
            *port = *port * 10 + *p - '0';
        }
    }
    *path = p;
    return kind;
}

int url_same_host(const char *a, const char *b)
{
    int length = strcspn(a, ":") + 3;            /* http and https to the same place are the same to a reader */
    int other = strcspn(b, ":") + 3;
    int count;
    if (url_kind(a) < URL_HTTP || url_kind(b) < URL_HTTP) {
        return 0;
    }
    count = strcspn(a + length, "/");
    return count == strcspn(b + other, "/") && strncmp(a + length, b + other, count) == 0;
}

/* --- for the eyes --- */

/* The name and the port, at most so many letters of them. */
static char *place(char *to, const char *url, int most)
{
    const char *p = strchr(url, ':') + 3;
    int length = strcspn(p, "/");
    if (length > most) {
        p += length - most + 1;
        length = most - 1;
        *to++ = '\u{2026}';
    }
    memcpy(to, p, length);
    to[length] = 0;
    return to + length;
}

char *url_place(char *to, const char *url)
{
    if (url_kind(url) < URL_HTTP) {
        return strcpy(to, "this computer");
    }
    place(to, url, PLACE_MOST - 1);
    return to;
}

char *url_short(char *to, const char *url, int most)
{
    char *p = to;
    const char *path = url;
    int left;
    if (most < 20) {                   /* no room for a name and dots */
        strlcpy(to, url, most < 1 ? 1 : most + 1);
        return to;
    }
    if (url_kind(url) >= URL_HTTP) {
        path = strchr(url, ':') + 3;
        memcpy(to, url, path - url);
        p = place(to + (path - url), url, most < 60 ? most - 10 : 41);
        path += strcspn(path, "/");
    }
    left = most - (p - to);
    if (strlen(path) > left) {
        memcpy(p, path, left - 1);
        p[left - 1] = '\u{2026}';
        p[left] = 0;
    } else {
        strcpy(p, path);
    }
    return to;
}

/* --- parts of an address --- */

/* The length of "http" in "http:...", or 0 when there is no such word in front. */
static int scheme_length(const char *ref)
{
    int length = 0;
    if (!isalpha(ref[0]) || ref[0] > 127) {
        return 0;
    }
    while (ref[length] < 128 && (isalnum(ref[length]) || ref[length] == '+' || ref[length] == '-' || ref[length] == '.')) {
        length++;
    }
    return ref[length] == ':' ? length : 0;
}

/* "Example.ORG:080" at p as "example.org" or "example.org:8080". Returns what is behind it, or NULL. */
static const char *put_host(char *to, const char *p, int https)
{
    int end = strcspn(p, "/\\?#");
    int at = end;
    int length = 0;
    int port = 0;
    while (at > 0 && p[at - 1] != '@') {         /* a name and a password in front: we never send them */
        at--;
    }
    while (at < end && p[at] != ':') {
        int c = tolower(p[at++]);
        if (c > 126 || !isalnum(c) && c != '.' && c != '-' && c != '_' || length == HOST_MOST - 1) {
            return NULL;
        }
        to[length++] = c;
    }
    to[length] = 0;
    if (length == 0) {
        return NULL;
    }
    if (at < end && ++at < end) {
        while (at < end) {
            if (!isdigit(p[at]) || port > 65535) {
                return NULL;
            }
            port = port * 10 + p[at++] - '0';
        }
        if (port < 1 || port > 65535) {
            return NULL;
        }
        if (port != (https ? 443 : 80)) {
            sprintf(to + length, ":%d", port);
        }
    }
    return p + end;
}

/* Everything that has a meaning of its own in a request is written as %20 and so on. Blanks at the end were cut before.
   Returns the new length, or -1: too long. */
static int put_path(char *to, int length, int room, const char *from, int count, int question)
{
    while (count-- > 0) {
        int c = *from++;
        if (c == '\t' || c == '\n' || c == '\r') {
            continue;                            /* a long address may be broken into lines */
        }
        if (length > room - 12) {
            return -1;
        }
        if (c == '?') {
            question = 1;
        }
        if (c == '\\' && !question) {
            c = '/';
        }
        if (c > ' ' && c < 127 && !strchr("\"<>\\^`{|}", c)) {
            to[length++] = c;
        } else {
            char bytes[4];
            int size = put_utf8(bytes, c > 0 ? c : '?');
            for (int i = 0; i < size; i++) {
                length += sprintf(to + length, "%%%02X", bytes[i]);
            }
        }
    }
    to[length] = 0;
    return length;
}

/* Takes /./ and /../ out of a path that begins with a / */
static void straighten(char *path)
{
    char *from = path;
    char *to = path;
    char *end = path + strcspn(path, "?");
    while (from < end) {
        int length = 1;
        while (from + length < end && from[length] != '/') {
            length++;
        }
        if (length == 2 && from[1] == '.' || length == 3 && from[1] == '.' && from[2] == '.') {
            if (length == 3) {
                while (to > path && *--to != '/') {
                }
            }
            if (from + length == end) {
                *to++ = '/';
            }
        } else {
            memmove(to, from, length);
            to += length;
        }
        from += length;
    }
    if (to == path) {
        *to++ = '/';
    }
    memmove(to, end, strlen(end) + 1);
}

/* --- files --- */

/* The full path of a file, when it can be one. CON and COM1 are none: reading them would wait for ever. */
static int put_file(char *to, const char *path)
{
    char full[PATH_MAX];
    char root[4];
    if (strlen(path) >= PATH_MAX - 1) {
        return URL_LONG;
    }
    path_full(full, path);
    strlcpy(root, full, 4);
    if (toupper(root[0]) != 'C' && toupper(root[0]) != 'H' || !path_inside(root, full + 3, to)) {
        return URL_BAD;
    }
    return URL_FILE;
}

/* What stands in a page about a file: / for \, and %20. */
static int decode_file(char *to, const char *from, int count, int room)
{
    int length = 0;
    while (count-- > 0) {
        int c = *from++;
        if (c == '%' && count >= 2 && isxdigit(from[0]) && isxdigit(from[1])) {
            c = 0;
            for (int i = 0; i < 2; i++) {
                int digit = toupper(*from++);
                c = c * 16 + digit - (digit > '9' ? 'A' - 10 : '0');
            }
            count -= 2;
        }
        if (length == room - 1) {
            return 0;
        }
        to[length++] = c == '/' ? '\\' : c < ' ' ? '?' : c;
    }
    to[length] = 0;
    return 1;
}

static int resolve_file(char *to, const char *base, const char *ref, int count)
{
    char path[PATH_MAX];
    char full[PATH_MAX];
    if (!decode_file(path, ref, count, PATH_MAX)) {
        return URL_LONG;
    }
    if (path[0] && path[1] == ':') {
        return put_file(to, path);
    }
    if (path[0] == '\\') {
        strlcpy(full, base, 3);
    } else {
        path_folder(base, full);
    }
    if (strlen(full) + strlen(path) >= PATH_MAX - 1) {
        return URL_LONG;
    }
    strcat(full, path);
    return put_file(to, full);
}

/* --- links --- */

int url_resolve(char *to, char *part, const char *base, const char *ref)
{
    int from = url_kind(base);
    int kind = from;
    int length;
    int count;
    const char *hash;
    const char *rest;
    char host[HOST_MOST + 8];
    static char old[URL_MOST];
    strlcpy(old, base, URL_MOST);                /* `to` may be the same text */
    base = old;
    *part = 0;
    while (*ref > 0 && *ref <= ' ') {
        ref++;
    }
    hash = strchr(ref, '#');
    count = hash ? hash - ref : strlen(ref);
    while (count > 0 && ref[count - 1] <= ' ') {
        count--;
    }
    if (hash) {
        decode_file(part, hash + 1, strlen(hash + 1) < PART_MOST ? strlen(hash + 1) : PART_MOST - 1, PART_MOST);
        for (char *p = part; *p; p++) {
            *p = *p == '\\' ? '/' : *p;
        }
    }
    if (count == 0) {
        strcpy(to, base);
        return kind;
    }
    length = scheme_length(ref);
    if (length == 1 || length == 4 && strnicmp(ref, "file", 4) == 0) {
        if (from != URL_FILE) {
            return URL_FORBIDDEN;
        }
        if (length == 4) {
            ref += 5;
            count -= 5;
            while (count > 0 && (*ref == '/' || *ref == '\\')) {
                ref++;
                count--;
            }
        }
        return resolve_file(to, base, ref, count);
    }
    if (length) {
        kind = length == 4 && strnicmp(ref, "http", 4) == 0 ? URL_HTTP : length == 5 && strnicmp(ref, "https", 5) == 0 ? URL_HTTPS : URL_FOREIGN;
        if (kind == URL_FOREIGN) {
            return kind;
        }
        ref += length + 1;
        count -= length + 1;
        if (count < 2 || ref[0] != '/' && ref[0] != '\\' || ref[1] != '/' && ref[1] != '\\') {
            return URL_BAD;
        }
    } else if (from == URL_FILE) {
        return resolve_file(to, base, ref, strcspn(ref, "?#") < count ? strcspn(ref, "?#") : count);
    }
    if (count >= 2 && (ref[0] == '/' || ref[0] == '\\') && (ref[1] == '/' || ref[1] == '\\')) {
        rest = put_host(host, ref + 2, kind == URL_HTTPS);
        if (rest == NULL) {
            return URL_BAD;
        }
        count -= rest - ref;
        ref = rest;
        length = 0;
        if (count <= 0 || *ref != '/' && *ref != '\\') {
            work[length++] = '/';
        }
        work[length] = 0;
    } else {
        const char *path = strchr(base + 8, '/');
        strlcpy(host, base + (kind == URL_HTTPS ? 8 : 7), sizeof(host));
        host[strcspn(host, "/")] = 0;
        path = path ? path : "/";
        length = strcspn(path, "?");
        if (*ref == '/' || *ref == '\\') {
            length = 0;
        } else if (*ref != '?') {
            while (length > 0 && path[length - 1] != '/') {
                length--;
            }
        }
        memcpy(work, path, length);
        work[length] = 0;
    }
    length = put_path(work, length, sizeof(work), ref, count, 0);
    if (length < 0) {
        return URL_LONG;
    }
    straighten(work);
    if (strlen(work) + strlen(host) + 9 >= URL_MOST) {
        return URL_LONG;
    }
    sprintf(to, "%s://", kind == URL_HTTPS ? "https" : "http");
    strcat(to, host);
    strcat(to, work);
    return kind;
}

int url_typed(char *to, char *part, const char *text)
{
    static char typed[URL_MOST + 8];
    int length;
    while (*text == ' ') {
        text++;
    }
    if (strlen(text) >= URL_MOST) {
        return URL_LONG;
    }
    strcpy(typed + 7, text);
    text = typed + 7;
    for (length = strlen(text); length > 0 && text[length - 1] == ' '; length--) {
        typed[7 + length - 1] = 0;
    }
    *part = 0;
    if (length == 0) {
        return URL_BAD;
    }
    length = scheme_length(text);
    if (length == 1 || strchr(text, '\\') && !strchr(text, '/') || strlen(text) < PATH_MAX - 1 && !strchr(text, '/') && path_exists(text)) {
        char path[PATH_MAX];
        char *hash = strchr(typed + 7, '#');
        if (hash && !path_exists(text)) {        /* a name may have a # in it */
            strlcpy(part, hash + 1, PART_MOST);
            *hash = 0;
        }
        if (strlen(text) >= PATH_MAX - 1) {
            return URL_LONG;
        }
        strcpy(path, text);
        return put_file(to, path);
    }
    if (length && isdigit(text[length + 1])) {
        length = 0;                              /* anna:8080 */
    }
    if (length == 0) {
        memcpy(typed, "http://", 7);
        text = typed;
    }
    return url_resolve(to, part, "C:\\", text);
}
