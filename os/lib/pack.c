/* pack.c - several characters in one tryte. The format is in docs/spec/09-packed-text.md, and
   src/TernarySim.Core/PackedText.cs writes and reads the same.

   Everything is counted with codes from 0 to 19682; a code above 9841 becomes a negative tryte by itself when it is
   stored. The packings of two and four characters leave codes above 16384 free, and those are marks. */
#include <pack.h>
#include <string.h>

#define CODES  19683
#define END    16384                   /* + number of characters in the last group */
#define CHANGE 16400                   /* + packing, then a tryte with a count, 0 to the end */
#define REPEAT 17000                   /* + how often the last group stands here */
#define MOST_REPEATS 2186

static const char base64[] = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
static const char symbols[] = " 0123456789+-.,:;/*=()%$#&E";

/* by packing */
static const char group_size[] = { 7, 2, 3, 3, 2, 1, 7, 4, 3, 1 };
static const char group_trytes[] = { 3, 1, 1, 1, 1, 1, 4, 1, 1, 2 };
static const char has_marks[] = { 1, 1, 0, 0, 1, 0, 1, 1, 0, 0 };

/* The place of a character in the set of a packing, or -1. */
static int place(int c, int packing)
{
    const char *set = base64;
    const char *p;
    switch (packing) {
    case PACK_LOWER:
        return c == ' ' ? 0 : c >= 'a' && c <= 'z' ? c - 'a' + 1 : -1;
    case PACK_UPPER:
        return c == ' ' ? 0 : c >= 'A' && c <= 'Z' ? c - 'A' + 1 : -1;
    case PACK_DIGITS:
        return c >= '0' && c <= '9' ? c - '0' : -1;
    case PACK_ASCII:
        return c > 0 && c < 128 ? c : -1;
    case PACK_BYTES:
        return c >= 0 && c < 256 ? c : -1;
    case PACK_UNICODE:
    case PACK_WIDE:
        return c > 0 ? c : -1;
    case PACK_SYMBOLS:
        set = symbols;
    }
    p = c ? strchr(set, c) : NULL;
    return p ? p - set : -1;
}

/* Trytes that hold the first characters of a group. */
static int needed(int packing, int count)
{
    if (packing == PACK_BASE64DENSE) {
        return count > 5 ? 3 : (count + 1) / 2;
    }
    return packing == PACK_BYTES ? (8 * count + 13) / 14 : group_trytes[packing];
}

static char *put_group(char *to, const int *c, int packing, int trytes)
{
    int all[4];
    switch (packing) {
    case PACK_BASE64DENSE:
        all[0] = 1 + 64 * c[0] + c[1] + c[6] / 16 * 4096;
        all[1] = 1 + 64 * c[2] + c[3] + c[6] / 4 % 4 * 4096;
        all[2] = 1 + 64 * c[4] + c[5] + c[6] % 4 * 4096;
        break;
    case PACK_BYTES:                   /* 56 bits in pieces of 14 */
        all[0] = 1 + c[0] * 64 + c[1] / 4;
        all[1] = 1 + c[1] % 4 * 4096 + c[2] * 16 + c[3] / 16;
        all[2] = 1 + c[3] % 16 * 1024 + c[4] * 4 + c[5] / 64;
        all[3] = 1 + c[5] % 64 * 256 + c[6];
        break;
    case PACK_BASE64:
        all[0] = 1 + 64 * c[0] + c[1];
        break;
    case PACK_ASCII:
        all[0] = 128 * c[0] + c[1];
        break;
    case PACK_DIGITS:
        all[0] = 1 + 1000 * c[0] + 100 * c[1] + 10 * c[2] + c[3];
        break;
    case PACK_UNICODE:
        all[0] = c[0];
        break;
    case PACK_WIDE:
        all[0] = c[0];
        all[1] = 0;
        break;
    default:
        all[0] = c[0] + 27 * c[1] + 729 * c[2];
    }
    for (int i = 0; i < trytes; i++) {
        *to++ = all[i];
    }
    return to;
}

/* The groups without an end. ended is set when the last one brought its own mark. */
static char *put_groups(char *to, const char *text, int length, int packing, int repeat, int *ended)
{
    int size = group_size[packing];
    int trytes = group_trytes[packing];
    int marks = has_marks[packing];
    *ended = 0;
    for (int i = 0; i < length; i += size) {
        int c[7];
        int count = length - i < size ? length - i : size;
        for (int k = 0; k < size; k++) {
            c[k] = k < count ? place(text[i + k], packing) : 0;
        }
        to = put_group(to, c, packing, needed(packing, count));
        if (!marks) {
            continue;
        }
        if (count < size) {
            if (packing != PACK_ASCII) {
                *to++ = END + count;
                *ended = 1;
            }
        } else if (repeat) {
            int times = 1;
            while (times < MOST_REPEATS && i + (times + 1) * size <= length
                   && memcmp(text + i, text + i + times * size, size) == 0) {
                times++;
            }
            if ((times - 1) * trytes > 1) {
                *to++ = REPEAT + times;
                i += (times - 1) * size;
            }
        }
    }
    return to;
}

/* Do three blanks share a tryte? It is 0 then, and has to be counted. */
static int has_blank_tryte(const char *text, int length)
{
    for (; length >= 3; length -= 3) {
        if (text[0] == ' ' && text[1] == ' ' && text[2] == ' ') {
            return 1;
        }
        text += 3;
    }
    return 0;
}

int pack(char *to, const char *text, int length, int packing, int flags)
{
    int letters = group_size[packing] == 3;
    int more = flags & PACK_MORE;
    int rest = letters ? length % 3 : 0;
    char *end;
    char *zero;
    int open;
    int ended;
    for (int i = 0; i < length; i++) {
        if (place(text[i], packing) < 0) {
            return -1 - i;
        }
    }
    if (!(flags & (PACK_SELF | PACK_MORE))) {
        end = put_groups(to, text, length, packing, flags & PACK_REPEAT, &ended);
        zero = letters ? memchr(to, 0, end - to) : NULL;
        if (zero) {
            return -1 - 3 * (zero - to);
        }
        if (!ended) {
            *end++ = 0;
            if (packing == PACK_WIDE) {
                *end++ = 0;
            }
        }
        return end - to;
    }
    if (length == 0) {
        *to = 0;
        return more ? 0 : 1;
    }
    /* Letters are filled up with blanks. Where those would be read as part of the text, the last ones go as ASCII. */
    if (rest && (more || text[length - 1] == ' ' || has_blank_tryte(text, length))) {
        int first = length > rest ? pack(to, text, length - rest, packing, flags | PACK_MORE) : 0;
        return first + pack(to + first, text + length - rest, rest, PACK_ASCII, flags);
    }
    end = put_groups(to + 2, text, length, packing, flags & PACK_REPEAT, &ended);
    open = !more && !(letters && (text[length - 1] == ' ' || memchr(to + 2, 0, end - to - 2)));
    to[0] = CHANGE + packing;
    to[1] = open ? 0 : end - to - 2;
    if (!more && !(open && ended)) {
        *end++ = 0;
        if (open && packing == PACK_WIDE) {
            *end++ = 0;
        }
    }
    return end - to;
}

/* --- reading --- */

struct job {
    const char *from;
    int  size;                         /* trytes left to read */
    char *to;
    int  room;                         /* without the 0 */
    int  count;                        /* characters read so far */
    int  first;                        /* the first one that is wanted */
    int  stop;                         /* no need to read on when there are more than this */
};

#define MOST 193710244

/* Adds characters, as often as asked. Only what fits is written, but everything is counted. */
static void put(struct job *job, const char *c, int length, int times)
{
    int all = length * times;
    int at = job->count - job->first;  /* its place in the result, still negative before the first one wanted */
    if (all > MOST - job->count) {
        all = MOST - job->count;       /* a few trytes can stand for thousands of characters */
    }
    for (int i = at < 0 ? -at : 0; i < all && at + i < job->room; i++) {
        job->to[at + i] = c[i % length];
    }
    job->count += all;
}

static void skip(struct job *job, int trytes)
{
    job->from += trytes;
    job->size -= trytes;
}

static int code_at(const char *p)
{
    int code = *p;
    return code < 0 ? code + CODES : code;
}

/* Takes a group apart into characters. Returns how many there are, 0 when a code has no meaning. */
static int take_apart(char *c, const int *codes, int trytes, int packing, int count)
{
    int n = codes[0];
    int last = 0;
    switch (packing) {
    case PACK_BASE64DENSE:
        for (int i = 0; i < 3; i++) {
            int piece = i < trytes ? codes[i] - 1 : 0;
            if (piece < 0) {
                return 0;
            }
            last = last * 4 + piece / 4096;
            c[2 * i] = base64[piece / 64 % 64];
            c[2 * i + 1] = base64[piece % 64];
        }
        c[6] = base64[last];
        return count;
    case PACK_BYTES: {
        int p[4];
        for (int i = 0; i < 4; i++) {
            p[i] = i < trytes ? codes[i] - 1 : 0;
            if (p[i] < 0) {
                return 0;
            }
        }
        c[0] = p[0] / 64;
        c[1] = p[0] % 64 * 4 + p[1] / 4096;
        c[2] = p[1] / 16 % 256;
        c[3] = p[1] % 16 * 16 + p[2] / 1024;
        c[4] = p[2] / 4 % 256;
        c[5] = p[2] % 4 * 64 + p[3] / 256;
        c[6] = p[3] % 256;
        return count;
    }
    case PACK_BASE64:
        if (n < 1 || n > 4096) {
            return 0;
        }
        c[0] = base64[(n - 1) / 64];
        c[1] = base64[(n - 1) % 64];
        return count;
    case PACK_ASCII:
        c[0] = n / 128;
        c[1] = n % 128;
        return c[0] < 1 || c[0] > 127 ? 0 : c[1] ? count : 1;
    case PACK_DIGITS:
        if (n < 1 || n > 10000) {
            return 0;
        }
        n--;
        for (int i = 3; i >= 0; i--) {
            c[i] = '0' + n % 10;
            n /= 10;
        }
        return count;
    case PACK_UNICODE:
        c[0] = n;
        return n <= 9841;
    }
    for (int i = 0; i < 3; i++) {
        int digit = n % 27;
        n /= 27;
        c[i] = packing == PACK_SYMBOLS ? symbols[digit] : digit == 0 ? ' ' : digit - 1 + (packing == PACK_UPPER ? 'A' : 'a');
    }
    return 3;
}

/* Reads a text, or a run of left trytes when left is not negative. Returns 0 when something has no meaning. A run has
   no runs in it, so this calls itself only once. */
static int take(struct job *job, int packing, int left)
{
    int open = left < 0;
    int size = group_size[packing];
    int trytes = group_trytes[packing];
    int marks = has_marks[packing];
    int last = 0;                      /* characters of the group before, which stand in c */
    char c[7];
    while (open || left) {
        int codes[4];
        int used = 0;
        int n = 0;
        int code;
        if (job->count > job->stop) {
            return 1;
        }
        if (job->size < 1) {
            return 0;
        }
        code = code_at(job->from);
        if (packing == PACK_WIDE) {
            int word;
            char one;
            if (!open && left < 2 || job->size < 2) {
                return 0;
            }
            word = job->from[0] + job->from[1] * CODES;
            if (word < 0 || word > 0x10FFFF) {
                return 0;
            }
            skip(job, 2);
            left -= 2;
            if (word == 0 && open) {
                return 1;
            }
            one = word > 9841 ? '?' : word;    /* a character of TernDOS is one tryte */
            put(job, &one, 1, 1);
            continue;
        }
        if (code == 0 && open) {
            skip(job, 1);
            while (size == 3 && last && c[last - 1] == ' ') {
                last--;                /* blanks that filled up the last tryte */
                job->count--;
            }
            return 1;
        }
        if (marks && code > END) {
            if (last && code > REPEAT + 1 && code <= REPEAT + MOST_REPEATS) {
                put(job, c, last, code - REPEAT - 1);
                last = 0;
                skip(job, 1);
                left--;
                continue;
            }
            code -= CHANGE;
            if (!open || code < 0 || code > PACK_WIDE || job->size < 2) {
                return 0;
            }
            n = job->from[1];
            skip(job, 2);
            if (n < 0 || n > job->size) {
                return 0;
            }
            if (n == 0) {              /* to the end */
                packing = code;
                size = group_size[packing];
                trytes = group_trytes[packing];
                marks = has_marks[packing];
                last = 0;
                continue;
            }
            if (!take(job, code, n)) {
                return 0;
            }
            last = 0;
            continue;
        }
        while (n < trytes && n < job->size && (open || n < left)) {
            code = code_at(job->from + n);
            if (marks && code > END || code == 0 && open) {
                break;
            }
            codes[n++] = code;
        }
        if (marks && n < job->size && (open || n < left)) {
            code = code_at(job->from + n) - END;
            if (code > 0 && code < size && needed(packing, code) == n) {
                used = code;
            }
        }
        if (!used && n < trytes) {
            return 0;
        }
        last = take_apart(c, codes, n, packing, used ? used : size);
        if (!last) {
            return 0;
        }
        put(job, c, last, 1);
        skip(job, n);
        left -= n;
        if (used) {
            skip(job, 1);
            return open || left == 1;
        }
    }
    return 1;
}

/* first and stop are set by the caller. Returns how many characters it read from the first one wanted on, or -1. */
static int run(struct job *job, char *to, int room, const char *from, int size, int packing)
{
    int good;
    int count;
    job->from = from;
    job->size = size;
    job->to = to;
    job->room = room - 1;
    job->count = 0;
    good = take(job, packing, -1);
    count = job->count > job->first ? job->count - job->first : 0;
    if (room > 0) {
        to[count < room ? count : room - 1] = 0;
    }
    return good ? count : -1;
}

int unpack(char *to, int room, const char *from, int size, int packing, char **end)
{
    struct job job;
    int count;
    job.first = 0;
    job.stop = MOST;                   /* never: no count is larger */
    count = run(&job, to, room, from, size, packing);
    if (end) {
        *end = (char *)job.from;
    }
    return count;
}

int unpack_part(char *to, int room, const char *from, int size, int packing, int first, int count)
{
    struct job job;
    if (first < 0 || count < 0 || first > MOST - 3 - count) {
        return -1;
    }
    job.first = first;
    job.stop = first + count + 2;      /* blanks count only when no end follows them, so it looks at one more group */
    if (room > count + 1) {
        room = count + 1;
    }
    first = run(&job, to, room, from, size, packing);
    return first < room ? first : room > 0 ? room - 1 : 0;
}

int unpack_word(const char *from, int size, int packing, int first)
{
    char part[3] = { 0, 0, 0 };
    unpack_part(part, 3, from, size, packing, first, 2);
    return part[0] + part[1] * CODES;
}
