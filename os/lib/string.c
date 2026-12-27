/* string.c - strings and blocks of memory. memcpy, memmove, memset, strlen, strcpy and strcmp are in crt0.asm. */
#include <string.h>
#include <stdlib.h>
#include <ctype.h>
#include <sys.h>
#include "internal.h"

/* Large blocks: the block mover of the board needs 1,000 cycles for the call and then 1.5 to 2.4 a tryte, a loop here 11 to 15.
   But most answers lie near the beginning. So a loop looks at the first 81 trytes, and only what is left goes to the kernel.
   On the bare machine there is nobody to ask, and it goes on in steps of 81. */
#define LARGE 243
#define FIRST 81

static int compare_large(const char *p, const char *q, int count)
{
    while (count > 0) {
        int result = memcmp(p, q, count < FIRST ? count : FIRST);
        if (result) {
            return result;
        }
        p += FIRST;
        q += FIRST;
        count -= FIRST;
        if (count > 0) {
            int same = __blockfind(p, count, (int)q, FIND_DIFFERENCE);
            if (same >= 0) {
                return same < count ? p[same] - q[same] : 0;
            }
        }
    }
    return 0;
}

int memcmp(const void *a, const void *b, int count)
{
    const char *p = a;
    const char *q = b;
    if (count >= LARGE) {
        return compare_large(p, q, count);
    }
    while (count-- > 0) {
        if (*p != *q) {
            return *p - *q;
        }
        p++;
        q++;
    }
    return 0;
}

static void *find_large(const char *p, int value, int count)
{
    while (count > 0) {
        void *found = memchr(p, value, count < FIRST ? count : FIRST);
        if (found) {
            return found;
        }
        p += FIRST;
        count -= FIRST;
        if (count > 0) {
            int before = __blockfind(p, count, value, FIND_VALUE);
            if (before >= 0) {
                return before < count ? (void *)(p + before) : NULL;
            }
        }
    }
    return NULL;
}

void *memchr(const void *s, int value, int count)
{
    const char *p = s;
    if (count >= LARGE) {
        return value == (char)value ? find_large(p, value, count) : NULL;       /* no tryte is larger than that */
    }
    while (count-- > 0) {
        if (*p == value) {
            return (void *)p;
        }
        p++;
    }
    return NULL;
}

char *strncpy(char *to, const char *from, int count)
{
    char *p = to;
    while (count > 0 && *from) {
        *p++ = *from++;
        count--;
    }
    while (count-- > 0) {
        *p++ = 0;
    }
    return to;
}

char *strlcpy(char *to, const char *from, int size)
{
    char *p = to;
    while (size > 1 && *from) {
        *p++ = *from++;
        size--;
    }
    if (size > 0) {
        *p = 0;
    }
    return to;
}

char *strlcat(char *to, const char *from, int size)
{
    int used = strlen(to);
    if (used < size) {
        strlcpy(to + used, from, size - used);
    }
    return to;
}

char *strcat(char *to, const char *from)
{
    strcpy(to + strlen(to), from);
    return to;
}

char *strncat(char *to, const char *from, int count)
{
    strlcpy(to + strlen(to), from, count + 1);
    return to;
}

int strncmp(const char *a, const char *b, int count)
{
    while (count-- > 0) {
        if (*a != *b) {
            return *a - *b;
        }
        if (*a == 0) {
            return 0;
        }
        a++;
        b++;
    }
    return 0;
}

int stricmp(const char *a, const char *b)
{
    return strnicmp(a, b, 193710244);
}

int strnicmp(const char *a, const char *b, int count)
{
    while (count-- > 0) {
        if (*a != *b) {
            int difference = toupper(*a) - toupper(*b);
            if (difference) {
                return difference;
            }
        }
        if (*a == 0) {
            return 0;
        }
        a++;
        b++;
    }
    return 0;
}

char *strchr(const char *s, int c)
{
    while (*s != c) {
        if (*s == 0) {
            return NULL;
        }
        s++;
    }
    return (char *)s;
}

char *strrchr(const char *s, int c)
{
    char *last = NULL;
    do {
        if (*s == c) {
            last = (char *)s;
        }
    } while (*s++);
    return last;
}

char *strstr(const char *s, const char *find)
{
    int length = strlen(find);
    if (length == 0) {
        return (char *)s;
    }
    while (*s) {
        if (*s == *find && strncmp(s, find, length) == 0) {
            return (char *)s;
        }
        s++;
    }
    return NULL;
}

char *stristr(const char *s, const char *find)
{
    int length = strlen(find);
    int upper = toupper(*find);
    int lower = tolower(*find);
    if (length == 0) {
        return (char *)s;
    }
    while (*s) {
        if ((*s == upper || *s == lower) && strnicmp(s, find, length) == 0) {
            return (char *)s;
        }
        s++;
    }
    return NULL;
}

int strspn(const char *s, const char *set)
{
    int count = 0;
    while (s[count] && strchr(set, s[count])) {
        count++;
    }
    return count;
}

int strcspn(const char *s, const char *set)
{
    int count = 0;
    while (s[count] && !strchr(set, s[count])) {
        count++;
    }
    return count;
}

char *strpbrk(const char *s, const char *set)
{
    s += strcspn(s, set);
    return *s ? (char *)s : NULL;
}

static char *strtok_rest;

char *strtok(char *s, const char *separators)
{
    if (s == NULL) {
        s = strtok_rest;
    }
    if (s == NULL) {
        return NULL;
    }
    s += strspn(s, separators);
    if (*s == 0) {
        strtok_rest = NULL;
        return NULL;
    }
    strtok_rest = s + strcspn(s, separators);
    if (*strtok_rest) {
        *strtok_rest++ = 0;
    } else {
        strtok_rest = NULL;
    }
    return s;
}

char *strdup(const char *s)
{
    int size = strlen(s) + 1;
    char *copy = malloc(size);
    if (copy) {
        memcpy(copy, s, size);
    }
    return copy;
}

char *strupr(char *s)
{
    char *p;
    for (p = s; *p; p++) {
        *p = toupper(*p);
    }
    return s;
}

char *strlwr(char *s)
{
    char *p;
    for (p = s; *p; p++) {
        *p = tolower(*p);
    }
    return s;
}

char *strerror(int error)
{
    switch (error < 0 ? error : -error) {
    case 0:           return "No error";
    case E_FAILED:    return "The operation failed";
    case E_NOTFOUND:  return "File not found";
    case E_EXISTS:    return "Already exists";
    case E_BADHANDLE: return "Bad file handle";
    case E_DENIED:    return "Access denied";
    case E_DISKFULL:  return "The disk is full";
    case E_NOTDIR:    return "Not a directory";
    case E_ISDIR:     return "That is a directory";
    case E_NOMEM:     return "Not enough memory";
    case E_FORMAT:    return "Not a program TernDOS can run";
    case E_INTR:      return "Interrupted";
    case E_MANYOPEN:  return "Too many open files";
    case E_INVALID:   return "Invalid name or value";
    case E_NOTEMPTY:  return "The directory is not empty";
    case E_UNFIT:     return "A file of this kind cannot hold this content on drive H:";
    case E_DAMAGED:   return "The file is damaged";
    }
    return "Unknown error";
}
