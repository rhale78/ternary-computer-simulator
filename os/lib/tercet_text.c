/* tercet_text.c - texts of Tercet, and the buffer in which text with values in it is put together. */
#include <tercet.h>
#include <string.h>
#include <stdlib.h>
#include <dos.h>

#define LONG 19683                         /* a buffer above this grows in smaller steps and is given back */

static char *buffer;                       /* a block of the collector */
static int length;                         /* so much is in it */
static int room;
static int known;                          /* the collector knows the buffer */
static int at_line;                        /* of the text that is put together, or 0 */

int __t_written(int new_length)
{
    if (new_length >= 0) {
        length = new_length;
    }
    return length;
}

/* Room for so many more characters. */
static void grow(int more)
{
    char *larger;
    if (!known) {
        known = 1;
        t_root((int *)&buffer);
    }
    more += length;                        /* both are T_MOST at most */
    if (more > T_MOST_TEXT) {
        t_failc("a text cannot have so many characters", at_line);
    }
    more = more < LONG ? 2 * more + 80 : more + more / 4 < T_MOST ? more + more / 4 : T_MOST;
    larger = (char *)t_new(more, 0, at_line);
    room = more;
    memcpy(larger, buffer, length);
    buffer = larger;
}

static int new_text(const char *from, int count, int line)
{
    struct t_text *t = (struct t_text *)t_new(count + 3, 0, line);
    t->length = count;
    memcpy(t->at, from, count);
    t->at[count] = 0;
    return (int)t;
}

int t_text(const char *from, int count)
{
    return new_text(from, count, 0);
}

int t_textz(const char *from)
{
    return t_text(from, strlen(from));
}

int t_puts(const char *s, int count)
{
    if (length + count > room) {
        grow(count);
    }
    memcpy(buffer + length, s, count);
    length += count;
    return 0;
}

int t_put(int text)
{
    struct t_text *t = (struct t_text *)text;
    return t_puts(t->at, t->length);
}

int t_putc(int character)
{
    if (length == room) {
        grow(1);
    }
    buffer[length++] = character;
    return 0;
}

int t_put_int(int value)
{
    char digits[12];
    char *p = digits + 12;
    int n = value < 0 ? -value : value;
    do {
        *--p = n % 10 + '0';
        n /= 10;
    } while (n);
    if (value < 0) {
        *--p = '-';
    }
    return t_puts(p, digits + 12 - p);
}

int t_open(int line)
{
    at_line = line;
    return length;
}

int t_close(int mark)
{
    int text = new_text(buffer + mark, length - mark, at_line);
    length = mark;
    if (room > LONG && mark == 0) {
        buffer = NULL;
        room = 0;
    }
    at_line = 0;                           /* what goes on around this one has another line */
    return text;
}

int (*__t_output)(int device, int argument, const char *from, int length);
int (*__t_line)(void);

/* What was put since mark goes to the screen. A watch gets it without the new line. */
static int write_out(int mark, int line)
{
    char *from = buffer + mark;
    int count = length - mark;
    dos_write(1, from, count);
    if (__t_output) {
        (*__t_output)('s', 0, from, count - line);
    }
    length = mark;
    return 0;
}

int t_write(int mark)
{
    return write_out(mark, 0);
}

int t_say(int mark)
{
    t_putc('\n');
    return write_out(mark, 1);
}

/* Without the buffer, so a program that only says texts needs no heap and compiles in a third of the time. */
int t_say_text(int text)
{
    char line[162];
    struct t_text *t = (struct t_text *)text;
    int count = t->length;
    if (__t_output) {
        dos_write(1, t->at, count);
        dos_write(1, "\n", 1);
        return (*__t_output)('s', 0, t->at, count);
    }
    if (count < sizeof(line)) {
        memcpy(line, t->at, count);
        line[count] = '\n';
        return dos_write(1, line, count + 1);
    }
    dos_write(1, t->at, count);
    return dos_write(1, "\n", 1);
}

/* What was put since mark gets blanks up to this width: right 1 in front, as for numbers, 0 behind; 2: zeros, behind the minus */
int t_pad(int mark, int width, int right)
{
    int missing = width - (length - mark);
    if (missing > 0) {
        if (length + missing > room) {
            grow(missing);
        }
        if (right) {
            memmove(buffer + mark + missing, buffer + mark, length - mark);
            memset(buffer + mark, right == 2 ? '0' : ' ', missing);
            if (right == 2 && buffer[mark + missing] == '-') {
                buffer[mark + missing] = '0';
                buffer[mark] = '-';
            }
        } else {
            memset(buffer + length, ' ', missing);
        }
        length += missing;
    }
    return 0;
}

/* At most 243 characters of a line. */
static char part[243];

static int read_part(int unused)
{
    int count = 0;
    while (count < 243 && dos_read(0, part + count, 1) == 1) {
        if (part[count++] == '\n') {
            break;
        }
    }
    return count;
}

/* A line from the keyboard or from a file, without its end. */
int t_ask(int prompt)
{
    int mark = length;
    struct t_text *t = (struct t_text *)prompt;
    int count;
    int ends;
    dos_write(1, t->at, t->length);
    if (__t_line && isatty(0)) {
        return (*__t_line)();
    }
    do {
        count = __t_call ? (*__t_call)(read_part, 0) : read_part(0);
        ends = count > 0 && part[count - 1] == '\n';
        t_puts(part, count - ends);
    } while (count == 243 && !ends);
    if (count <= 0 && length == mark) {
        t_failc("there is nothing more to read", 0);
    }
    return t_close(mark);
}

int t_join(int a, int b, int line)
{
    struct t_text *x = (struct t_text *)a;
    struct t_text *y = (struct t_text *)b;
    int length = x->length + y->length;
    struct t_text *t;
    if (length > T_MOST_TEXT) {
        t_failc("a text cannot have so many characters", line);
    }
    t = (struct t_text *)t_new(length + 3, 0, line);
    t->length = length;
    memcpy(t->at, x->at, x->length);
    memcpy(t->at + x->length, y->at, y->length + 1);
    return (int)t;
}

int t_compare_text(int a, int b, struct t_type *unused)
{
    struct t_text *x = (struct t_text *)a;
    struct t_text *y = (struct t_text *)b;
    int least = x->length < y->length ? x->length : y->length;
    if (a == b) {
        return 0;
    }
    for (int i = 0; i < least; i++) {
        if (x->at[i] != y->at[i]) {
            return x->at[i] <=> y->at[i];
        }
    }
    return x->length <=> y->length;
}

int t_same_text(int a, int b)
{
    struct t_text *x = (struct t_text *)a;
    struct t_text *y = (struct t_text *)b;
    return a == b || x->length == y->length && memcmp(x->at, y->at, x->length) == 0;
}

/* --- parts --- */

int t_letter(int text, int place, int line)
{
    struct t_text *t = (struct t_text *)text;
    int i = place < 0 ? place + t->length : place;
    if (i < 0 || i >= t->length) {
        t_kind = T_PLACE;
        t_failn("place %d is outside of a text with length %d", place, t->length, line);
    }
    return t_text(t->at + i, 1);
}

/* Both ends included. A part that ends before it begins is empty. */
int __t_ends(int *from, int *to, int length, int line)
{
    int first = *from < 0 ? *from + length : *from;
    int last = *to < 0 ? *to + length : *to;
    if (last < first) {
        *from = 0;
        *to = -1;
        return 0;
    }
    if (first < 0 || last >= length) {
        t_kind = T_PLACE;
        t_failn("the part %d..%d is outside", *from, *to, line);
    }
    *from = first;
    *to = last;
    return 0;
}

int t_part(int text, int from, int to, int line)
{
    struct t_text *t = (struct t_text *)text;
    __t_ends(&from, &to, t->length, line);
    return t_text(t->at + from, to - from + 1);
}

int t_find(int text, int what)
{
    struct t_text *t = (struct t_text *)text;
    struct t_text *w = (struct t_text *)what;
    int last = t->length - w->length;
    if (w->length == 0) {
        return 0;
    }
    for (int i = 0; i <= last; i++) {
        if (t->at[i] == w->at[0] && memcmp(t->at + i, w->at, w->length) == 0) {
            return i;
        }
    }
    return -1;
}

int t_starts(int text, int with)
{
    struct t_text *t = (struct t_text *)text;
    struct t_text *w = (struct t_text *)with;
    return t->length >= w->length && memcmp(t->at, w->at, w->length) == 0 ? 1 : -1;
}

int t_ends(int text, int with)
{
    struct t_text *t = (struct t_text *)text;
    struct t_text *w = (struct t_text *)with;
    return t->length >= w->length && memcmp(t->at + t->length - w->length, w->at, w->length) == 0 ? 1 : -1;
}

static int changed(int text, int (*function)(int c))
{
    struct t_text *t = (struct t_text *)t_text(((struct t_text *)text)->at, ((struct t_text *)text)->length);
    for (int i = 0; i < t->length; i++) {
        t->at[i] = (*function)(t->at[i]);
    }
    return (int)t;
}

static int to_upper(int c)
{
    return c >= 'a' && c <= 'z' || c >= '\u{E0}' && c <= '\u{FE}' && c != '\u{F7}' ? c - 32 : c;
}

static int to_lower(int c)
{
    return c >= 'A' && c <= 'Z' || c >= '\u{C0}' && c <= '\u{DE}' && c != '\u{D7}' ? c + 32 : c;
}

int t_upper(int text)
{
    return changed(text, to_upper);
}

int t_lower(int text)
{
    return changed(text, to_lower);
}

int t_trim(int text)
{
    struct t_text *t = (struct t_text *)text;
    int from = 0;
    int to = t->length;
    while (from < to && t->at[from] <= ' ') {
        from++;
    }
    while (to > from && t->at[to - 1] <= ' ') {
        to--;
    }
    return t_text(t->at + from, to - from);
}

int t_like(int text, int pattern)
{
    return strlike(((struct t_text *)text)->at, ((struct t_text *)pattern)->at) ? 1 : -1;
}

int t_repeat(int text, int times, int line)
{
    int mark = t_open(line);
    int count = ((struct t_text *)text)->length;
    if (times > 0 && count > 0) {
        if (times > T_MOST_TEXT / count) {
            t_failc("a text cannot have so many characters", line);
        }
        if (length + times * count > room) {
            grow(times * count);
        }
        while (times--) {
            t_put(text);
        }
    }
    return t_close(mark);
}

int t_replace(int text, int old, int new, int line)
{
    struct t_text *t = (struct t_text *)text;
    struct t_text *w = (struct t_text *)old;
    int mark = t_open(line);
    int i = 0;
    while (i < t->length) {
        if (w->length && i + w->length <= t->length && memcmp(t->at + i, w->at, w->length) == 0) {
            t_put(new);
            i += w->length;
        } else {
            t_putc(t->at[i++]);
        }
    }
    return t_close(mark);
}

int t_split(int text, int by, int line)
{
    struct t_text *t = (struct t_text *)text;
    struct t_text *w = (struct t_text *)by;
    int list = t_list_new(0, 1, line);
    int from = 0;
    for (int i = 0; i <= t->length; i++) {
        if (i == t->length || w->length && i + w->length <= t->length && memcmp(t->at + i, w->at, w->length) == 0) {
            t_add(list, new_text(t->at + from, i - from, line), line);
            from = i + w->length;
            i = i == t->length ? i : from - 1;
        }
    }
    return list;
}

int t_joined(int list, int between, int line)
{
    struct t_list *l = (struct t_list *)list;
    int mark = t_open(line);
    for (int i = 0; i < l->count; i++) {
        if (i) {
            t_put(between);
        }
        t_put(l->at[i]);
    }
    return t_close(mark);
}

int t_code(int text, int line)
{
    struct t_text *t = (struct t_text *)text;
    if (t->length == 0) {
        t_failc("an empty text has no character", line);
    }
    return t->at[0];
}

int t_char(int code, int line)
{
    char c = code;
    if (c != code || code < 1) {
        t_failn("there is no character %d", code, 0, line);
    }
    return t_text(&c, 1);
}

int t_inside(int what, int text)
{
    return t_find(text, what) >= 0;
}

int t_maybe_find(int text, int what)
{
    int place = t_find(text, what);
    return place < 0 ? 0 : t_box(place);
}
