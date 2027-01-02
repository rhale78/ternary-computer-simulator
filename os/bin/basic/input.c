/* input.c - the keyboard: Ctrl+C, INKEY$, INPUT, SLEEP. And READ, which takes its values from DATA lines. */
#include "basic.h"
#include <conio.h>

#define PORT_MILLIS 72
#define LINE_SIZE   243
#define HISTORY     9
#define KEYS        81

int at_prompt;                         /* 0 when only one file runs */

static int keys[KEYS];                 /* typed while the program was busy */
static int key_first;
static int key_count;
static int stop_wanted;                /* hear() has met a Ctrl+C */

/* --- keys --- */

void keys_forget(void)
{
    key_count = 0;
    stop_wanted = 0;
}

static int ctrl_held(void)
{
    return __trit(__in(PORT_MODS), 1) > 0;
}

/* The next key from the kernel, or 0. Ctrl+C comes as a key, because main() asked for that. */
static int fetch(void)
{
    int key;
    do {
        key = dos_readkey(KEY_NOWAIT);
    } while (key > 0 && event_key(key));                   /* ON KEY gets it, and nobody else */
    if (key > 0 && HAS_CTRL(key) && !HAS_ALT(key) && KEY_CODE(key) == 'C') {
        key_count = 0;
        stop_wanted = 1;
        return 0;
    }
    return key;
}

/* Ends the program after a Ctrl+C. Only where CONT can go on afterwards. */
static void obey(void)
{
    if (stop_wanted) {
        stop_wanted = 0;
        leave(STOPPED);
    }
}

/* Looks for Ctrl+C among the keys that were typed. The others wait in our list for INPUT and the prompt. A key that was
   fetched cannot be given back, and after BASIC FILE the shell wants to have what was typed meanwhile; so in that case
   we fetch only while somebody holds Ctrl. When our list is full, holding Ctrl gives up what is in it. */
void hear(void)
{
    int key;
    int ctrl = ctrl_held();
    if (!at_prompt && !ctrl && !event_keys()) {
        return;
    }
    if (key_count == KEYS && ctrl) {
        key_count = 0;
    }
    while ((key_count < KEYS || event_keys()) && (key = fetch()) > 0) {
        if (key_count < KEYS) {        /* ON KEY goes on hearing its keys when nobody reads the others */
            keys[(key_first + key_count++) % KEYS] = key;
        }
    }
}

static void collect(void)
{
    hear();
    obey();
}

/* Called after a number of jumps. Looking at the clock costs almost nothing, a system call does. */
void poll(void)
{
    static int last;
    int time = __in(PORT_MILLIS);
    if (time - last < 50 && time >= last && !ctrl_held() && !stop_wanted) {
        return;
    }
    last = time;
    out_flush();
    collect();
}

int read_key(int wait)
{
    int key;
    out_flush();
    collect();
    while (key_count == 0) {
        if (!at_prompt && (key = fetch()) > 0) {
            return key;
        }
        obey();
        if (!wait) {
            return 0;
        }
        pause_ms(20);
    }
    key = keys[key_first];
    key_first = (key_first + 1) % KEYS;
    key_count--;
    return key;
}

void pause_ms(int milliseconds)
{
    int end = dos_millis() + milliseconds;
    int left;
    out_flush();
    while (collect(), (left = end - dos_millis()) > 0) {
        dos_sleep(left > 20 ? 20 : left);
    }
}

static int milliseconds(const struct real *seconds)
{
    struct real time;
    real_from(&time, 1000);
    real_mul(&time, seconds);
    return real_whole(&time);
}

union cell *do_milliseconds(union cell *sp)
{
    sp->whole = milliseconds(&sp->real);
    return sp;
}

/* The value stays on the stack until the end: after Ctrl+C, CONT begins this statement again. An event ends it. */
union cell *do_sleep(union cell *sp)
{
    int time = milliseconds(&sp->real);
    if (events_on) {
        int end = dos_millis() + time;
        while (!event_waits() && (time = end - dos_millis()) > 0) {
            pause_ms(time > 9 ? 9 : time);
        }
    } else {
        pause_ms(time);
    }
    return sp - 1;
}

union cell *do_wait_key(union cell *sp)
{
    need_screen();
    if (events_on) {
        while (!event_waits() && read_key(0) == 0) {
            pause_ms(9);
        }
    } else {
        read_key(1);
    }
    return sp;
}

/* In pieces, so that Ctrl+C is heard. A note with an envelope is one piece. */
void beep(int hertz, int time, int side, int steps)
{
    if (hertz && steps) {
        dos_note(hertz, time, side, steps);
        collect();
        return;
    }
    while (time > 0) {
        int part = time > 200 ? 200 : time;
        if (hertz) {
            dos_note(hertz, part, side, 0);
        } else {
            dos_sleep(part);
        }
        time -= part;
        collect();
    }
}

union cell *do_beep(union cell *sp)
{
    out_flush();
    if (music_behind()) {
        tone(800, 200, 0, 0, 0);
    } else {
        dos_beep(800, 200);
    }
    return sp;
}

union cell *do_sound(union cell *sp)
{
    int hertz = sp[-3].whole;
    int time = sp[-2].whole;
    int side = sp[-1].whole;
    int steps = sp->whole;
    if (hertz < 0 || time < 0) {
        fail("SOUND needs a frequency in hertz and a time in milliseconds");
    }
    if (side < -1 || side > 1 || steps < -21523360 || steps > 21523360) {
        fail("The side goes from -1 to 1, and an envelope has 16 trits");
    }
    out_flush();
    if (music_behind() && time == 0) { /* as in QBasic: be quiet */
        music_quiet();
    }
    tone(hertz, time, 0, side, steps);
    return sp - 4;
}

/* --- editing a line --- */

static char history[HISTORY][LINE_SIZE];
static int history_count;
static int start_col;
static int start_row;

/* Shows the line again and puts the cursor at its place. `blank` cells behind it are erased. */
static void redraw(const char *line, int length, int blank, int at)
{
    struct coninfo info;
    int total = start_col + length + blank;
    dos_gotoxy(start_col, start_row);
    dos_write(1, line, length);
    while (blank-- > 0) {
        dos_write(1, " ", 1);
    }
    dos_consize(&info);                /* the screen may have moved up */
    start_row = info.row - (total - info.col) / info.cols;
    dos_gotoxy((start_col + at) % info.cols, start_row + (start_col + at) / info.cols);
}

/* In a picture there is no cursor to move: only writing and Backspace. */
static int picture_line(char *line, int size)
{
    int length = 0;
    for (;;) {
        int key;
        out("_", 1);
        key = read_key(1);
        out("\b", 1);
        if (KEY_CODE(key) == KEY_ENTER) {
            break;
        }
        if (KEY_CODE(key) == KEY_BACKSPACE) {
            if (length) {
                out("\b", 1);
                length--;
            }
        } else if (KEY_CHAR(key) >= ' ' && length < size - 1) {
            line[length] = KEY_CHAR(key);
            out(line + length++, 1);
        }
    }
    line[length] = 0;
    out("\n", 1);
    return 1;
}

int read_line(char *line, int size, int with_history)
{
    struct coninfo info;
    int length = 0;
    int at = 0;
    int back = 0;
    need_screen();
    out_flush();
    if (!isatty(0)) {
        if (fgets(line, size, stdin) == NULL) {
            return 0;
        }
        line[strcspn(line, "\r\n")] = 0;
        return 1;
    }
    if (graphics) {
        return picture_line(line, size);
    }
    dos_consize(&info);
    start_col = info.col;
    start_row = info.row;
    for (;;) {
        int key = read_key(1);
        int code = KEY_CODE(key);
        int c = KEY_CHAR(key);
        int old = length;
        if (HAS_CTRL(key) && !HAS_ALT(key)) {
            if (code == 'Z' && length == 0) {
                return 0;
            }
            continue;
        }
        if (code == KEY_ENTER) {
            break;
        } else if (code == KEY_BACKSPACE) {
            if (at) {
                memmove(line + at - 1, line + at, length - at);
                at--;
                length--;
            }
        } else if (code == KEY_DEL) {
            if (at < length) {
                memmove(line + at, line + at + 1, length - at - 1);
                length--;
            }
        } else if (code == KEY_LEFT) {
            at -= at > 0;
        } else if (code == KEY_RIGHT) {
            at += at < length;
        } else if (code == KEY_HOME) {
            at = 0;
        } else if (code == KEY_END) {
            at = length;
        } else if (code == KEY_ESC) {
            at = length = 0;
        } else if ((code == KEY_UP || code == KEY_DOWN) && with_history) {
            back += code == KEY_UP ? back < history_count : -(back > 0);
            strcpy(line, back ? history[back - 1] : "");
            at = length = strlen(line);
        } else if (c >= ' ' && length < size - 1) {
            memmove(line + at + 1, line + at, length - at);
            line[at++] = c;
            length++;
        } else {
            continue;
        }
        redraw(line, length, old > length ? old - length : 0, at);
    }
    redraw(line, length, 0, length);
    line[length] = 0;
    column = 1;
    out("\n", 1);
    out_flush();
    if (with_history && length && (history_count == 0 || strcmp(history[0], line) != 0)) {
        memmove(history[1], history[0], (HISTORY - 1) * LINE_SIZE);
        strcpy(history[0], line);
        history_count += history_count < HISTORY;
    }
    return 1;
}

/* --- INPUT --- The stack holds: question, addresses, types, count. */

/* Cuts one value out of the line. Returns NULL when it is not of the right type or too large. */
static char *take_value(char *p, union cell *value, int type, int is_last)
{
    char *start;
    while (*p == ' ') {
        p++;
    }
    if (type != TEXT) {
        int used = try_number(p, value, type);
        p += used;
        while (*p == ' ') {
            p++;
        }
        return used && (*p == 0 || *p == ',') ? p : NULL;
    }
    if (*p == '"') {
        start = ++p;
        p += strcspn(p, "\"");
        value->text = text_from(start, p - start);
        p += *p == '"';
        while (*p == ' ') {
            p++;
        }
        return p;
    }
    start = p;
    p = is_last ? p + strlen(p) : p + strcspn(p, ",");         /* the last text may contain commas */
    value->text = text_from(start, p - start);
    return p;
}

union cell *do_input(union cell *sp)
{
    int count = sp->whole;
    union cell *place = sp - 1 - count;
    char line[LINE_SIZE];
    int done = 0;
    while (!done) {
        char *p = line;
        int types = sp[-1].whole;
        union cell value;
        out(text_at(place[-1].text), text_length(place[-1].text));
        if (!read_line(line, LINE_SIZE, 0)) {
            fail("There is no more input");
        }
        for (done = 0; done < count; done++) {
            int type = __trit(types, 0);
            types >>= 1;
            p = take_value(p, &value, type, done == count - 1);
            if (p == NULL || *p == 0 && done < count - 1) {
                break;
            }
            store(place[done].place, type, &value);
            if (done < count - 1) {
                p += *p == ',';
            }
        }
        if (done < count || *p) {
            if (done == count && count == 1) {
                outs("Please type only one value.\n");
            } else if (count == 1) {
                outs("Please type a number.\n");
            } else {
                char text[14];
                whole_text(count, text);
                outs("Please type ");
                outs(text);
                outs(" values with commas between them, numbers where I need numbers.\n");
            }
            done = 0;
        }
    }
    text_drop(place[-1].text);
    return place - 2;
}

union cell *do_line_input(union cell *sp)
{
    char line[LINE_SIZE];
    union cell value;
    out(text_at(sp[-1].text), text_length(sp[-1].text));
    if (!read_line(line, LINE_SIZE, 0)) {
        fail("There is no more input");
    }
    value.text = text_from(line, strlen(line));
    store(sp->place, TEXT, &value);
    text_drop(sp[-1].text);
    return sp - 2;
}

/* --- READ and DATA --- */

struct item {
    char *text;
    int quoted;
};
static struct item *items;
static int items_room;
static int next_item;
int data_count;

void data_clear(void)
{
    while (data_count) {
        free(items[--data_count].text);
    }
    next_item = 0;
}

void data_add(const char *text, int length, int quoted)
{
    char *copy = malloc(length + 1);
    if (data_count == items_room) {
        struct item *more = realloc(items, (items_room + 243) * sizeof(struct item));
        if (more) {
            items = more;
            items_room += 243;
        }
    }
    if (copy == NULL || data_count == items_room) {
        fail("There is not enough memory for the DATA");
    }
    memcpy(copy, text, length);
    copy[length] = 0;
    items[data_count].text = copy;
    items[data_count].quoted = quoted;
    data_count++;
}

union cell *do_read(union cell *sp)
{
    int count = sp->whole;
    int types = sp[-1].whole;
    union cell *place = sp - 1 - count;
    for (int i = 0; i < count; i++) {
        int type = __trit(types, 0);
        struct item *item = &items[next_item];
        union cell value;
        types >>= 1;
        if (next_item >= data_count) {
            fail("There are no more DATA to read");
        }
        if (type == TEXT) {
            value.text = text_from(item->text, strlen(item->text));
        } else if (item->quoted || read_number(item->text, &value, type) != strlen(item->text) || !*item->text) {
            failf("The next DATA item is \"%.40s\", but I need a number", item->text);
        }
        next_item++;
        store(place[i].place, type, &value);
    }
    return place - 2;
}

union cell *do_restore(union cell *sp)
{
    next_item = sp->whole;
    return sp - 1;
}
