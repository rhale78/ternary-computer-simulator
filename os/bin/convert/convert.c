/* CONVERT - writes the content of a file in another form.   CONVERT from to [/FROM:form] [/TO:form] [/E:CRLF] [/E:LF] [/R]
   The forms are explained in docs/spec/12-binary.md. In between everything is one row of trytes: characters, bytes from
   0 to 255 or any others. So every form needs one reader and one writer, and nothing has to be in memory as a whole. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <binary.h>
#include <tools.h>

#define PIECE 1458                     /* trytes that are read at once: two sectors */
#define PART  729                      /* trytes that go through the writer at once */

enum { TEXT, TRYTES, UTF8, UTF16, UTF16BE, LATIN1, CP437, BYTES, PACKED, TRITS, HEX, BASE64, FORMS };

static const char *names[FORMS] = {
    "TEXT", "TRYTES", "UTF8", "UTF16", "UTF16BE", "LATIN1", "CP437", "BYTES", "PACKED", "TRITS", "HEX", "BASE64"
};

static char *from;
static char *to;
static int input;
static int output;
static int from_form = -1;
static int to_form = -1;
static int replace;                    /* '?' with /R, otherwise 0: stop at what cannot be taken over */
static int ends;                       /* 0 as they are, 1 all LF, 2 all CR LF */

static char piece[PIECE];              /* as it is in the file */
static char row[2 * PIECE + 20];       /* the trytes it stands for */
static char part[2 * PART + 2];        /* some of them with other ends of lines */
static char result[7 * PART];          /* as it will be in the new file */
static char lines[7 * PART + 200];     /* the same with an end of line now and then */

static struct bintext reading;
static struct bintext writing;
static struct bincode decoder;
static struct bincode encoder;
static struct trblook look;
static int crc[2];
static int written;                    /* trytes that came from the reader */
static int column;                     /* of HEX and BASE64 */
static int waiting;                    /* a CR was the last character, and nobody knows yet what follows */

static int refuse(const char *path, const char *why)
{
    fflush(stdout);
    fprintf(stderr, "%s: %s\n", path, why);
    return 0;
}

static int is_text(int form)
{
    return form >= UTF8 && form <= CP437;
}

static int text_code(int form)
{
    return form - UTF8 + TEXT_UTF8;
}

static int on_host(const char *path)
{
    char full[PATH_MAX];
    path_full(full, path);
    return toupper(full[0]) == 'H';
}

/* Reads until the buffer is full or the file ends. */
static int read_full(char *buffer, int room)
{
    int done = 0;
    while (done < room) {
        int count = dos_read(input, buffer + done, room - done);
        if (count < 0) {
            tool_error(from, count);
            return count;
        }
        if (count == 0) {
            break;
        }
        done += count;
    }
    return done;
}

static int put(const char *trytes, int count)
{
    while (count > 0) {
        int done = dos_write(output, trytes, count);
        if (done <= 0) {
            tool_error(to, done ? done : E_DISKFULL);
            return 0;
        }
        trytes += done;
        count -= done;
    }
    return 1;
}

/* --- the writer --- */

/* Negative values are no characters. Returns how many are fine, with /R all. */
static int characters(char *text, int count, struct bintext *job)
{
    for (int i = 0; i < count; i++) {
        if (text[i] < 0) {
            job->foreign++;
            if (replace == 0) {
                return i;
            }
            text[i] = replace;
        }
    }
    return count;
}

/* HEX and BASE64 are written in lines, which end with a line feed; the last one, too. */
static int put_lines(int count, int end)
{
    int width = to_form == HEX ? 64 : 76;
    int n = 0;
    for (int i = 0; i < count; i++) {
        lines[n++] = result[i];
        if (++column == width) {
            lines[n++] = '\n';
            column = 0;
        }
    }
    if (end && column) {
        lines[n++] = '\n';
    }
    return put(lines, n);
}

static int put_coded(int count, int end)
{
    if (to_form == HEX || to_form == BASE64) {
        return put_lines(count, end);
    }
    if (to_form == TRITS) {
        bin_crc32(crc, result, count);
    }
    return put(result, count);
}

static int write_part(char *trytes, int count)
{
    if (count > TRB_MOST - written) {
        return refuse(from, "is too large");
    }
    if (to_form == TRYTES) {
        written += count;
        return put(trytes, count);
    }
    if (to_form == TEXT || is_text(to_form)) {
        int at = 0;
        while (at < count) {
            int n = 0;
            if (to_form == TEXT) {
                writing.taken = characters(trytes + at, count - at, &writing);
                if (!put(trytes + at, writing.taken)) {
                    return 0;
                }
            } else {
                n = bin_write_text(result, sizeof(result), trytes + at, count - at, &writing);
                if (!put(result, n)) {
                    return 0;
                }
            }
            at += writing.taken;
            if (replace == 0 && writing.foreign) {
                fflush(stdout);
                fprintf(stderr, "%s: tryte %d is %d, which is no character of %s. /R writes a ? for such\n",
                        from, written + at, trytes[at], names[to_form]);
                return 0;
            }
        }
        written += count;
        return 1;
    }
    if (to_form != TRITS) {
        for (int i = 0; i < count; i++) {
            if (trytes[i] < 0 || trytes[i] > 255) {
                fflush(stdout);
                fprintf(stderr, "%s: tryte %d is %d, and a byte is 0 to 255. /TO:TRITS takes every value\n",
                        from, written + i, trytes[i]);
                return 0;
            }
        }
    }
    written += count;
    if (to_form == BYTES) {
        return put(trytes, count);
    }
    trb_look(&look, trytes, count);
    return put_coded(bin_code(&encoder, result, trytes, count), 0);
}

/* Changes the ends of lines, if that is wanted, and gives the trytes to the writer in small parts. */
static int write_row(char *trytes, int count)
{
    if (ends == 0) {
        for (int at = 0; at < count; at += PART) {
            if (!write_part(trytes + at, count - at < PART ? count - at : PART)) {
                return 0;
            }
        }
        return 1;
    }
    while (count > 0) {
        int n = 0;
        while (count > 0 && n < 2 * PART) {
            int c = *trytes++;
            count--;
            if (waiting) {
                waiting = 0;
                if (c != '\n') {
                    part[n++] = '\r';
                }
            }
            if (c == '\r') {
                waiting = 1;
                continue;
            }
            if (c == '\n' && ends == 2) {
                part[n++] = '\r';
            }
            part[n++] = c;             /* two more than the limit of the loop at most */
        }
        for (int at = 0; at < n; at += PART) {
            if (!write_part(part + at, n - at < PART ? n - at : PART)) {
                return 0;
            }
        }
    }
    return 1;
}

static int begin_writing(void)
{
    static const char marks[2][2] = { { 0xFF, 0xFE }, { 0xFE, 0xFF } };
    static const char empty[TRB_HEAD];
    static const int codes[4] = { CODE_PACK, CODE_TRITS, CODE_HEX, CODE_BASE64 };
    writing.code = text_code(to_form);
    writing.replace = replace;
    writing.last = 1;
    if (to_form >= PACKED) {
        bin_code_start(&encoder, codes[to_form - PACKED]);
    }
    if (to_form == UTF16 || to_form == UTF16BE) {
        return put(marks[to_form - UTF16], 2);
    }
    return to_form != TRITS || put(empty, TRB_HEAD);        /* the real one when everything is known */
}

static int end_writing(void)
{
    struct trbhead head;
    if (waiting) {
        part[0] = '\r';
        waiting = 0;
        if (!write_part(part, 1)) {
            return 0;
        }
    }
    if (to_form >= PACKED && !put_coded(bin_code_end(&encoder, result), 1)) {
        return 0;
    }
    if (to_form != TRITS) {
        return 1;
    }
    head.kind = trb_kind(&look);
    head.trytes = written;
    memcpy(head.crc, crc, sizeof(crc));
    trb_write(result, &head);
    if (dos_seek(output, 0, SEEK_SET) != 0) {
        return refuse(to, "TRITS needs a file, because its head is written last");
    }
    return put(result, TRB_HEAD);
}

/* --- the reader --- */

static int read_text(void)
{
    int held = 0;
    int at = 0;                        /* of the piece in the file */
    int end = 0;
    int mark = -1;
    reading.code = text_code(from_form);
    reading.replace = replace;
    while (!end) {
        int used = 0;
        int count = read_full(piece + held, PIECE - held);
        if (count < 0) {
            return 0;
        }
        end = count < PIECE - held;
        count += held;
        if (mark < 0) {
            int code;
            mark = bin_text_mark(piece, count, &code);
            if (mark && (code == reading.code || code != TEXT_UTF8 && (from_form == UTF16 || from_form == UTF16BE))) {
                reading.code = code;
                used = mark;
            }
        }
        reading.last = end;
        while (used < count) {
            int n = bin_read_text(row, PIECE, piece + used, count - used, &reading);
            used += reading.taken;
            if (!write_row(row, n)) {
                return 0;
            }
            if (replace == 0 && reading.broken + reading.foreign) {
                fflush(stdout);
                if (reading.broken) {
                    fprintf(stderr, "%s: what begins at byte %d is no %s. /R reads it as ?\n", from, at + used, names[from_form]);
                } else {
                    fprintf(stderr, "%s: the character at byte %d is above 9841. /R reads it as ?\n", from, at + used);
                }
                return 0;
            }
            if (reading.taken == 0) {
                break;                 /* half a character: the rest is in the next piece */
            }
        }
        at += used;
        held = count - used;
        memmove(piece, piece + used, held);
    }
    return 1;
}

/* PACKED, HEX, BASE64 and the inside of TRITS. left: so many trytes follow, or -1 when nobody knows. */
static int read_coded(int what, int left, int *sum)
{
    int count;
    int n;
    bin_code_start(&decoder, what);
    while ((count = read_full(piece, PIECE)) > 0) {
        if (left >= 0 && count > left) {
            return refuse(from, "is damaged: it is longer than its head says");
        }
        left = left < 0 ? left : left - count;
        if (sum && !bin_crc32(sum, piece, count)) {
            return refuse(from, "is damaged: it holds what is no byte");
        }
        n = bin_code(&decoder, row, piece, count);
        if (n < 0) {
            fflush(stdout);
            fprintf(stderr, "%s: this is no %s\n", from, names[from_form]);
            return 0;
        }
        if (!write_row(row, n)) {
            return 0;
        }
    }
    if (count < 0) {
        return 0;
    }
    n = left > 0 ? -1 : bin_code_end(&decoder, row);
    if (n < 0) {
        fflush(stdout);
        fprintf(stderr, "%s: the end is missing, or it is no %s\n", from, names[from_form]);
        return 0;
    }
    return write_row(row, n);
}

static int read_trits(void)
{
    struct trbhead head;
    int sum[2] = { 0, 0 };
    int count = read_full(piece, TRB_HEAD);
    if (count < 0) {
        return 0;
    }
    if (!trb_read(&head, piece, count)) {
        return refuse(from, "has no head of a .TRB file, or a damaged one");
    }
    if (!read_coded(CODE_UNTRITS, trb_size(head.trytes), sum)) {
        return 0;
    }
    return u32_compare(sum, head.crc) == 0 || refuse(from, "is damaged: the check sum is wrong");
}

static int read_plain(void)
{
    int at = 0;
    int count;
    while ((count = read_full(piece, PIECE)) > 0) {
        if (from_form == BYTES) {
            for (int i = 0; i < count; i++) {
                if (piece[i] < 0 || piece[i] > 255) {
                    fflush(stdout);
                    fprintf(stderr, "%s: tryte %d is %d, and a byte is 0 to 255\n", from, at + i, piece[i]);
                    return 0;
                }
            }
        } else if (from_form == TEXT) {
            int good = characters(piece, count, &reading);
            if (good < count) {
                fflush(stdout);
                fprintf(stderr, "%s: tryte %d is %d and no character. /R reads it as ?\n", from, at + good, piece[good]);
                return 0;
            }
        }
        if (!write_row(piece, count)) {
            return 0;
        }
        at += count;
    }
    return count == 0;
}

static int read_all(void)
{
    if (is_text(from_form)) {
        return read_text();
    }
    if (from_form == TRITS) {
        return read_trits();
    }
    if (from_form == PACKED || from_form == HEX || from_form == BASE64) {
        return read_coded(from_form == PACKED ? CODE_UNPACK : from_form == HEX ? CODE_UNHEX : CODE_UNBASE64, -1, NULL);
    }
    return read_plain();
}

/* --- which form? --- */

/* HEX and BASE64 are texts like others, so they are never guessed. */
static int guess(int host)
{
    struct bintext job = { TEXT_UTF8, '?' };
    int code;
    int large = 0;
    int high = 0;
    int control = 0;
    const char *extension = path_extension(from);
    int count = read_full(piece, PIECE);
    if (count < 0) {
        return -1;
    }
    if (count >= 4 && memcmp(piece, "TRB1", 4) == 0) {
        return TRITS;
    }
    if (host && (stricmp(extension, ".EXE") == 0 || stricmp(extension, ".PIC") == 0 || stricmp(extension, ".PAK") == 0)) {
        return TRYTES;
    }
    for (int i = 0; i < count; i++) {
        int c = piece[i];
        if (c < 0) {
            return TRYTES;
        }
        large += c > 255;
        high += c > 127;
        control += c < 32 && !isspace(c) && c != 27;
    }
    if (large) {
        return TEXT;
    }
    if (bin_text_mark(piece, count, &code)) {
        return code == TEXT_UTF8 ? UTF8 : code == TEXT_UTF16 ? UTF16 : UTF16BE;
    }
    job.last = count < PIECE;
    bin_read_text(row, PIECE, piece, count, &job);
    if (host) {
        return memchr(piece, 0, count) || job.broken ? BYTES : UTF8;
    }
    return control ? BYTES : high && job.broken == 0 ? UTF8 : TEXT;
}

static int form_for(const char *path)
{
    static const char *const known[] = { ".TRB", ".EXE", ".PIC", ".PAK", ".HEX", ".B64", ".TXT" };
    static const int forms[] = { TRITS, TRYTES, TRYTES, TRYTES, HEX, BASE64, TEXT };
    for (int i = 0; i < 7; i++) {
        if (stricmp(path_extension(path), known[i]) == 0) {
            return forms[i];
        }
    }
    return BYTES;
}

static int form_of(const char *name)
{
    for (int i = 0; i < FORMS; i++) {
        if (stricmp(name, names[i]) == 0) {
            return i;
        }
    }
    fprintf(stderr, "There is no form %s. Try HELP CONVERT\n", name);
    return -1;
}

/* Trytes go the usual way, and drive H looks at the name. Everything else is made of bytes there. */
static int mode_for(int form)
{
    return form == TRYTES || form == PACKED ? 0 : O_BYTES;
}

static int wrong(const char *text, const char *what)
{
    fprintf(stderr, text, what);
    return 2;
}

static int read_arguments(int argc, char **argv)
{
    for (int i = 1; i < argc; i++) {
        char *p = argv[i];
        if (strnicmp(p, "/FROM:", 6) == 0) {
            from_form = form_of(p + 6);
            if (from_form < 0) {
                return 2;
            }
        } else if (strnicmp(p, "/TO:", 4) == 0) {
            to_form = form_of(p + 4);
            if (to_form < 0) {
                return 2;
            }
        } else if (stricmp(p, "/E:CRLF") == 0) {
            ends = 2;
        } else if (stricmp(p, "/E:LF") == 0) {
            ends = 1;
        } else if (stricmp(p, "/R") == 0) {
            replace = '?';
        } else if (p[0] == '/' && (p[1] && p[2] == 0 || strchr(p, ':'))) {
            return wrong("CONVERT does not know the switch %s. Try HELP CONVERT\n", p);
        } else if (from == NULL) {
            from = p;
        } else if (to == NULL) {
            to = p;
        } else {
            return wrong("CONVERT takes two names, and %s is one more. Try HELP CONVERT\n", p);
        }
    }
    if (to == NULL) {
        return wrong("CONVERT needs %s. Try HELP CONVERT\n", "a file and a name for the new one");
    }
    if (tool_sameplace(from, to)) {
        return wrong("%s cannot be converted into itself. Give the new file another name\n", from);
    }
    return 0;
}

int main(int argc, char **argv)
{
    int host;
    int good;
    int closed;
    if (help_wanted(argc, argv, "CONVERT")) {
        return 0;
    }
    if (read_arguments(argc, argv)) {
        return 2;
    }
    host = on_host(from);
    if (from_form < 0) {
        input = dos_open(from, O_READ + O_BYTES);
        if (input < 0) {
            tool_error(from, input);
            return 1;
        }
        from_form = guess(host);
        dos_close(input);
        if (from_form < 0) {
            return 1;
        }
        printf("%s: taken for %s\n", from, names[from_form]);
    }
    if (to_form < 0) {
        to_form = form_for(to);
    }
    /* A text on drive H is UTF-8, and its lines may end as those of Windows do. */
    if (host && from_form == TEXT) {
        from_form = UTF8;
        ends = ends ? ends : 1;
    }
    if (on_host(to) && to_form == TEXT) {
        to_form = UTF8;
    }
    input = dos_open(from, O_READ + mode_for(from_form));
    if (input < 0) {
        tool_error(from, input);
        return 1;
    }
    output = dos_open(to, O_CREATE + mode_for(to_form));
    if (output < 0) {
        tool_error(to, output);
        return 1;
    }
    good = begin_writing() && read_all() && end_writing();
    dos_close(input);
    if (!good) {
        dos_discard(output);           /* the old file is back, if there was one */
        return 1;
    }
    closed = dos_close(output);
    if (closed < 0) {
        tool_error(to, closed);
        return 1;
    }
    printf("%s: %s, %d %s\n", to, names[to_form], written,
           from_form == TRYTES || from_form == TRITS || to_form == TRITS ? "trytes" : is_text(from_form) || from_form == TEXT ? "characters" : "bytes");
    if (reading.broken + reading.foreign + writing.foreign) {
        printf("%d of them became a ?\n", reading.broken + reading.foreign + writing.foreign);
    }
    return 0;
}
