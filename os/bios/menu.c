/* menu.c - what shall start, and the page of settings. */
#include "rom.h"

#define TOP 13                              /* the picture of the start stays above */

static char *const starts[] = { "TernDOS", "the start menu", "the monitor", "" };

static void headline(char *s)
{
    clear(PLAIN);
    rom_picture();                          /* a program or the monitor may have used the whole screen */
    cursor(-1);
    go(13, TOP);
    text_in(s, TITLE);
}

/* Three columns of eight */
static void item(int i, int chosen, char *s)
{
    int col = 13 + 20 * (i / 8);
    go(col, TOP + 2 + i % 8);
    VARS->attr = chosen ? CHOSEN : PLAIN;
    put(' ');
    text(s);
    while (VARS->col < col + 18) put(' ');
    VARS->attr = PLAIN;
}

static void complain(char *what, char *why)
{
    go(13, ROWS - 2);
    VARS->attr = ALARM;
    put(' ');
    text(what);
    text(": ");
    text(why);
    put(' ');
    VARS->attr = PLAIN;
}

/* --- settings --- */

/* 0 with the program behind it, when the setting means one that is there */
static int program_number(void)
{
    for (int i = 0; i < VARS->count; i++) {
        if (same(VARS->programs[i].name, VARS->settings.name)) return i;
    }
    return -1;
}

static void next_start(int by)
{
    struct settings *s = &VARS->settings;
    int most = START_PROGRAM + VARS->count;
    int now = s->start;
    if (now == START_PROGRAM) now += program_number() < 0 ? by < 0 ? 0 : -1 : program_number();     /* deleted: it stood before the first */
    now = (now + by + most) % most;
    s->start = now < START_PROGRAM ? now : START_PROGRAM;
    s->name[0] = 0;
    if (now >= START_PROGRAM) copy_name(s->name, VARS->programs[now - START_PROGRAM].name, NAME);
}

static void two_digits(int n)
{
    put('0' + n / 10);
    put('0' + n % 10);
}

static void show_setting(int i, int chosen)
{
    static char *const names[] = { "Start with", "Memory test", "Tone when ready", "Date", "Time" };
    struct settings *s = &VARS->settings;
    struct datetime t;
    go(13, TOP + 2 + i);
    text_in(names[i], chosen ? BRIGHT : PLAIN);
    while (VARS->col < 31) put(' ');
    VARS->attr = chosen ? CHOSEN : PLAIN;
    put(' ');
    get_time(&t);
    switch (i) {
    case 0: text(s->start == START_PROGRAM ? s->name : starts[s->start]); break;
    case 1: text(s->memory ? "short" : "all of it"); break;
    case 2: text(s->sound ? "on" : "off"); break;
    case 3:
        number(t.year);
        put('-');
        two_digits(t.month);
        put('-');
        two_digits(t.day);
        break;
    case 4:
        two_digits(t.hour);
        put(':');
        two_digits(t.minute);
        put(':');
        two_digits(t.second);
        break;
    }
    while (VARS->col < 54) put(' ');
    VARS->attr = PLAIN;
}

/* Up to three numbers with anything between them. -> how many */
static int take_numbers(char *s, int *to)
{
    int count = 0;
    while (*s && count < 3) {
        if (*s < '0' || *s > '9') {
            s++;
            continue;
        }
        to[count] = 0;
        while (*s >= '0' && *s <= '9') {
            to[count] = to[count] < 100000 ? 10 * to[count] + *s - '0' : to[count];
            s++;
        }
        count++;
    }
    return count;
}

/* Somebody begins to type a date or a time over the one that stands there. */
static void type_time(int i, int first)
{
    char typed[14];
    int n[3];
    int count;
    struct datetime t;
    go(31, TOP + 2 + i);
    text("                       ");
    go(32, TOP + 2 + i);
    VARS->key_head = (VARS->key_head + KEYQ - 1) % KEYQ;    /* the first digit belongs to the line, too */
    VARS->keys[VARS->key_head] = first;
    VARS->key_count++;
    if (read_line(typed, sizeof(typed)) < 1) return;
    count = take_numbers(typed, n);
    get_time(&t);
    if (i == 3 && count == 3) {
        t.year = n[0];
        t.month = n[1];
        t.day = n[2];
    }
    else if (i == 4 && count >= 2) {
        t.hour = n[0];
        t.minute = n[1];
        t.second = count == 3 ? n[2] : 0;
    }
    else count = 0;
    if (count == 0 || set_time(&t) < 0) complain(typed, i == 3 ? "a date is written 2026-12-31" : "a time is written 23:59");
}

int rom_settings(void)
{
    int chosen = 0;
    struct settings before = VARS->settings;
    int shown = -1;
    headline("Settings");
    go(13, TOP + 8);
    text("Arrows change a line. Type a date or time. F10 saves, Esc does not");
    for (;;) {
        int event = key(0);
        int code = KEY_CODE(event);
        int now = __in(PORT_SECOND);
        if (event || now != shown) {
            shown = now;
            for (int i = 0; i < 5; i++) show_setting(i, i == chosen);
            cursor(-1);
        }
        if (event == 0) continue;
        if (code == KEY_ESC) {
            VARS->settings = before;
            return 0;
        }
        if (code == KEY_F1 + 9) {
            if (write_settings() == 0) return 0;
            complain("The settings", "they have no place on this disk");
        }
        if (code == KEY_DOWN || code == KEY_UP) {
            blank_rows(ROWS - 2, ROWS - 2);
            chosen = (chosen + (code == KEY_DOWN ? 1 : 4)) % 5;
        }
        if (code == KEY_LEFT || code == KEY_RIGHT || code == KEY_SPACE || code == KEY_ENTER) {
            if (chosen == 0) next_start(code == KEY_LEFT ? -1 : 1);
            if (chosen == 1) VARS->settings.memory = !VARS->settings.memory;
            if (chosen == 2) VARS->settings.sound = !VARS->settings.sound;
        }
        if (chosen > 2 && KEY_CHAR(event) >= '0' && KEY_CHAR(event) <= '9') {
            blank_rows(ROWS - 2, ROWS - 2);
            type_time(chosen, event);
        }
        shown = -1;
    }
}

/* --- the start menu --- */

/* What can go wrong with a program, in the order of the vectors -1 to -6 */
static char *cause_text(int cause)
{
    switch (cause) {
    case -1: return "illegal instruction";
    case -2: return "division by zero";
    case -3: return "an instruction that is only for the system";
    case -6: return "memory that the page guard does not allow";
    }
    return "an interrupt that nobody handles";
}

static void wait_for_key(char *s)
{
    text_in(s, TITLE);
    key(1);
}

/* After a program: what has become of it. */
static void tell_end(void)
{
    quiet();
    __out(PORT_VMODE, 0);
    __out(PORT_VSTART, 0);
    VARS->attr = PLAIN;
    if (VARS->col) put('\n');
    put('\n');
    text_in(VARS->running[0] ? VARS->running : "The code", BRIGHT);     /* of the monitor or a boot sector: nobody knows its name */
    if (VARS->cause) {
        text(" was stopped: ");
        text(cause_text(VARS->cause));
        text(VARS->running[0] ? " at offset " : " at address ");
        number(VARS->running[0] ? VARS->epc - PROGRAMS : VARS->epc);
        put('\n');
        VARS->running[0] = 0;
        rom_monitor();
        return;
    }
    text(" has ended with code ");
    number(VARS->epc);
    text(". ");
    poll();                                 /* what it did not want is still in the keyboard */
    VARS->key_count = 0;
    wait_for_key("Press a key for the start menu.");
}

static int choose(void)
{
    int chosen = 0;
    int all = VARS->count + 3;
    headline("Start");
    go(13, ROWS - 1);
    text("Arrows and Enter, or the first letter. F2 settings.");
    for (;;) {
        int event;
        int code;
        int c;
        for (int i = 0; i < all; i++) {
            item(i, i == chosen, i == 0 ? "TernDOS" : i <= VARS->count ? VARS->programs[i - 1].name : i == VARS->count + 1 ? "Monitor" : "Settings");
        }
        cursor(-1);
        event = key(1);
        code = KEY_CODE(event);
        c = KEY_CHAR(event);
        if (code == KEY_F1 + 1) return all - 1;
        if (code == KEY_DOWN) chosen = (chosen + 1) % all;
        else if (code == KEY_UP) chosen = (chosen + all - 1) % all;
        else if (code == KEY_ENTER) return chosen;
        else if (c > ' ') {
            for (int i = 1; i <= all; i++) {        /* the next one that begins with it */
                int k = (chosen + i) % all;
                char first[2];
                char want[2];
                first[0] = k == 0 ? 'T' : k <= VARS->count ? VARS->programs[k - 1].name[0] : k == VARS->count + 1 ? 'M' : 'S';
                want[0] = c;
                first[1] = want[1] = 0;
                if (same(first, want)) {
                    if (k == 0 || k > VARS->count) return k;
                    chosen = k;
                    break;
                }
            }
        }
    }
}

static void start_program(int which)
{
    char *wrong = (char *)load_program(which);      /* comes back only then */
    headline("Start");
    complain(VARS->programs[which].name, wrong);
    go(13, TOP + 2);
    wait_for_key("Press a key for the start menu.");
}

/* Called by the start code when memory and disk are there, and again after each program. Returns when TernDOS shall start. */
static void leave_keys(int all[], int count)
{
    for (int i = 0; i < count; i++) TYPED[1 + i] = all[i];
    TYPED[0] = TYPED_IS + count;
}

int rom_menu(void)
{
    int others[KEYQ];
    int count = 0;
    int asked = VARS->asked;
    VARS->asked = 0;
    if (VARS->back) {
        VARS->back = 0;
        tell_end();
        VARS->running[0] = 0;
        asked = KEY_ESC;
    }
    if (ASKED[0] == ASKS) {                 /* RESTART /M has left this for us */
        asked = ASKED[1];
        ASKED[0] = 0;
    }
    while (poll()) {                        /* pressed while the machine was starting */
        int event = key(0);
        int code = KEY_CODE(event);
        if (code == KEY_F1 + 1 || code == KEY_ESC) asked = code;
        else if (count < KEYQ) others[count++] = event;
    }
    find_programs();
    if (asked == 0) {
        if (VARS->settings.start == START_SYSTEM) {
            leave_keys(others, count);
            return 0;
        }
        if (VARS->settings.start == START_MONITOR) rom_monitor();
        if (VARS->settings.start == START_PROGRAM && program_number() >= 0) start_program(program_number());
    }
    if (asked == KEY_F1 + 1) rom_settings();
    for (;;) {
        int which = choose();
        if (which == 0) {
            blank_rows(TOP - 1, ROWS - 1);
            return 1;
        }
        if (which <= VARS->count) start_program(which - 1);
        else if (which == VARS->count + 1) rom_monitor();
        else rom_settings();
        find_programs();
    }
}

/* --- small things for the start code --- */

int rom_any_key(void)
{
    int code = KEY_CODE(key(1));
    if (code != KEY_F1 + 1 && code != KEY_ESC) return 0;
    VARS->asked = code;
    return 1;
}

int ready_tone(void)
{
    if (!VARS->settings.sound) return 0;
    sound(0, 880, 7);
    wait_ms(60);
    return quiet();
}

int is_short_test(void) { return VARS->settings.memory; }
