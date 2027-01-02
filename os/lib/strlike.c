/* strlike.c - patterns, trimming and replacing. BASIC, TB and Tercet use the same matcher. */
#include <string.h>
#include <limits.h>

/* Does c fit the first sign of the pattern? Returns the length of that sign, or 0. */
static int fits(int c, const char *p)
{
    int not;
    int found = 0;
    int i;
    if (c == 0) {
        return 0;
    }
    if (*p == '?') {
        return 1;
    }
    if (*p == '#') {
        return c >= '0' && c <= '9';
    }
    if (*p != '[') {
        return c == *p;
    }
    not = p[1] == '!';
    i = 1 + not;
    do {                               /* a ] in the first place is one of the characters */
        if (p[i] == 0) {
            return c == '[';           /* never closed, so it is an ordinary [ */
        }
        if (p[i + 1] == '-' && p[i + 2] && p[i + 2] != ']') {
            found |= c >= p[i] && c <= p[i + 2];
            i += 3;
        } else {
            found |= c == p[i];
            i++;
        }
    } while (p[i] != ']');
    return found != not ? i + 1 : 0;
}

/* Only the last * has to be tried again: what fits before it can stay as it is. */
int strlike(const char *s, const char *p)
{
    const char *star = NULL;
    const char *from = s;              /* here the last * ends for now */
    while (1) {
        if (*p == '*') {
            star = ++p;
            from = s;
        } else if (*s == 0 && *p == 0) {
            return 1;
        } else {
            int length = *p ? fits(*s, p) : 0;
            if (length) {
                p += length;
                s++;
            } else if (star == NULL || *from == 0) {
                return 0;
            } else {
                p = star;
                s = ++from;
            }
        }
    }
}

char *strtrim(char *s)
{
    int first = strspn(s, " \t\r\n");
    int length = strlen(s + first);
    while (length && strchr(" \t\r\n", s[first + length - 1])) {
        length--;
    }
    memmove(s, s + first, length);
    s[length] = 0;
    return s;
}

int strreplace(char *to, const char *from, const char *old, const char *new, int size)
{
    int skip = strlen(old);
    int more = strlen(new);
    int length = 0;
    while (*from) {
        int here = skip && strncmp(from, old, skip) == 0;
        const char *part = here ? new : from;
        int count = here ? more : 1;
        if (length < size - 1) {       /* so the difference cannot go round, however long the text gets */
            int room = size - 1 - length;
            memcpy(to + length, part, count < room ? count : room);
        }
        length = count > INT_MAX - length ? INT_MAX : length + count;
        from += here ? skip : 1;
    }
    if (size > 0) {
        to[length < size ? length : size - 1] = 0;
    }
    return length;
}
