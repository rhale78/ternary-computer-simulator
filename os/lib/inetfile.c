/* inetfile.c - files over a connection (inet.h). */
#include <inet.h>
#include <binary.h>
#include <dos.h>
#include <errno.h>
#include <string.h>

#define PIECE 500

int inet_kind(const char *name)
{
    static const char *const texts[] = { ".TXT", ".C", ".H", ".ASM", ".BAT", ".BAS", ".CSV", ".MD", ".HTM", ".HTML", ".CSS", ".JS",
        ".XML", ".HLP", NULL };
    const char *extension = path_extension(name);
    for (int i = 0; texts[i]; i++) {
        if (stricmp(extension, texts[i]) == 0) {
            return INET_TEXT;
        }
    }
    return stricmp(extension, ".LIB") == 0 ? INET_TRYTES : INET_BYTES;
}

int inet_encode(char *to, const char *from, int count, int how)
{
    char *start = to;
    while (count-- > 0) {
        int c = *from++;
        if (how == INET_TRYTES) {
            if (c < 0) {
                c += 65536;
            }
            *to++ = c % 256;
            *to++ = c / 256;
            continue;
        }
        if (c < 0 || how == INET_BYTES && c > 255) {
            return E_INVALID;
        }
        if (c == '\n' && how == INET_LINES) {
            *to++ = '\r';
        }
        if (how == INET_BYTES || c < 128) {
            *to++ = c;
        } else if (c < 2048) {
            *to++ = 192 + c / 64;
            *to++ = 128 + c % 64;
        } else {
            *to++ = 224 + c / 4096;
            *to++ = 128 + c / 64 % 64;
            *to++ = 128 + c % 64;
        }
    }
    return to - start;
}

int inet_measure(FILE *f, int how)
{
    char piece[PIECE];
    char coded[3 * PIECE];
    int all = 0;
    int count;
    while ((count = fread(piece, 1, PIECE, f)) > 0) {
        int bytes = inet_encode(coded, piece, count, how);
        if (bytes < 0) {
            return bytes;
        }
        all += bytes;
    }
    if (ferror(f)) {
        return errno;
    }
    rewind(f);
    return all;
}

int tcp_put(struct tcp *t, FILE *f, int how)
{
    char piece[PIECE];
    char coded[3 * PIECE];
    int all = 0;
    int count;
    while ((count = fread(piece, 1, PIECE, f)) > 0) {
        int bytes = inet_encode(coded, piece, count, how);
        int result = bytes < 0 ? bytes : tcp_write(t, coded, bytes);
        if (result < 0) {
            return result;
        }
        all += bytes;
    }
    return ferror(f) ? errno : all;
}

void inet_take_start(struct inettake *k, FILE *f, int how)
{
    memset(k, 0, sizeof(*k));
    k->job.code = TEXT_UTF8;
    k->job.replace = '?';
    k->file = f;
    k->how = how;
}

int inet_take(struct inettake *k, const char *bytes, int count, int last)
{
    char piece[PIECE];
    char lines[PIECE + 1];
    do {
        char *p = k->held;
        int kept = 0;
        int n = PIECE - k->waiting;
        if (n > count) {
            n = count;
        }
        memcpy(k->held + k->waiting, bytes, n);
        bytes += n;
        count -= n;
        k->waiting += n;
        k->job.last = last && count == 0;
        if (k->how == INET_BYTES) {
            kept = k->waiting;
            k->waiting = 0;
        } else if (k->how == INET_TRYTES) {
            for (; 2 * kept + 1 < k->waiting; kept++) {
                int c = k->held[2 * kept] + 256 * k->held[2 * kept + 1];
                if (c > 32767) {
                    c -= 65536;
                }
                if (c < -9841 || c > 9841) {
                    return E_INVALID;
                }
                lines[kept] = c;
            }
            p = lines;
            k->held[0] = k->held[2 * kept];
            k->waiting -= 2 * kept;
            if (k->job.last && k->waiting) {
                return E_INVALID;               /* half a tryte */
            }
        } else {
            n = bin_read_text(piece, PIECE, k->held, k->waiting, &k->job);
            k->waiting -= k->job.taken;
            memmove(k->held, k->held + k->job.taken, k->waiting);
            p = lines;
            for (int i = 0; i < n; i++) {
                if (k->cr && piece[i] != '\n') {
                    lines[kept++] = '\r';           /* one that ends no line stays */
                }
                k->cr = k->how == INET_LINES && piece[i] == '\r';
                if (!k->cr) {
                    lines[kept++] = piece[i];
                }
            }
        }
        if (kept > 0 && fwrite(p, 1, kept, k->file) != kept) {
            return errno;
        }
        k->all += kept;
    } while (count > 0);
    if (last && k->cr) {
        putc('\r', k->file);
        k->all++;
    }
    return ferror(k->file) ? errno : 0;
}

/* 2026-12-26: what was the middle of this is inet_take now, because not every file comes straight out of a connection. */
int tcp_take(struct tcp *t, FILE *f, int how)
{
    struct inettake k;
    char coded[PIECE];
    int count;
    int result;
    inet_take_start(&k, f, how);
    do {
        count = tcp_read(t, coded, PIECE);
        if (count < 0) {
            return count;
        }
        result = inet_take(&k, coded, count, count == 0);
        if (result < 0) {
            return result;
        }
    } while (count > 0);
    return k.all;
}
