/* entity.c - the characters of a page. */
#include <string.h>
#include <ctype.h>
#include <binary.h>
#include "page.h"

/* The names of characters, sorted by nothing: they are put into boxes at the first use. */
struct name { const char *name; int c; };
static const struct name names[] = {
    { "amp", '&' }, { "lt", '<' }, { "gt", '>' }, { "quot", '"' }, { "apos", '\'' }, { "nbsp", 160 },
    { "iexcl", 161 }, { "cent", 162 }, { "pound", 163 }, { "curren", 164 }, { "yen", 165 }, { "brvbar", 166 }, { "sect", 167 },
    { "uml", 168 }, { "copy", 169 }, { "ordf", 170 }, { "laquo", 171 }, { "not", 172 }, { "shy", 173 }, { "reg", 174 },
    { "macr", 175 }, { "deg", 176 }, { "plusmn", 177 }, { "sup2", 178 }, { "sup3", 179 }, { "acute", 180 }, { "micro", 181 },
    { "para", 182 }, { "middot", 183 }, { "cedil", 184 }, { "sup1", 185 }, { "ordm", 186 }, { "raquo", 187 }, { "frac14", 188 },
    { "frac12", 189 }, { "frac34", 190 }, { "iquest", 191 }, { "Agrave", 192 }, { "Aacute", 193 }, { "Acirc", 194 },
    { "Atilde", 195 }, { "Auml", 196 }, { "Aring", 197 }, { "AElig", 198 }, { "Ccedil", 199 }, { "Egrave", 200 },
    { "Eacute", 201 }, { "Ecirc", 202 }, { "Euml", 203 }, { "Igrave", 204 }, { "Iacute", 205 }, { "Icirc", 206 },
    { "Iuml", 207 }, { "ETH", 208 }, { "Ntilde", 209 }, { "Ograve", 210 }, { "Oacute", 211 }, { "Ocirc", 212 },
    { "Otilde", 213 }, { "Ouml", 214 }, { "times", 215 }, { "Oslash", 216 }, { "Ugrave", 217 }, { "Uacute", 218 },
    { "Ucirc", 219 }, { "Uuml", 220 }, { "Yacute", 221 }, { "THORN", 222 }, { "szlig", 223 }, { "agrave", 224 },
    { "aacute", 225 }, { "acirc", 226 }, { "atilde", 227 }, { "auml", 228 }, { "aring", 229 }, { "aelig", 230 },
    { "ccedil", 231 }, { "egrave", 232 }, { "eacute", 233 }, { "ecirc", 234 }, { "euml", 235 }, { "igrave", 236 },
    { "iacute", 237 }, { "icirc", 238 }, { "iuml", 239 }, { "eth", 240 }, { "ntilde", 241 }, { "ograve", 242 },
    { "oacute", 243 }, { "ocirc", 244 }, { "otilde", 245 }, { "ouml", 246 }, { "divide", 247 }, { "oslash", 248 },
    { "ugrave", 249 }, { "uacute", 250 }, { "ucirc", 251 }, { "uuml", 252 }, { "yacute", 253 }, { "thorn", 254 },
    { "yuml", 255 }, { "OElig", 338 }, { "oelig", 339 }, { "Scaron", 352 }, { "scaron", 353 }, { "Yuml", 376 }, { "fnof", 402 },
    { "alpha", 945 }, { "beta", 946 }, { "gamma", 947 }, { "delta", 948 }, { "epsilon", 949 }, { "lambda", 955 }, { "mu", 956 },
    { "pi", 960 }, { "sigma", 963 }, { "tau", 964 }, { "phi", 966 }, { "omega", 969 }, { "Delta", 916 }, { "Pi", 928 },
    { "Sigma", 931 }, { "Omega", 937 }, { "ensp", 8194 }, { "emsp", 8195 }, { "thinsp", 8201 }, { "zwnj", 8204 }, { "zwj", 8205 },
    { "ndash", 8211 }, { "mdash", 8212 }, { "lsquo", 8216 }, { "rsquo", 8217 }, { "sbquo", 8218 }, { "ldquo", 8220 },
    { "rdquo", 8221 }, { "bdquo", 8222 }, { "dagger", 8224 }, { "Dagger", 8225 }, { "bull", 8226 }, { "hellip", 8230 },
    { "permil", 8240 }, { "prime", 8242 }, { "Prime", 8243 }, { "lsaquo", 8249 }, { "rsaquo", 8250 }, { "euro", 8364 },
    { "trade", 8482 }, { "larr", 8592 }, { "uarr", 8593 }, { "rarr", 8594 }, { "darr", 8595 }, { "harr", 8596 }, { "rArr", 8658 },
    { "hArr", 8660 }, { "minus", 8722 }, { "radic", 8730 }, { "infin", 8734 }, { "asymp", 8776 }, { "ne", 8800 }, { "le", 8804 },
    { "ge", 8805 }, { "sum", 8721 }, { "part", 8706 }, { "times", 215 }, { "loz", 9674 }, { "check", 10003 }, { "star", 9734 },
    { "lbrack", '[' }, { "rbrack", ']' }, { "lpar", '(' }, { "rpar", ')' }, { "colon", ':' }, { "comma", ',' }, { "period", '.' },
    { "sol", '/' }, { "bsol", '\\' }, { "num", '#' }, { "dollar", '$' }, { "percnt", '%' }, { "excl", '!' }, { "quest", '?' },
    { "ast", '*' }, { "plus", '+' }, { "equals", '=' }, { "lowbar", '_' }, { "vert", '|' }, { "Tab", '\t' }, { "NewLine", '\n' },
};
#define NAMES   (sizeof(names) / sizeof(struct name))
#define LONGEST 9
#define BOXES   81
static char box[BOXES];                /* 1 + the first name in it */
static char next_name[NAMES];

/* What Windows puts at 128 to 159, where Latin-1 has control characters. 0: nothing. */
static const char windows[32] = { 8364, 0, 8218, 402, 8222, 8230, 8224, 8225, 710, 8240, 352, 8249, 338, 0, 381, 0,
    0, 8216, 8217, 8220, 8221, 8226, 8211, 8212, 732, 8482, 353, 8250, 339, 0, 382, 376 };

static int box_of(const char *name, int length)
{
    return (name[0] * 5 + name[length - 1] * 3 + name[length / 2] + length) % BOXES;
}

static void fill_boxes(void)
{
    for (int i = 0; i < NAMES; i++) {
        int b = box_of(names[i].name, strlen(names[i].name));
        next_name[i] = box[b];
        box[b] = i + 1;
    }
}

int entity(const char *text, int *at, int end, int strict)
{
    int p = *at;
    int length = 0;
    int c = 0;
    if (p < end && text[p] == '#') {
        int base = 10;
        int digits = 0;
        p++;
        if (p < end && (text[p] == 'x' || text[p] == 'X')) {
            base = 16;
            p++;
        }
        while (p < end && text[p] < 128 && (base == 16 ? isxdigit(text[p]) : isdigit(text[p]))) {
            int digit = toupper(text[p++]);
            if (c < 1000000) {                   /* however many digits there are */
                c = c * base + digit - (digit > '9' ? 'A' - 10 : '0');
            }
            digits++;
        }
        if (digits == 0) {
            return 0;
        }
        *at = p + (p < end && text[p] == ';');
        return c >= 128 && c < 160 ? windows[c - 128] ? windows[c - 128] : ' ' : c > 0 && c <= 9841 ? c : '?';
    }
    while (p + length < end && length < LONGEST && text[p + length] < 128 && isalnum(text[p + length])) {
        length++;
    }
    if (length < 2) {
        return 0;
    }
    if (strict && (p + length >= end || text[p + length] != ';')) {
        return 0;                                /* ?a=1&copy=2 in an address is no © */
    }
    if (box[box_of("amp", 3)] == 0) {
        fill_boxes();
    }
    for (int i = box[box_of(text + p, length)]; i; i = next_name[i - 1]) {
        const char *name = names[i - 1].name;
        if (strncmp(name, text + p, length) == 0 && name[length] == 0) {
            p += length;
            *at = p + (p < end && text[p] == ';');
            return names[i - 1].c;
        }
    }
    return 0;
}

/* The screen has some 720 characters. Others that look almost like one of them become that one. */
int known_letter(int c)
{
    static const char alike[][2] = {
        { 8208, '-' }, { 8209, '-' }, { 8210, 8211 }, { 8213, 8212 }, { 8219, 8216 }, { 8223, 8220 }, { 8228, '.' }, { 8231, 183 },
        { 8242, '\'' }, { 8243, '"' }, { 8245, 96 }, { 8260, '/' }, { 8259, 8226 }, { 8227, 9658 }, { 8729, 183 }, { 8901, 183 },
        { 8224, '+' }, { 8225, 8800 }, { 710, '^' }, { 732, '~' }, { 9674, 9670 }, { 9702, 9702 }, { 9733, '*' }, { 9734, '*' },
        { 402, 'f' }, { 8674, 8594 }, { 8250, 8250 },
    };
    if (c < 127) {
        return c >= ' ' ? c : c == '\t' || c == '\n' ? ' ' : 0;
    }
    if (c < 8192) {
        if (c < 160 || c == 173 || c >= 768 && c < 880) {
            return 0;                            /* control characters, a place to divide, and marks above others */
        }
        if (c != 160 && c != 402 && c != 710 && c != 732) {
            return c;
        }
    }
    if (c == 160 || c >= 8192 && c <= 8202 || c == 8239 || c == 8287) {
        return ' ';
    }
    if (c >= 8203 && c <= 8207 || c >= 8232 && c <= 8238 || c >= 8288 && c <= 8303) {
        return 0;                                /* of no width, or they would turn the direction of the text */
    }
    for (int i = 0; i < sizeof(alike) / sizeof(alike[0]); i++) {
        if (alike[i][0] == c) {
            return alike[i][1];
        }
    }
    return c;
}

int put_utf8(char *to, int c)
{
    if (c < 128) {
        to[0] = c;
        return 1;
    }
    if (c < 2048) {
        to[0] = 192 + c / 64;
        to[1] = 128 + c % 64;
        return 2;
    }
    to[0] = 224 + c / 4096;
    to[1] = 128 + c / 64 % 64;
    to[2] = 128 + c % 64;
    return 3;
}

void clean_text(char *text)
{
    char *to = text;
    for (; *text; text++) {
        int c = known_letter(*text);
        if (c) {
            *to++ = c;
        }
    }
    *to = 0;
}

/* What <meta charset=...> near the beginning says: 1 and the name. */
static int told_charset(const char *text, int count, char *to, int size)
{
    static char start[1025];
    char *p = start;
    count = count < 1024 ? count : 1024;
    for (int i = 0; i < count; i++) {
        start[i] = text[i] > 0 && text[i] < 128 ? text[i] : ' ';
    }
    start[count] = 0;
    while ((p = stristr(p, "charset")) != NULL) {
        int length = 0;
        p += 7;
        p += strspn(p, " ");
        if (*p == '=') {
            p++;
            p += strspn(p, " \"'");
            while (length < size - 1 && (isalnum(p[length]) || p[length] == '-' || p[length] == '_')) {
                to[length] = p[length];
                length++;
            }
            to[length] = 0;
            return length > 0;
        }
    }
    return 0;
}

/* How many plain letters come next. In all codes but UTF-16 they are the same, so nothing has to be done to them. */
static int plain_letters(const char *text, int count)
{
    const char *p = text;
    const char *end = text + count;
    while (p < end && *p < 128) {
        p++;
    }
    return p - text;
}

int to_letters(char *text, int count, const char *charset, int html)
{
    static char piece[500];
    char told[21];
    struct bintext job;
    int code = TEXT_UTF8;
    int at = bin_text_mark(text, count < 4 ? count : 4, &code);
    int length = 0;
    int guess = 0;
    memset(&job, 0, sizeof(job));
    if (at == 0) {
        if (*charset == 0 && html && told_charset(text, count, told, sizeof(told))) {
            charset = told;
        }
        code = stricmp(charset, "utf-8") == 0 || stricmp(charset, "utf8") == 0 ? TEXT_UTF8
            : stricmp(charset, "utf-16le") == 0 || stricmp(charset, "utf-16") == 0 ? TEXT_UTF16
            : stricmp(charset, "utf-16be") == 0 ? TEXT_UTF16BE : TEXT_LATIN1;
        if (code >= TEXT_UTF16 && code <= TEXT_UTF16BE && charset == told) {
            code = TEXT_UTF8;                    /* we could not have read that in UTF-16 */
        }
        if (*charset == 0) {
            code = TEXT_UTF8;
            guess = 1;
        }
    }
    /* What nobody has told is UTF-8, unless it cannot be. */
    for (int i = at; guess && i < count; i += job.taken) {
        i += plain_letters(text + i, count - i);
        job.code = TEXT_UTF8;
        job.replace = '?';
        job.last = count - i <= 500;
        bin_read_text(piece, 500, text + i, job.last ? count - i : 500, &job);
        if (job.broken > 0) {
            code = TEXT_LATIN1;
            guess = 0;
        }
        if (job.taken == 0) {
            break;
        }
    }
    job.code = code;
    job.replace = '?';
    while (at < count) {
        int some = code == TEXT_UTF8 || code == TEXT_LATIN1 ? plain_letters(text + at, count - at) : 0;
        int letters;
        if (some > 0) {
            if (length != at) {
                memmove(text + length, text + at, some);
            }
            length += some;
            at += some;
            continue;
        }
        some = count - at < 60 ? count - at : 60;          /* soon there will be plain letters again */
        job.last = at + some == count;
        letters = bin_read_text(piece, 500, text + at, some, &job);
        if (job.taken == 0) {
            break;
        }
        at += job.taken;
        for (int i = 0; i < letters; i++) {      /* never more letters than bytes, so this stays behind what is read */
            int c = piece[i];
            if (c >= 128 && c < 160 && code == TEXT_LATIN1) {
                c = windows[c - 128];
            }
            text[length++] = c;
        }
    }
    return length;
}
