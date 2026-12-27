/* csv.c - tables as text, see csv.h */
#include <string.h>
#include <csv.h>

int csv_read(const char **at, char *to, int size)
{
    const char *p = *at;
    int quoted = *p == '"';
    int length = 0;
    if (*p == 0) {
        *to = 0;
        return -1;
    }
    p += quoted;
    while (*p && (quoted || *p != ',' && *p != '\n')) {
        if (quoted && *p == '"') {
            if (p[1] != '"') {
                quoted = 0;            /* what follows up to the comma belongs to it as well */
                p++;
                continue;
            }
            p++;
        }
        if (*p != '\r' && length < size - 1) {
            to[length++] = *p;
        }
        p++;
    }
    to[length] = 0;
    *at = *p ? p + 1 : p;
    return *p == ',';
}

int csv_write(char *to, const char *text)
{
    char *start = to;
    int quotes = strpbrk(text, ",\"\n") != NULL;
    if (quotes) {
        *to++ = '"';
    }
    for (; *text; text++) {
        if (*text == '"') {
            *to++ = '"';
        }
        *to++ = *text;
    }
    if (quotes) {
        *to++ = '"';
    }
    *to = 0;
    return to - start;
}
