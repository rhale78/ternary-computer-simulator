/* diag.c - tests the hardware, all of it or only the quick tests, once or round after round, and counts.

   The tests are a program of their own, DIAG.EXE: it uses ports and has traps of its own, and nothing like that has a
   place inside WIN. Each test is started alone, in a console that nobody sees, and tells how it goes on the first two
   lines there (os/bin/diag/main.c says how). If one of them ends with a crash, that is an error of this test, and the
   next one goes on. */
#include "win.h"

#define DIAG_PATH "C:\\BIN\\DIAG.EXE"
#define MOST_TESTS 60
#define PAGE_LINES 25                  /* DIAG /L 2 gives the second so many tests */
#define DOES_AT 30                     /* the column in which a line of the list says what the test does */
#define COLS 80
#define LOOK 40                        /* milliseconds between two looks at the console */

enum { D_LIST, D_NAME, D_STATE, D_PASSED, D_ERRORS, D_TEXT, D_START, D_STOP, D_SWITCH, D_QUICK, D_AGAIN, CONTROLS };
enum { NOT_YET, RUNNING, PASSED, LEFT_OUT, WRONG };
enum { IDLE, READING, TESTING, DONE };

struct test { char name[30]; char does[50]; char quick; char state; char off; int passed; int wrong; char text[COLS]; };

static struct window *window;
static struct control controls[CONTROLS];
static struct test tests[MOST_TESTS];
static int count;
static int doing;                      /* IDLE ... */
static int current;                    /* the test that runs */
static int percent;
static int round;
static int errors;                     /* of all rounds */
static int started;                    /* dos_millis() */
static int lasted;                     /* seconds, when it has stopped */
static int console;                    /* 0: none */
static int child;
static int painted;                    /* the seconds on show */

static const char *states[] = { "", "running", "ok", "left out", "ERROR" };
static const int tabs[] = { 160, -262, -312, 322 };

int diag_console(void)
{
    return console;
}

/* Switched off, or no part of a quick run. */
static int is_off(const struct test *t)
{
    return t->off || controls[D_QUICK].value && !t->quick;
}

static const char *row(struct window *w, int number, int *picture)
{
    static char text[180];
    struct test *t = &tests[number];
    char state[20];
    if (t->state == RUNNING) {
        snprintf(state, sizeof(state), "%d%%", percent);
    } else {
        strcpy(state, is_off(t) ? "off" : states[t->state]);
    }
    /* Before there is a result, the place for it says what the test does. */
    snprintf(text, sizeof(text), "%s\t%s\t%d\t%d\t%s", t->name, state, t->passed, t->wrong, t->text[0] ? t->text : t->does);
    return text;
}

static void row_changed(int number)
{
    struct control *c = &controls[D_LIST];
    if (number >= c->top) {
        window_part(window, c->x, c->y + 2 + (number - c->top) * 14, c->width, 14);
    }
}

static void head_changed(void)
{
    window_part(window, 0, 0, window->width, 52);
}

/* --- the program in the unseen console ----------------------------------------------------------------------------- */

static int start_program(const char *option, const char *number, const char *more)
{
    char *argv[5];
    argv[0] = "DIAG";
    argv[1] = option;
    argv[2] = number;
    argv[3] = more;
    argv[4] = NULL;
    console = dos_winopen(COLS, 25);
    if (console < 0) {
        int error = console;
        console = 0;
        return error;
    }
    child = spawn_with(DIAG_PATH, argv, SPAWN_ON(console), NULL);
    if (child < 0) {
        dos_winclose(console);
        console = 0;
    }
    return child;
}

/* Closes the console, which ends the program if it still runs. Returns its exit code. */
static int end_program(void)
{
    int code = 0;
    if (console) {
        dos_winclose(console);
        code = dos_wait(child);
        console = 0;
    }
    return code;
}

/* A line of the console as text, without the spaces at its end. */
static void read_line(int page, int line, char *to)
{
    int *cells = (int *)page + line * COLS;
    int length = 0;
    for (int i = 0; i < COLS - 1; i++) {
        to[i] = (char)cells[i];
        if (to[i] != ' ' && to[i]) {
            length = i + 1;
        }
    }
    to[length] = 0;
}

/* --- rounds ------------------------------------------------------------------------------------------------------------ */

static void buttons(void)
{
    int runs = doing == TESTING;
    controls[D_START].off = runs || doing == READING;
    controls[D_STOP].off = !runs;
    controls[D_SWITCH].off = count == 0;
    control_changed(window, &controls[D_START]);
    control_changed(window, &controls[D_STOP]);
    control_changed(window, &controls[D_SWITCH]);
    head_changed();
}

static void stop(int how)
{
    end_program();
    if (doing == TESTING) {
        lasted = (dos_millis() - started) / 1000;
        if (current < count && tests[current].state == RUNNING) {
            tests[current].state = NOT_YET;
            row_changed(current);
        }
    }
    doing = how;
    buttons();
}

/* Scrolls so that this test can be seen, but never past the end of the list. */
static void into_sight(int number)
{
    struct control *c = &controls[D_LIST];
    int lines = (c->height - 4) / 14;
    if (number < c->top || number >= c->top + lines) {
        c->top = number + lines <= count ? number : count > lines ? count - lines : 0;
        control_changed(window, c);
    }
}

/* The list is longer than the window: the first test with an error comes into sight at the end. */
static void show_first_error(void)
{
    struct control *c = &controls[D_LIST];
    int i = 0;
    while (i < count && tests[i].wrong == 0) {
        i++;
    }
    if (i < count) {
        c->value = i;
        into_sight(i);
        control_changed(window, c);
    }
}

/* Starts the test after `current` that is switched on. After the last one a new round begins, or this was all. */
static void next_test(void)
{
    char number[10];
    int error;
    int left = 2 * count;              /* all may have been switched off meanwhile */
    do {
        if (++current >= count) {
            if (round > 0 && !controls[D_AGAIN].value) {
                current = count;
                stop(DONE);
                show_first_error();
                return;
            }
            current = 0;
            round++;
            for (int i = 0; i < count; i++) {
                tests[i].state = NOT_YET;
            }
            control_changed(window, &controls[D_LIST]);
        }
    } while (is_off(&tests[current]) && --left);
    if (left == 0) {
        stop(IDLE);
        return;
    }
    percent = 0;
    sprintf(number, "%d", current);
    error = start_program("/T", number, controls[D_QUICK].value ? "/Q" : NULL);
    if (error < 0) {
        stop(IDLE);
        problem("DIAG", error);
        return;
    }
    tests[current].state = RUNNING;
    into_sight(current);
    row_changed(current);
    head_changed();
}

static void start(void)
{
    int on = 0;
    for (int i = 0; i < count; i++) {
        struct test *t = &tests[i];
        on += !is_off(t);
        t->state = NOT_YET;
        t->passed = 0;
        t->wrong = 0;
        t->text[0] = 0;
    }
    if (on == 0) {
        message(I_NOTICE, "Diagnostics", "All tests are switched off.", "&OK");
        return;
    }
    errors = 0;
    round = 0;
    current = count;
    started = dos_millis();
    doing = TESTING;
    buttons();
    next_test();
}

/* The test has ended: + and a note, ! errors and the first of them, or - and why it was left out. */
static void take_result(const char *line)
{
    struct test *t = &tests[current];
    int code = end_program();
    if (line[0] == '+') {
        t->state = PASSED;
        t->passed++;
        if (t->wrong == 0) {           /* the text of an error stays */
            strlcpy(t->text, line + 1, COLS);
        }
    } else if (line[0] == '-') {
        t->state = LEFT_OUT;
        if (t->wrong == 0) {
            strlcpy(t->text, line + 1, COLS);
        }
    } else {
        t->state = WRONG;
        if (t->wrong++ == 0) {
            const char *said = strchr(line, ' ');
            if (line[0] == '!' && said) {
                strlcpy(t->text, said + 1, COLS);
            } else {
                snprintf(t->text, COLS, "The test ended without a result (%d)", code);
            }
        }
        errors++;
    }
    row_changed(current);
    head_changed();
    next_test();
}

static int ask_names(void)
{
    char part[10];
    int error;
    sprintf(part, "%d", count / PAGE_LINES + 1);
    error = start_program("/L", part, NULL);
    if (error < 0) {
        doing = IDLE;
        problem(DIAG_PATH, error);
    }
    return error;
}

/* The names of the tests come from the program itself, so this list never differs from it. The console has 25 lines: when
   all of them are full, there may be more, and the program is asked again. */
static void take_names(int page)
{
    char line[COLS];
    int before = count;
    for (int i = 0; i < PAGE_LINES && count < MOST_TESTS; i++) {
        struct test *t = &tests[count];
        int end;
        read_line(page, i, line);
        if (strlen(line) < 3) {
            continue;
        }
        t->quick = line[1] == '*';
        if (strlen(line) > DOES_AT) {
            strlcpy(t->does, line + DOES_AT, sizeof(t->does));
            line[DOES_AT] = 0;
        }
        strlcpy(t->name, line + 2, sizeof(t->name));
        for (end = strlen(t->name); end > 0 && t->name[end - 1] == ' '; end--) {
            t->name[end - 1] = 0;
        }
        count++;
    }
    end_program();
    if (count - before == PAGE_LINES && ask_names() >= 0) {
        return;
    }
    controls[D_LIST].count = count;
    controls[D_LIST].value = count ? 0 : -1;
    doing = IDLE;
    buttons();
    window_changed(window);
}

static void look(void)
{
    struct wininfo info;
    char line[COLS];
    if (console == 0 || dos_wininfo(console, &info, 0) < 0) {
        return;
    }
    if (info.front == 0) {
        if (doing == READING) {
            take_names(info.page);
        } else {
            read_line(info.page, 1, line);
            take_result(line);
        }
        return;
    }
    if (doing == TESTING) {
        int now;
        read_line(info.page, 0, line);
        now = line[0] == '=' ? atoi(line + 1) : 0;
        if (now != percent) {
            percent = now;
            row_changed(current);
        }
    }
}

/* --- the window ------------------------------------------------------------------------------------------------------------ */

static void paint_head(struct window *w)
{
    char text[100];
    int seconds = doing == TESTING ? (dos_millis() - started) / 1000 : lasted;
    int done = 0;
    int on = 0;
    int wide;
    for (int i = 0; i < count; i++) {
        on += !is_off(&tests[i]);
        done += !is_off(&tests[i]) && tests[i].state >= PASSED;
    }
    d_picture(12, 9, &win_icons[I_DIAG]);
    if (doing == READING) {
        d_bold(57, 10, "Looking for the tests", C_INK);
        return;
    }
    if (doing == IDLE && round == 0) {
        d_bold(57, 10, "Tests every part of the machine", C_INK);
        d_text(57, 27, "Nothing is lost. Pictures will fill the screen for a moment, and three notes sound.", C_INK);
        return;
    }
    snprintf(text, sizeof(text), doing == TESTING ? "Round %d: %s" : errors ? "Round %d: there were errors" : doing == DONE
             ? "Round %d: everything is in order" : "Round %d: stopped", round, current < count ? tests[current].name : "");
    d_bold(57, 10, text, errors && doing != TESTING ? RED : C_INK);
    snprintf(text, sizeof(text), "%d of %d", done, on);
    d_text(57, 27, text, C_INK);
    wide = on ? 270 * done / on : 0;
    d_box(110, 26, 272, 13, C_INK);
    d_fill(111, 27, 270, 11, C_LIGHT);
    d_fill(111, 27, wide, 11, errors ? RED : C_TITLE);
    snprintf(text, sizeof(text), "%d error%s in %d:%02d:%02d", errors, errors == 1 ? "" : "s", seconds / 3600, seconds / 60 % 60, seconds % 60);
    d_text(396, 27, text, errors ? RED : C_INK);
}

static void switch_test(void)
{
    int number = controls[D_LIST].value;
    if (number >= 0 && number < count && (doing != TESTING || number != current)) {
        tests[number].off = !tests[number].off;
        row_changed(number);
        head_changed();
    }
}

static int diag_run(struct window *w, int what, int a, int b)
{
    switch (what) {
    case W_PAINT:
        if (is_visible(0, 0, w->width, 52)) {
            paint_head(w);
        }
        break;
    case W_TIMER:
        w->timer = dos_millis() + LOOK;
        look();
        if (doing == TESTING && (dos_millis() - started) / 1000 != painted) {
            painted = (dos_millis() - started) / 1000;
            window_part(w, 396, 26, w->width - 396, 14);
        }
        break;
    case W_COMMAND:
        if (a == D_START) {
            start();
        } else if (a == D_STOP) {
            stop(IDLE);
        } else if (a == D_QUICK) {
            control_changed(w, &controls[D_LIST]);
            head_changed();
        } else if (a == D_SWITCH || a == D_LIST && b == TAKEN) {
            switch_test();
        }
        break;
    case W_GONE:
        end_program();
        window = NULL;
        break;
    }
    return 0;
}

static void put(int id, int kind, char *text, int x, int y, int width, int height)
{
    struct control *c = &controls[id];
    memset(c, 0, sizeof(struct control));
    c->kind = kind;
    c->id = id;
    c->text = text;
    c->x = x;
    c->y = y;
    c->width = width;
    c->height = height;
}

void diag_open(void)
{
    if (window) {
        window_raise(window);
        return;
    }
    put(D_LIST, C_LIST, NULL, 12, 65, 594, 354);          /* 25 tests; the others by scrolling */
    put(D_NAME, C_LABEL, "Test", 16, 50, 60, LINE);
    put(D_STATE, C_LABEL, "State", 172, 50, 50, LINE);
    put(D_PASSED, C_LABEL, "Passed", 238, 50, 40, LINE);
    put(D_ERRORS, C_LABEL, "Errors", 293, 50, 40, LINE);
    put(D_TEXT, C_LABEL, "What it does, its result, or the first error", 334, 50, 260, LINE);
    put(D_START, C_BUTTON, "&Start", 12, 422, 84, 22);
    put(D_STOP, C_BUTTON, "S&top", 105, 422, 84, 22);
    put(D_SWITCH, C_BUTTON, "Test &on or off", 198, 422, 105, 22);
    put(D_QUICK, C_CHECK, "&Quick tests only", 340, 427, 120, LINE);
    put(D_AGAIN, C_CHECK, "&Round after round", 480, 427, 126, LINE);
    controls[D_LIST].row = row;
    controls[D_LIST].tabs = tabs;
    controls[D_LIST].value = -1;
    controls[D_AGAIN].value = 1;
    controls[D_START].off = 1;
    controls[D_STOP].off = 1;
    controls[D_SWITCH].off = 1;
    memset(tests, 0, sizeof(tests));
    count = 0;
    round = 0;
    errors = 0;
    lasted = 0;
    doing = READING;
    window = window_open("Diagnostics", I_DIAG, 0, 618, 448, diag_run, NULL);
    if (window) {
        window_controls(window, controls, CONTROLS);
        window->timer = dos_millis() + LOOK;
        ask_names();
    }
}
