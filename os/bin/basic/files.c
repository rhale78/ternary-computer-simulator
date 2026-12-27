/* files.c - OPEN, CLOSE, PRINT #, INPUT #, INPUT$, EOF, KILL, and FILES at the prompt. The serial port is a file, too: serial.c. */
#include "basic.h"

static FILE *files[MOST_FILES + 1];    /* COM1 for the serial port */
#define COM1 ((FILE *)1)               /* never looked into */
static char modes[MOST_FILES + 1];     /* 'r', 'w' or 'a', 'R' for RANDOM and 'B' for BINARY */
static int lengths[MOST_FILES + 1];    /* of a record */
static int record_at[MOST_FILES + 1];  /* the next record, or the next place in a BINARY file, from 0 */
static int ended[MOST_FILES + 1];      /* GET has met the end */
static FILE *page;                     /* what show_page() is reading */

static FILE *any_file(int number)
{
    if (number < 1 || number > MOST_FILES) {
        fail("Files have the numbers 1 to 9");
    }
    if (files[number] == NULL) {
        failf("The file #%d is not open", number);
    }
    return files[number];
}

FILE *file_number(int number, int writing)
{
    FILE *f = any_file(number);
    if (modes[number] == 'R' && f != COM1) {
        failf("The file #%d is open for RANDOM: GET and PUT use it", number);
    }
    if (modes[number] != 'B' && modes[number] != 'R' && writing == (modes[number] == 'r')) {
        failf(writing ? "The file #%d is open for INPUT, not for OUTPUT" : "The file #%d is open for OUTPUT, not for INPUT",
              number);
    }
    return f;
}

int files_stay;

int files_close(void)
{
    int result = 0;
    if (files_stay) {
        return 0;
    }
    channel = 0;
    for (int i = 1; i <= MOST_FILES; i++) {
        if (files[i]) {
            FILE *f = files[i];
            files[i] = NULL;
            if (f == COM1) {
                port_close();
            } else if (fclose(f) != 0) {
                result = -1;
            }
        }
    }
    return result;
}

static void close_number(int number)
{
    FILE *f = any_file(number);
    if (f == COM1) {
        port_send();                   /* what is left of a PRINT # that was stopped */
        port_close();
    }
    files[number] = NULL;
    if (f != COM1 && fclose(f) != 0) {
        fail("The file could not be written to its end. Is the disk full?");
    }
}

union cell *do_freefile(union cell *sp)
{
    int number = 1;
    while (number <= MOST_FILES && files[number]) {
        number++;
    }
    if (number > MOST_FILES) {
        fail("Too many open files: there are only the numbers 1 to 9");
    }
    (++sp)->whole = number;
    return sp;
}

/* mode as a text, number, name, length or -1: puts them into the order of do_open() */
union cell *do_open_old(union cell *sp)
{
    static const char modes_now[] = "IOARB";
    static const char meant[] = { 'r', 'w', 'a', 'R', 'B' };
    struct text *mode = sp[-3].text;
    const char *found = mode ? strchr(modes_now, toupper(mode->at[0])) : NULL;
    if (found == NULL || *found == 0) {
        fail("The first word of this OPEN is \"I\", \"O\", \"A\", \"R\" or \"B\"");
    }
    sp[-3].text = sp[-1].text;
    sp[-1].whole = meant[found - modes_now];
    if (sp->whole == -1) {
        sp->whole = sp[-1].whole == 'B' ? 1 : 128;
    }
    text_drop(mode);
    return do_open(sp);
}

/* name, number, mode, length of a record */
union cell *do_open(union cell *sp)
{
    char mode[2];
    int number = sp[-2].whole;
    int length = sp->whole;
    char *name = text_at(sp[-3].text);
    int direct = sp[-1].whole == 'R' || sp[-1].whole == 'B';
    mode[0] = sp[-1].whole;
    mode[1] = 0;
    if (length < 1 || length > 19683) {
        fail("A record has a length from 1 to 19683");
    }
    if (number < 1 || number > MOST_FILES) {
        fail("Files have the numbers 1 to 9");
    }
    if (files[number]) {
        failf("The number #%d belongs to another open file", number);
    }
    if (is_port(name)) {
        port_open(name);
        files[number] = COM1;
    } else {
        files[number] = !direct ? fopen(name, mode) : path_exists(name) ? fopen(name, "r+") : fopen(name, "w+");
    }
    if (files[number] == NULL) {
        failf("I cannot open %.80s: %s", name, strerror(errno));
    }
    modes[number] = mode[0];
    lengths[number] = length;
    record_at[number] = 0;
    ended[number] = 0;
    width_forget(number);
    text_drop(sp[-3].text);
    return sp - 4;
}

union cell *do_close(union cell *sp)
{
    close_number(sp->whole);
    return sp - 1;
}

union cell *do_close_all(union cell *sp)
{
    for (int i = 1; i <= MOST_FILES; i++) {
        if (files[i]) {
            close_number(i);
        }
    }
    return sp;
}

/* PRINT #n sends all output into the file until the statement is over. */
union cell *do_channel(union cell *sp)
{
    file_number(sp->whole, 1);
    channel = sp->whole;
    return sp - 1;
}

union cell *do_channel_end(union cell *sp)
{
    channel = 0;
    port_send();
    return sp;
}

void file_write(int number, const char *text, int length)
{
    FILE *f = file_number(number, 1);
    if (f == COM1) {
        port_put(text, length);
    } else if (fwrite(text, 1, length, f) != length) {
        fail(errno == E_DISKFULL ? "The disk is full" : "I cannot write into this file");
    }
}

/* The next character of a file with text, or EOF. The serial port has no end: there we wait. */
static int take(FILE *f)
{
    return f == COM1 ? port_get(1) : getc(f);
}

static void give_back(int c, FILE *f)
{
    if (f == COM1) {
        port_unget();
    } else {
        ungetc(c, f);
    }
}

static int peek(FILE *f)
{
    int c = getc(f);
    if (c != EOF) {
        ungetc(c, f);
    }
    return c;
}

union cell *do_eof(union cell *sp)
{
    if (any_file(sp->whole) == COM1) {
        sp->whole = port_waiting() ? -1 : 1;
        return sp;
    }
    if (modes[sp->whole] == 'R' || modes[sp->whole] == 'B') {
        sp->whole = ended[sp->whole] ? 1 : -1;
        return sp;
    }
    sp->whole = peek(file_number(sp->whole, 0)) == EOF ? 1 : -1;
    return sp;
}

/* INPUT #n: values are separated by commas and line ends, and numbers by spaces, too. */
union cell *do_file_input(union cell *sp)
{
    int count = sp->whole;
    int types = sp[-1].whole;
    union cell *place = sp - 1 - count;
    FILE *f = file_number(place[-1].whole, 0);
    for (int i = 0; i < count; i++) {
        int type = __trit(types, 0);
        char text[243];
        int length = 0;
        int quoted;
        int c;
        union cell value;
        struct text *so_far = NULL;    /* of a text that is longer than our buffer */
        types >>= 1;
        do {
            c = take(f);
        } while (c == ' ' || c == '\r' || c == '\n' && type != TEXT);
        if (c == EOF) {
            fail("The file has come to its end. EOF tells that before");
        }
        quoted = c == '"';
        if (quoted) {
            c = take(f);
        }
        while (c != EOF && c != '\n' && (quoted ? c != '"' : c != ',' && !(c == ' ' && type != TEXT))) {
            if (length == sizeof(text) - 1 && type == TEXT) {
                so_far = text_join(so_far, text_from(text, length));
                length = 0;
            }
            if (length < sizeof(text) - 1 && c != '\r') {
                text[length++] = c;
            }
            c = take(f);
        }
        text[length] = 0;
        while (c == '"' || c == ' ') { /* what follows the value on its line */
            c = take(f);
        }
        if (c != ',' && c != '\n' && c != '\r' && c != EOF) {
            give_back(c, f);
        }
        if (type == TEXT) {
            value.text = text_join(so_far, text_from(text, length));
        } else if (length == 0 || read_number(text, &value, type) != length) {
            failf("The file has \"%.40s\" here, but I need a number", text);
        }
        store(place[i].place, type, &value);
    }
    return place - 2;
}

/* A line from the serial port */
static struct text *port_line(void)
{
    char part[243];
    struct text *line = NULL;
    int c;
    do {
        int length = 0;
        while ((c = port_get(1)) != '\n' && length < sizeof(part) - 1) {
            part[length++] = c;
        }
        if (c != '\n') {
            part[length++] = c;
        }
        line = text_join(line, text_from(part, length));
    } while (c != '\n');
    return line;
}

/* INPUT$: how many, and the number of a file or -1 for the keyboard */
union cell *do_input_text(union cell *sp)
{
    int number = sp->whole;
    int count = sp[-1].whole;
    int keys = number == -1 && isatty(0);
    FILE *f = number == -1 ? stdin : file_number(number, 0);
    struct text *t;
    if (count < 0) {
        fail("A number of characters cannot be negative");
    }
    t = count ? text_make(count) : NULL;
    if (keys) {
        need_screen();
    }
    for (int i = 0; i < count; i++) {
        int c;
        if (keys) {
            while ((c = KEY_CHAR(read_key(1))) == 0) {
            }
        } else {
            c = f == COM1 ? port_get(0) : getc(f);
        }
        if (c == EOF) {
            fail(number == -1 ? "There is no more input" : "The file has come to its end. EOF tells that before");
        }
        t->at[i] = c;
    }
    (--sp)->text = t;
    return sp;
}

union cell *do_file_line(union cell *sp)
{
    FILE *f = file_number(sp[-1].whole, 0);
    char part[243];
    union cell value;
    int length;
    value.text = NULL;
    if (f == COM1) {
        value.text = port_line();
        store(sp->place, TEXT, &value);
        return sp - 2;
    }
    if (peek(f) == EOF) {
        fail("The file has come to its end. EOF tells that before");
    }
    do {                               /* a line may be longer than our buffer */
        if (fgets(part, sizeof(part), f) == NULL) {
            break;
        }
        length = strcspn(part, "\n");
        value.text = text_join(value.text, text_from(part, length - (length && part[length - 1] == '\r')));
    } while (part[length] != '\n');
    store(sp->place, TEXT, &value);
    return sp - 2;
}

union cell *do_kill(union cell *sp)
{
    int result = dos_delete(text_at(sp->text));
    if (result < 0) {
        failf("I cannot delete %.80s: %s", text_at(sp->text), strerror(result));
    }
    text_drop(sp->text);
    return sp - 1;
}

/* --- files with records --- */

static FILE *direct;                   /* the file of the running GET or PUT */
static int direct_number;
static int was_put;
static int direct_left;                /* room in the record, or -1 in a BINARY file */

static int size_of_file(FILE *f)
{
    int at = ftell(f);
    int size;
    fseek(f, 0, SEEK_END);
    size = ftell(f);
    fseek(f, at, SEEK_SET);
    return size;
}

union cell *do_lof(union cell *sp)
{
    FILE *f = any_file(sp->whole);
    sp->whole = f == COM1 ? port_room() : size_of_file(f);
    return sp;
}

/* The last record, or the last place that was read or written. For COM1: how many characters have come */
union cell *do_loc(union cell *sp)
{
    int number = sp->whole;
    FILE *f = any_file(number);
    if (f == COM1) {
        sp->whole = port_waiting();
        return sp;
    }
    sp->whole = modes[number] == 'R' || modes[number] == 'B' ? record_at[number] : ftell(f);
    return sp;
}

static void no_places(FILE *f)
{
    if (f == COM1) {
        fail("COM1 has no places to go to");
    }
}

union cell *do_place(union cell *sp)
{
    no_places(any_file(sp->whole));
    do_loc(sp);
    sp->whole++;
    return sp;
}

union cell *do_seek(union cell *sp)
{
    int number = sp[-1].whole;
    FILE *f = any_file(number);
    no_places(f);
    if (sp->whole < 1) {
        fail("Records and places in a file are counted from 1");
    }
    if (modes[number] == 'R' || modes[number] == 'B') {
        record_at[number] = sp->whole - 1;
    } else if (fseek(f, sp->whole - 1, SEEK_SET) != 0) {
        failf("I cannot go to this place of the file: %s", strerror(errno));
    }
    return sp - 2;
}

static void cannot_write(void)
{
    fail(errno == E_DISKFULL ? "The disk is full" : "I cannot write into this file");
}

static void zeros(int count)
{
    while (count-- > 0) {
        if (putc(0, direct) == EOF) {
            cannot_write();
        }
    }
}

union cell *do_record(union cell *sp)
{
    int number = sp[-2].whole;
    int at = sp[-1].whole;
    int size;
    direct = any_file(number);
    if (direct == COM1) {
        fail("GET and PUT do not work with COM1. PRINT # and INPUT$ do");
    }
    direct_number = number;
    if (modes[number] != 'R' && modes[number] != 'B') {
        failf("GET and PUT need a file that is open for RANDOM or BINARY, and #%d is not", number);
    }
    if (at != NO_RECORD) {
        if (at < 1) {
            fail("Records and places in a file are counted from 1");
        }
        record_at[number] = at - 1;
    }
    if (record_at[number] > 193000000 / lengths[number]) {
        fail("This place is too far behind the end of the file");
    }
    at = record_at[number] * lengths[number];
    direct_left = modes[number] == 'R' ? lengths[number] : -1;
    size = size_of_file(direct);
    ended[number] = at >= size;
    if (at > size && sp->whole) {      /* the records between the end and this one are empty */
        fseek(direct, 0, SEEK_END);
        zeros(at - size);
    } else {
        fseek(direct, at, SEEK_SET);
    }
    was_put = sp->whole;
    return sp - 3;
}

/* Trytes that a value takes in the file */
static int value_room(int type, int fixed, int length)
{
    int size = type == REAL ? 4 : type == TEXT ? length : fixed == IS_TRIT ? 1 : 2;
    if (direct_left >= 0) {
        if (type == TEXT && fixed == 0) {
            fail("A text in a RANDOM file needs a fixed length: DIM ... AS STRING * 20");
        }
        if (size > direct_left) {
            fail("The record is longer than LEN in the OPEN of this file");
        }
        direct_left -= size;
    }
    return size;
}

/* value, type, fixed */
union cell *do_record_put(union cell *sp)
{
    int type = sp[-1].whole;
    union cell *value = sp - 2;
    int size = value_room(type, sp->whole, type == TEXT ? text_length(value->text) : 0);
    char small[1];
    char *from = type == TEXT ? text_at(value->text) : (char *)value;
    small[0] = value->whole;
    if (type == WHOLE && size == 1) {
        from = small;
    }
    if (size && fwrite(from, 1, size, direct) != size) {
        cannot_write();
    }
    if (type == TEXT) {
        text_drop(value->text);
    }
    if (direct_left < 0) {
        record_at[direct_number] += size;
    }
    return sp - 3;
}

/* address, type, fixed. What lies behind the end of the file is read as zeros. */
union cell *do_record_get(union cell *sp)
{
    int type = sp[-1].whole;
    char *place = sp[-2].place;
    int length = sp->whole > 0 ? sp->whole : type == TEXT ? text_length(*(struct text **)place) : 0;
    int size = value_room(type, sp->whole, length);
    union cell value;
    char *to = (char *)&value;
    int got;
    memset(&value, 0, sizeof(value));
    if (type == TEXT) {
        if (size == 0) {
            return sp - 3;
        }
        value.text = text_make(size);
        to = value.text->at;
        memset(to, 0, size);
    }
    got = fread(to, 1, size, direct);
    if (got < size) {
        ended[direct_number] = 1;
    }
    if (type == TEXT) {
        for (int i = size - 1; i >= 0 && to[i] == 0; i--) {
            to[i] = ' ';
        }
    } else if (size == 1) {
        value.whole = to[0];
    }
    store(place, type, &value);
    if (direct_left < 0) {
        record_at[direct_number] += size;
    }
    return sp - 3;
}

/* A record that was written has its whole length on the disk. */
union cell *do_record_end(union cell *sp)
{
    if (direct_left >= 0) {
        if (was_put) {
            zeros(direct_left);
        }
        record_at[direct_number]++;
    }
    return sp;
}

/* --- for the prompt --- */

void show_files(const char *pattern)
{
    struct find f;
    char text[27];
    int ok = find_first(&f, pattern);
    if (ok < 0) {
        fail(strerror(ok));
    }
    if (ok == 0) {
        outs("There are no such files.\n");
        return;
    }
    for (; ok > 0; ok = find_next(&f)) {
        sprintf(text, "%-16s %-6s ", f.name, f.entry.attr % 3 == 1 ? "<DIR>" : "");
        if (column >= 72) {
            outs("\n");
        }
        outs(text);
    }
    outs("\n");
}

void show_page(const char *path)
{
    char line[243];
    int row = 0;
    if (page) {                        /* Ctrl+C has ended the last one */
        fclose(page);
    }
    page = fopen(path, "r");
    if (page == NULL) {
        failf("I cannot find %s", path);
    }
    while (fgets(line, sizeof(line), page)) {
        outs(line);
        if (++row % 23 == 0) {
            outs("-- a key goes on --");
            read_key(1);
            outs("\r                   \r");
        }
    }
    fclose(page);
    page = NULL;
}
