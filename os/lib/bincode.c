/* bincode.c - bytes as digits and letters, bytes and trytes packed, and the head of .TRB files (binary.h).

   All of these work in groups: so many trytes in, so many out. What is left of the last group waits in the struct for
   the next piece. */
#include <binary.h>
#include <string.h>

#define CODES 19683
#define END   16384                    /* marks of the packing, docs/spec/09-packed-text.md */

static const char digits16[] = "0123456789abcdef";
static const char digits64[] = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";

/* by CODE_... */
static const char group_in[]  = { 1, 2, 3, 4, 7, 4, 5, 9 };
static const char group_out[] = { 2, 1, 4, 3, 4, 7, 9, 5 };

void bin_code_start(struct bincode *c, int what)
{
    memset(c, 0, sizeof(*c));
    c->what = what;
}

int bin_code_room(int what, int count)
{
    return (count / group_in[what] + 2) * group_out[what];           /* one group may have waited for its successor */
}

static int digit16(int c)
{
    return c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
}

static int digit64(int c)
{
    return c >= 'A' && c <= 'Z' ? c - 'A' : c >= 'a' && c <= 'z' ? c - 'a' + 26 : c >= '0' && c <= '9' ? c - '0' + 52
         : c == '+' ? 62 : c == '/' ? 63 : -1;
}

/* Trytes for so many bytes in a packed group. */
static int trytes_for(int bytes)
{
    return (8 * bytes + 13) / 14;
}

static int put_packed(char *to, const char *b)
{
    to[0] = 1 + b[0] * 64 + b[1] / 4;            /* codes above 9841 become negative trytes by themselves */
    to[1] = 1 + b[1] % 4 * 4096 + b[2] * 16 + b[3] / 16;
    to[2] = 1 + b[3] % 16 * 1024 + b[4] * 4 + b[5] / 64;
    to[3] = 1 + b[5] % 64 * 256 + b[6];
    return 4;
}

static int take_packed(char *to, const char *from)
{
    int p[4];
    for (int i = 0; i < 4; i++) {
        p[i] = from[i] - 1;
        if (p[i] < 0) {
            p[i] += CODES;
        }
    }
    to[0] = p[0] / 64;
    to[1] = p[0] % 64 * 4 + p[1] / 4096;
    to[2] = p[1] / 16 % 256;
    to[3] = p[1] % 16 * 16 + p[2] / 1024;
    to[4] = p[2] / 4 % 256;
    to[5] = p[2] % 4 * 64 + p[3] / 256;
    to[6] = p[3] % 256;
    return 7;
}

/* 5 trytes are 45 trits and 9 bytes. The trits of a byte that lie in two trytes: the upper ones of the first and the
   lower ones of the second. x - (x >> n << n) are the lowest n trits of x. */
static int put_trits(char *to, const char *t)
{
    int rest = 0;                      /* what the byte has already, from the tryte before */
    int have = 0;                      /* and how many trits that is */
    for (int i = 0; i < 5; i++) {
        int x = *t++;
        int need = 5 - have;
        int upper = x >> need;
        *to++ = 121 + rest + (x - (upper << need) << have);
        have = 9 - need;
        if (have >= 5) {
            rest = upper >> 5;
            *to++ = 121 + upper - (rest << 5);
            have -= 5;
        } else {
            rest = upper;
        }
    }
    return 9;
}

/* Returns 5, or -1 when a byte is above 242 or no byte at all. */
static int take_trits(char *to, const char *b)
{
    int x = 0;
    int have = 0;
    for (int i = 0; i < 9; i++) {
        int c = *b++;
        int need = 9 - have;
        if (c < 0 || c > 242) {
            return -1;
        }
        c -= 121;
        if (need > 5) {
            x += c << have;
            have += 5;
        } else {
            int upper = c >> need;
            *to++ = x + (c - (upper << need) << have);
            x = upper;
            have = 5 - need;
        }
    }
    return 5;
}

static int are_bytes(const char *p, int count)
{
    while (count--) {
        if (*p < 0 || *p > 255) {
            return 0;
        }
        p++;
    }
    return 1;
}

/* No ends and no other marks among them? */
static int are_pieces(const char *p, int count)
{
    while (count--) {
        if (*p == 0 || *p < 0 && *p > END - CODES) {
            return 0;
        }
        p++;
    }
    return 1;
}

/* A whole group. Returns what it wrote, or -1. */
static int group(struct bincode *c, char *to, const char *p)
{
    int n;
    int bits;
    switch (c->what) {
    case CODE_HEX:
        if (!are_bytes(p, 1)) {
            return -1;
        }
        to[0] = digits16[*p / 16];
        to[1] = digits16[*p % 16];
        return 2;
    case CODE_UNHEX:
        n = digit16(p[0]);
        bits = digit16(p[1]);
        if (n < 0 || bits < 0) {
            return -1;
        }
        *to = n * 16 + bits;
        return 1;
    case CODE_BASE64:
        if (!are_bytes(p, 3)) {
            return -1;
        }
        to[0] = digits64[p[0] / 4];
        to[1] = digits64[p[0] % 4 * 16 + p[1] / 16];
        to[2] = digits64[p[1] % 16 * 4 + p[2] / 64];
        to[3] = digits64[p[2] % 64];
        return 4;
    case CODE_UNBASE64:
        n = p[3] != '=' ? 3 : p[2] != '=' ? 2 : 1;         /* bytes in it */
        bits = 0;
        for (int i = 0; i < 4; i++) {
            int digit = i > n ? 0 : digit64(p[i]);
            if (digit < 0) {
                return -1;
            }
            bits = bits * 64 + digit;
        }
        if (n < 3) {
            c->ended = 1;
            if (bits % (n == 2 ? 256 : 65536)) {
                return -1;             /* the bits that belong to no byte have to be 0 */
            }
        }
        to[0] = bits / 65536;
        to[1] = bits / 256 % 256;
        to[2] = bits % 256;
        return n;
    case CODE_PACK:
        return are_bytes(p, 7) ? put_packed(to, p) : -1;
    case CODE_UNPACK:
        return take_packed(to, p);
    case CODE_TRITS:
        return put_trits(to, p);
    case CODE_UNTRITS:
        return take_trits(to, p);
    }
    return -1;
}

/* A group of packed bytes waits until the tryte behind it is there: that may say that the last byte does not count. */
static int unpack_one(struct bincode *c, char *to, int tryte)
{
    int code = tryte < 0 ? tryte + CODES : tryte;
    int count = code == 0 ? 7 : code - END;      /* bytes in the last group */
    int written = 0;
    if (c->ended) {
        return -1;
    }
    if (code > 0 && count <= 0) {
        if (c->held == 4) {
            written = take_packed(to, c->part);
            c->held = 0;
        }
        c->part[c->held++] = tryte;
        return written;
    }
    c->ended = 1;
    if (code == 0 && c->held == 0) {
        return 0;
    }
    if (code != 0 && count > 6 || c->held != trytes_for(count)) {
        return -1;
    }
    for (int i = c->held; i < 4; i++) {
        c->part[i] = 1;
    }
    take_packed(to, c->part);
    for (int i = count; i < 7; i++) {
        if (to[i]) {
            return -1;                 /* something stands behind the end */
        }
    }
    c->held = 0;
    return count;
}

int bin_code(struct bincode *c, char *to, const char *from, int count)
{
    int size = group_in[c->what];
    int text = c->what == CODE_UNHEX || c->what == CODE_UNBASE64;
    char *start = to;
    int n;
    while (count > 0) {
        if (c->what == CODE_UNPACK && c->held == 4 && count > 4 && are_pieces(from, 5)) {
            n = take_packed(to, c->part);        /* neither this group nor the next one is the last */
            *(int *)c->part = *(const int *)from;
            *(int *)(c->part + 2) = *(const int *)(from + 2);
            from += 4;
            count -= 4;
        } else if (c->what == CODE_UNPACK) {
            n = unpack_one(c, to, *from++);
            count--;
        } else if (!text && c->held == 0 && count >= size) {
            n = group(c, to, from);
            from += size;
            count -= size;
        } else {
            int one = *from++;
            count--;
            if (text && c->held % 2 * (c->what == CODE_UNHEX) == 0
                && (one == ' ' || one == '\n' || one == '\r' || one == '\t')) {
                continue;
            }
            if (c->ended) {
                return -1;
            }
            c->part[c->held++] = one;
            if (c->held < size) {
                continue;
            }
            c->held = 0;
            n = group(c, to, c->part);
        }
        if (n < 0) {
            return -1;
        }
        to += n;
    }
    return to - start;
}

int bin_code_end(struct bincode *c, char *to)
{
    int held = c->held;
    char all[9];
    c->held = 0;
    if (c->what == CODE_UNPACK) {
        return c->ended ? 0 : -1;
    }
    if (c->what == CODE_PACK && held == 0) {
        *to = 0;
        return 1;
    }
    if (held == 0) {
        return 0;
    }
    memset(c->part + held, c->what == CODE_UNTRITS ? 121 : 0, 9 - held);
    switch (c->what) {
    case CODE_BASE64:
        if (group(c, to, c->part) < 0) {
            return -1;
        }
        to[3] = '=';
        if (held == 1) {
            to[2] = '=';
        }
        return 4;
    case CODE_PACK:
        if (group(c, all, c->part) < 0) {
            return -1;
        }
        memcpy(to, all, trytes_for(held));
        to[trytes_for(held)] = END + held;
        return trytes_for(held) + 1;
    case CODE_TRITS:
        group(c, all, c->part);
        held = (9 * held + 4) / 5;
        memcpy(to, all, held);
        return held;
    case CODE_UNTRITS:                 /* 1 to 4 trytes take 2, 4, 6 or 8 bytes */
        if (held % 2 || group(c, all, c->part) < 0) {
            return -1;
        }
        held /= 2;
        for (int i = held; i < 5; i++) {
            if (all[i]) {
                return -1;
            }
        }
        memcpy(to, all, held);
        return held;
    }
    return -1;                         /* half a byte, or base 64 without its = */
}

/* --- .TRB --- */

int trb_size(int trytes)
{
    return trytes < 0 || trytes > TRB_MOST ? -1 : trytes / 5 * 9 + (trytes % 5 * 9 + 4) / 5;
}

void trb_write(char *bytes, const struct trbhead *head)
{
    memset(bytes, 0, TRB_HEAD);
    memcpy(bytes, "TRB1", 4);
    bytes[4] = head->kind;
    bin_write(bytes + 8, head->trytes, 4, 0);
    u32_write(bytes + 12, head->crc, 0);
}

int trb_read(struct trbhead *head, const char *bytes, int count)
{
    if (count < TRB_HEAD || memcmp(bytes, "TRB1", 4) || bytes[4] < 0 || bytes[4] > TRB_PROGRAM
        || bytes[5] || bytes[6] || bytes[7]) {
        return 0;
    }
    if (!bin_read(&head->trytes, bytes + 8, 4, 0) || trb_size(head->trytes) < 0 || !u32_read(head->crc, bytes + 12, 0)) {
        return 0;
    }
    head->kind = bytes[4];
    return 1;
}

/* The same rule is in src/TernarySim.Core/Binary/TritFile.cs, so that both write the same file. */
void trb_look(struct trblook *look, const char *trytes, int count)
{
    for (int i = 0; i < count; i++) {
        int c = trytes[i];
        if (look->count < 4) {
            look->first[look->count] = c;
        }
        look->count++;
        look->text += c >= 32 && c < 127 || c >= 160 || c == '\n' || c == '\r' || c == '\t' || c == '\f';
        look->bytes += c >= 0 && c < 256;
    }
}

int trb_kind(const struct trblook *look)
{
    if (look->count >= 27 && look->first[0] == 'T' && look->first[1] == 'X' && look->first[2] == 1 && look->first[3] == 0) {
        return TRB_PROGRAM;
    }
    return look->text == look->count ? TRB_TEXT : look->bytes == look->count ? TRB_BYTES : TRB_TRYTES;
}
