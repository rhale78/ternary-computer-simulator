/* bintext.c - texts of binary computers (binary.h). A character of TernDOS is a tryte, so it ends at 9841. */
#include <binary.h>
#include <string.h>

#define CUT -2                         /* the piece ends before the character does */

/* The upper half of the code page 437. */
static const char upper[128] = {
    0x00C7, 0x00FC, 0x00E9, 0x00E2, 0x00E4, 0x00E0, 0x00E5, 0x00E7, 0x00EA, 0x00EB, 0x00E8, 0x00EF,
    0x00EE, 0x00EC, 0x00C4, 0x00C5, 0x00C9, 0x00E6, 0x00C6, 0x00F4, 0x00F6, 0x00F2, 0x00FB, 0x00F9,
    0x00FF, 0x00D6, 0x00DC, 0x00A2, 0x00A3, 0x00A5, 0x20A7, 0x0192, 0x00E1, 0x00ED, 0x00F3, 0x00FA,
    0x00F1, 0x00D1, 0x00AA, 0x00BA, 0x00BF, 0x2310, 0x00AC, 0x00BD, 0x00BC, 0x00A1, 0x00AB, 0x00BB,
    0x2591, 0x2592, 0x2593, 0x2502, 0x2524, 0x2561, 0x2562, 0x2556, 0x2555, 0x2563, 0x2551, 0x2557,
    0x255D, 0x255C, 0x255B, 0x2510, 0x2514, 0x2534, 0x252C, 0x251C, 0x2500, 0x253C, 0x255E, 0x255F,
    0x255A, 0x2554, 0x2569, 0x2566, 0x2560, 0x2550, 0x256C, 0x2567, 0x2568, 0x2564, 0x2565, 0x2559,
    0x2558, 0x2552, 0x2553, 0x256B, 0x256A, 0x2518, 0x250C, 0x2588, 0x2584, 0x258C, 0x2590, 0x2580,
    0x03B1, 0x00DF, 0x0393, 0x03C0, 0x03A3, 0x03C3, 0x00B5, 0x03C4, 0x03A6, 0x0398, 0x03A9, 0x03B4,
    0x221E, 0x03C6, 0x03B5, 0x2229, 0x2261, 0x00B1, 0x2265, 0x2264, 0x2320, 0x2321, 0x00F7, 0x2248,
    0x00B0, 0x2219, 0x00B7, 0x221A, 0x207F, 0x00B2, 0x25A0, 0x00A0,
};

/* The length of the character that begins with this byte in UTF-8, or 0 when none does. */
static int utf8_length(int first)
{
    return first < 0 || first > 244 ? 0 : first < 128 ? 1 : first < 194 ? 0 : first < 224 ? 2 : first < 240 ? 3 : 4;
}

/* One character: returns its number, -1 for something broken, CUT when more bytes are needed. *used is what it takes. A
   broken character ends before the first byte that cannot belong to it, and that one is looked at again. */
static int next_utf8(const char *p, int count, int *used)
{
    int first = *p;
    int length = utf8_length(first);
    int point = length < 2 ? first : length == 2 ? first - 192 : length == 3 ? first - 224 : first - 240;
    int least = first == 224 ? 160 : first == 240 ? 144 : 128;     /* shorter forms exist for what is below */
    int most = first == 237 ? 159 : first == 244 ? 143 : 191;      /* halves of UTF-16, and what is above 0x10FFFF */
    *used = 1;
    if (length == 0) {
        return -1;
    }
    while (*used < length) {
        int c;
        if (*used >= count) {
            return CUT;
        }
        c = p[*used];
        if (c < least || c > most) {
            return -1;
        }
        point = point * 64 + c - 128;
        least = 128;
        most = 191;
        ++*used;
    }
    return point;
}

/* Two bytes as a number, or -1. */
static int unit(const char *p, int big)
{
    int low = p[big];
    int high = p[1 - big];
    return low < 0 || low > 255 || high < 0 || high > 255 ? -1 : high * 256 + low;
}

static int next_utf16(const char *p, int count, int big, int *used)
{
    int first;
    int second;
    *used = 2;
    if (count < 2) {
        *used = 1;
        return CUT;
    }
    first = unit(p, big);
    if (first < 0xD800 || first > 0xDFFF) {
        return first;
    }
    if (first > 0xDBFF) {
        return -1;                     /* the second half of a character without the first one */
    }
    if (count < 4) {
        return CUT;
    }
    second = unit(p + 2, big);
    if (second < 0xDC00 || second > 0xDFFF) {
        return -1;
    }
    *used = 4;
    return 0x10000 + (first - 0xD800) * 1024 + second - 0xDC00;
}

int bin_read_text(char *text, int room, const char *bytes, int count, struct bintext *job)
{
    int at = 0;
    int written = 0;
    while (at < count && written < room) {
        int used = 1;
        int c = bytes[at];
        if (job->code == TEXT_UTF8) {
            if (c < 0 || c > 127) {
                c = next_utf8(bytes + at, count - at, &used);
            }
        } else if (job->code == TEXT_UTF16 || job->code == TEXT_UTF16BE) {
            c = next_utf16(bytes + at, count - at, job->code == TEXT_UTF16BE, &used);
        } else if (c < 0 || c > 255) {
            c = -1;
        } else if (job->code == TEXT_CP437 && c > 127) {
            c = upper[c - 128];
        }
        if (c == CUT) {
            if (!job->last) {
                break;
            }
            c = -1;
        }
        if (c < 0 || c > 9841) {
            if (c < 0) {
                job->broken++;
            } else {
                job->foreign++;
            }
            if (job->replace == 0) {
                break;
            }
            c = job->replace;
        }
        text[written++] = c;
        at += used;
    }
    job->taken = at;
    return written;
}

/* The bytes of a character: how many, or 0 when the code does not have it. */
static int put_character(char *to, int c, int code)
{
    const char *p;
    if (c < 0) {
        return 0;
    }
    switch (code) {
    case TEXT_UTF16:
        to[0] = c % 256;
        to[1] = c / 256;
        return 2;
    case TEXT_UTF16BE:
        to[0] = c / 256;
        to[1] = c % 256;
        return 2;
    case TEXT_UTF8:
        if (c >= 2048) {
            to[0] = 224 + c / 4096;
            to[1] = 128 + c / 64 % 64;
            to[2] = 128 + c % 64;
            return 3;
        }
        if (c >= 128) {
            to[0] = 192 + c / 64;
            to[1] = 128 + c % 64;
            return 2;
        }
        break;
    case TEXT_CP437:
        if (c >= 128) {
            p = memchr(upper, c, 128);
            if (p == NULL) {
                return 0;
            }
            c = 128 + (p - upper);
        }
        break;
    default:
        if (c > 255) {
            return 0;
        }
    }
    to[0] = c;
    return 1;
}

int bin_write_text(char *bytes, int room, const char *text, int count, struct bintext *job)
{
    char one[3];
    int at = 0;
    int written = 0;
    while (at < count) {
        int length = put_character(one, text[at], job->code);
        int lost = length == 0;
        if (lost && job->replace) {
            length = put_character(one, job->replace, job->code);
            if (length == 0) {
                length = put_character(one, '?', job->code);
            }
        }
        if (length > room - written) {
            break;                     /* before anything is counted: it comes again with the next piece */
        }
        job->foreign += lost;
        if (length == 0) {
            break;
        }
        for (int i = 0; i < length; i++) {
            bytes[written++] = one[i];
        }
        at++;
    }
    job->taken = at;
    return written;
}

int bin_text_mark(const char *bytes, int count, int *code)
{
    if (count >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) {
        *code = TEXT_UTF8;
        return 3;
    }
    if (count >= 2 && (bytes[0] == 0xFF && bytes[1] == 0xFE || bytes[0] == 0xFE && bytes[1] == 0xFF)) {
        *code = bytes[0] == 0xFF ? TEXT_UTF16 : TEXT_UTF16BE;
        return 2;
    }
    return 0;
}
