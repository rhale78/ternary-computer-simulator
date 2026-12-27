/* calendar.c - a month at a time, with notes for each day. The file is a text with a line for each note, the date first:
   2026-12-31 Fireworks. It is saved after every change. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>
#include <gui.h>

#define NAME       "Calendar"
#define MOST       1000
#define FIRST_YEAR 1583                /* the first whole year of the calendar we use today */
#define LAST_YEAR  9999
#define DAY_COLS   5                   /* cells for a day */
#define DAY_W      (DAY_COLS * GUI_CELL_WIDTH)
#define DAY_H      (2 * GUI_CELL_HEIGHT)
#define WEEK_W     (3 * GUI_CELL_WIDTH)            /* the number of the week, on the left */
#define HEAD_H     GUI_CELL_HEIGHT                 /* the names of the days */
#define MONTH_COLS (7 * DAY_COLS + 3)
#define MONTH_ROWS 13
#define SIDE       (MONTH_COLS + 3)    /* where the right half begins */
#define SIDE_COLS  34
#define COLS       (SIDE + SIDE_COLS + 1)
#define ROWS       20
#define NEXT_ROWS  5

enum { MONTH = 1, PREVIOUS, NEXT, TODAY, TITLE, DATE, NOTES, LABEL, FIELD, ADD, DELETE, COMING_LABEL, COMING };
enum { M_TODAY = 1, M_GO, M_FIND, M_MONTH_BACK = 5, M_MONTH_ON, M_YEAR_BACK, M_YEAR_ON, M_MONDAY = 10, M_LEAVE = 12, M_HELP = 14 };

static const char menu[] =
    "&Calendar\n &Today\tCtrl+T\n &Go to a date\u{2026}\tCtrl+G\n &Find\u{2026}\tCtrl+F\n -\n"
    " &Month back\tPgUp\n M&onth on\tPgDn\n &Year back\tCtrl+PgUp\n Yea&r on\tCtrl+PgDn\n -\n"
    " &Week begins on Monday or Sunday\n -\n L&eave\n&Help\n &Help\tF1\n";

static const char *months[] = { "January", "February", "March", "April", "May", "June", "July", "August", "September",
                                "October", "November", "December" };
static const char *days[] = { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };

struct note { int day; char *text; };  /* the day as a number, see number_of() */

static struct note notes[MOST];        /* in the order of the days */
static int count;
static int monday;                     /* 1: weeks begin on Monday */
static int today;
static int chosen;                     /* a day */
static int coming_first;               /* the note in the first row of "Coming" */
static int first_note;                 /* of the chosen day */
static int note_count;
static int note_row = -1;
static char path[PATH_MAX] = "C:\\CALENDAR.TXT";
static char typed[GUI_MOST_TEXT + 1];
static char looked_for[40];
static int window;

/* --- dates ------------------------------------------------------------------------------------------------------------------- */

/* Days since 1 March of the year 0. With the leap day at the end of the year no table of months is needed. */
static int number_of(int year, int month, int day)
{
    year -= month <= 2;
    month += month <= 2 ? 9 : -3;
    return 365 * year + year / 4 - year / 100 + year / 400 + (153 * month + 2) / 5 + day - 1;
}

static void date_of(int number, int *year, int *month, int *day)
{
    int y = (number * 4 + 3) / 1461;   /* close; the days that every hundredth year lacks come next */
    int rest;
    int m;
    while (365 * (y + 1) + (y + 1) / 4 - (y + 1) / 100 + (y + 1) / 400 <= number) {
        y++;
    }
    while (365 * y + y / 4 - y / 100 + y / 400 > number) {
        y--;
    }
    rest = number - (365 * y + y / 4 - y / 100 + y / 400);
    m = (5 * rest + 2) / 153;
    *day = rest - (153 * m + 2) / 5 + 1;
    *month = m < 10 ? m + 3 : m - 9;
    *year = y + (m >= 10);
}

static int weekday_of(int number)      /* 0 is Sunday; 1 March of the year 0 was a Wednesday */
{
    return (number + 3) % 7;
}

/* The number of the week as in ISO 8601: week 1 is the one with the first Thursday of the year. */
static int week_of(int number)
{
    int thursday = number - (weekday_of(number) + 6) % 7 + 3;
    int year;
    int month;
    int day;
    date_of(thursday, &year, &month, &day);
    return (thursday - number_of(year, 1, 1)) / 7 + 1;
}

/* "2026-12-31", also 31.12.2026 and 12/31/2026. Returns the number of the day, or -1. */
static int read_date(const char *text, const char **behind)
{
    int parts[3] = { 0, 0, 0 };
    char sign = 0;
    int year;
    int month;
    int day;
    int y;
    int m;
    int d;
    int number;
    for (int i = 0; i < 3; i++) {
        int length = 0;
        while (isdigit(*text) && length++ < 4) {
            parts[i] = 10 * parts[i] + *text++ - '0';
        }
        if (length == 0) {
            return -1;
        }
        if (i < 2) {
            if (!strchr("-./", *text) || *text == 0 || i == 1 && *text != sign) {
                return -1;
            }
            sign = *text++;
        }
    }
    year = sign == '-' ? parts[0] : parts[2];
    month = sign == '/' ? parts[0] : parts[1];
    day = sign == '-' ? parts[2] : sign == '/' ? parts[1] : parts[0];
    if (year < FIRST_YEAR || year > LAST_YEAR || month < 1 || month > 12 || day < 1 || day > 31) {
        return -1;
    }
    number = number_of(year, month, day);
    date_of(number, &y, &m, &d);       /* 31 April would be 1 May */
    if (behind) {
        *behind = text;
    }
    return m == month ? number : -1;
}

/* --- drawing -------------------------------------------------------------------------------------------------------------------- */

static int first_shown(void)           /* the day in the upper left corner */
{
    int year;
    int month;
    int day;
    int first;
    date_of(chosen, &year, &month, &day);
    first = number_of(year, month, 1);
    return first - (weekday_of(first) + 7 - monday) % 7;
}

static int first_of_day(int day)       /* the first note of this day or a later one */
{
    int low = 0;
    int high = count;
    while (low < high) {
        int middle = (low + high) / 2;
        if (notes[middle].day < day) {
            low = middle + 1;
        } else {
            high = middle;
        }
    }
    return low;
}

static void draw_month(void)
{
    int first = first_shown();
    int year;
    int month;
    int day;
    int this_month;
    char say[30];
    int note = first_of_day(first);
    date_of(chosen, &year, &this_month, &day);
    sprintf(say, "%s %d", months[this_month - 1], year);
    gui_text(window, TITLE, say);
    gui_clear(window, MONTH, WHITE);
    gui_fill(window, MONTH, 0, 0, WEEK_W + 7 * DAY_W, HEAD_H, DARKBLUE);
    for (int i = 0; i < 7; i++) {
        sprintf(say, "%.2s", days[(i + monday) % 7]);
        gui_draw(window, MONTH, WEEK_W + i * DAY_W + 12, 2, say, WHITE);
    }
    for (int i = 0; i < 42; i++) {
        int number = first + i;
        int x = WEEK_W + i % 7 * DAY_W;
        int y = HEAD_H + i / 7 * DAY_H;
        int color;
        int free_day = weekday_of(number) == 0;
        date_of(number, &year, &month, &day);
        if (i % 7 == 0) {
            sprintf(say, "%2d", week_of(number + (monday ? 0 : 1)));
            gui_draw(window, MONTH, x - WEEK_W, y + 2, say, GREY);
        }
        color = month != this_month ? GREY : free_day ? RED : BLACK;
        if (number == chosen) {
            gui_fill(window, MONTH, x, y, DAY_W, DAY_H, LIGHTBLUE);
            color = BLACK;
        }
        sprintf(say, number == today ? "[%2d]" : " %2d ", day);
        gui_draw(window, MONTH, x + 3, y + 2, say, color);
        while (note < count && notes[note].day < number) {
            note++;
        }
        if (note < count && notes[note].day == number) {       /* a bar below days with notes */
            gui_fill(window, MONTH, x + GUI_CELL_WIDTH, y + GUI_CELL_HEIGHT + 3, DAY_W - 2 * GUI_CELL_WIDTH, 7, GREEN);
        }
    }
}

static void put_line(char **to, const char *text, int most)
{
    strlcpy(*to, text, most);
    *to += strlen(*to);
    *(*to)++ = '\n';
}

static void show_day(void)
{
    int year;
    int month;
    int day;
    int left = chosen - today;
    int length = 1;
    char say[60];
    char *lines;
    char *to;
    first_note = first_of_day(chosen);
    note_count = 0;
    while (first_note + note_count < count && notes[first_note + note_count].day == chosen) {
        length += strlen(notes[first_note + note_count].text) + 1;
        note_count++;
    }
    if (note_row >= note_count) {
        note_row = note_count - 1;
    }
    date_of(chosen, &year, &month, &day);
    sprintf(say, "%s, %d %s %d", days[weekday_of(chosen)], day, months[month - 1], year);
    gui_text(window, DATE, say);
    if ((lines = malloc(length)) != NULL) {
        to = lines;
        for (int i = 0; i < note_count; i++) {
            put_line(&to, notes[first_note + i].text, GUI_MOST_TEXT + 1);
        }
        *to = 0;
        gui_items(window, NOTES, lines);
        gui_value(window, NOTES, note_row);
        free(lines);
    }
    gui_enable(window, DELETE, note_row >= 0);
    strcpy(say, left == 0 ? "Today" : left == 1 ? "Tomorrow" : left == -1 ? "Yesterday" : "");
    if (say[0] == 0) {
        sprintf(say, left > 0 ? "In %d days" : "%d days ago", abs(left));
    }
    strcat(say, ". Later notes:");
    gui_text(window, COMING_LABEL, say);
    coming_first = first_note + note_count;
    lines = malloc(20 * (GUI_MOST_TEXT + 20));
    if (lines) {
        to = lines;
        for (int i = coming_first; i < count && i < coming_first + 20; i++) {
            date_of(notes[i].day, &year, &month, &day);
            to += sprintf(to, "%d %.3s\t", day, months[month - 1]);
            put_line(&to, notes[i].text, GUI_MOST_TEXT + 1);
        }
        *to = 0;
        gui_items(window, COMING, lines);
        free(lines);
    }
}

static void show(void)
{
    draw_month();
    show_day();
}

static void go(int number)
{
    if (number >= number_of(FIRST_YEAR, 1, 1) && number <= number_of(LAST_YEAR, 12, 31)) {
        note_row = -1;
        chosen = number;
        show();
    }
}

static void go_month(int step)
{
    int year;
    int month;
    int day;
    int last;
    date_of(chosen, &year, &month, &day);
    month += step;
    while (month < 1) {
        month += 12;
        year--;
    }
    while (month > 12) {
        month -= 12;
        year++;
    }
    last = (month == 12 ? number_of(year + 1, 1, 1) : number_of(year, month + 1, 1)) - number_of(year, month, 1);
    go(number_of(year, month, day > last ? last : day));
}

/* --- notes ------------------------------------------------------------------------------------------------------------------------ */

static int insert(int day, const char *text)
{
    int at = first_of_day(day + 1);
    char *copy;
    while (*text == ' ') {
        text++;
    }
    copy = *text && count < MOST ? strdup(text) : NULL;
    if (copy == NULL) {
        return 0;
    }
    memmove(&notes[at + 1], &notes[at], (count - at) * sizeof(struct note));
    notes[at].day = day;
    notes[at].text = copy;
    count++;
    return 1;
}

static void save(void)
{
    int length = 20;
    char *text;
    char *to;
    for (int i = 0; i < count; i++) {
        length += strlen(notes[i].text) + 12;
    }
    text = malloc(length);
    if (text == NULL) {
        gui_message(NAME, "There is not enough memory to save.", "&OK");
        return;
    }
    to = text;
    to += sprintf(to, "week %s\n", monday ? "Monday" : "Sunday");
    for (int i = 0; i < count; i++) {
        int year;
        int month;
        int day;
        date_of(notes[i].day, &year, &month, &day);
        to += sprintf(to, "%04d-%02d-%02d %s\n", year, month, day, notes[i].text);
    }
    gui_save(NAME, path, text, to - text);
    free(text);
}

/* Returns 0 when a line would be lost: then the file must not be saved again. */
static int load(void)
{
    char *text;
    char say[140];
    int number = 0;
    if (!path_exists(path)) {
        return 1;
    }
    text = gui_load(NAME, path, 100000, NULL);
    if (text == NULL) {
        return 0;
    }
    for (char *line = text; *line; ) {
        const char *behind = NULL;
        char *end = strchr(line, '\n');
        int day;
        number++;
        if (end) {
            *end = 0;
        }
        if (*line && line[strlen(line) - 1] == '\r') {
            line[strlen(line) - 1] = 0;
        }
        day = read_date(line, &behind);
        if (strncmp(line, "week ", 5) == 0) {
            monday = line[5] == 'M';
        } else if (*line && (day < 0 || !insert(day, behind))) {
            snprintf(say, sizeof(say), "%s\nLine %d is not a date and a note:\n%.60s", path, number, line);
            gui_message(NAME, say, "&OK");
            free(text);
            return 0;
        }
        line = end ? end + 1 : line + strlen(line);
    }
    free(text);
    return 1;
}

static void add(void)
{
    if (typed[0] == 0) {
        return;
    }
    if (insert(chosen, typed)) {
        note_row = first_of_day(chosen + 1) - first_of_day(chosen) - 1;
        save();
        show();
    } else {
        gui_message(NAME, "There is no room for more notes.", "&OK");
    }
    typed[0] = 0;
    gui_text(window, FIELD, "");
}

static void delete(void)
{
    if (note_row >= 0 && note_row < note_count) {
        int at = first_note + note_row;
        free(notes[at].text);
        count--;
        memmove(&notes[at], &notes[at + 1], (count - at) * sizeof(struct note));
        save();
        show();
    }
}

static void find(void)
{
    char say[80];
    if (gui_ask(NAME, "Find in the notes, from this day on:", looked_for, sizeof(looked_for)) != 1) {
        return;
    }
    for (int i = 0; i < count; i++) {
        int at = (first_note + (note_row < 0 ? 0 : note_row + 1) + i) % count;
        for (char *p = notes[at].text; *p; p++) {
            if (strnicmp(p, looked_for, strlen(looked_for)) == 0) {
                go(notes[at].day);
                note_row = at - first_note;
                show_day();
                return;
            }
        }
    }
    snprintf(say, sizeof(say), "No note has '%s'.", looked_for);
    gui_message(NAME, say, "&OK");
}

static void ask_date(void)
{
    char text[20];
    int year;
    int month;
    int day;
    int number;
    date_of(chosen, &year, &month, &day);
    sprintf(text, "%04d-%02d-%02d", year, month, day);
    if (gui_ask(NAME, "The date, as year-month-day:", text, sizeof(text)) == 1) {
        number = read_date(text, NULL);
        if (number < 0) {
            gui_message(NAME, "This is not a date from 1583 to 9999.\nWrite 2026-12-31, 31.12.2026 or 12/31/2026.", "&OK");
        } else {
            go(number);
        }
    }
}

/* --- the window --------------------------------------------------------------------------------------------------------------------- */

static void build(void)
{
    window = gui_window(NAME, COLS, ROWS);
    gui_menu(window, menu);
    gui_control(window, MONTH, GUI_CANVAS, 1, 3, MONTH_COLS, MONTH_ROWS, "");
    gui_control(window, PREVIOUS, GUI_BUTTON, 1, 1, 5, 1, "&<");
    gui_control(window, NEXT, GUI_BUTTON, 7, 1, 5, 1, "&>");
    gui_control(window, TITLE, GUI_LABEL, 14, 1, 16, 1, "");
    gui_control(window, TODAY, GUI_BUTTON, MONTH_COLS - 9, 1, 10, 1, "&Today");
    gui_control(window, DATE, GUI_LABEL, SIDE, 1, SIDE_COLS, 1, "");
    gui_control(window, NOTES, GUI_LIST, SIDE, 3, SIDE_COLS, 5, "");
    gui_control(window, LABEL, GUI_LABEL, SIDE, 9, 9, 1, "&New note");
    gui_control(window, FIELD, GUI_FIELD, SIDE + 10, 9, SIDE_COLS - 10, 1, "");
    gui_control(window, ADD, GUI_BUTTON, SIDE + 10, 11, 11, 1, "&Add");
    gui_control(window, DELETE, GUI_BUTTON, SIDE + 23, 11, 11, 1, "&Delete");
    gui_control(window, COMING_LABEL, GUI_LABEL, SIDE, 13, SIDE_COLS, 1, "");
    gui_control(window, COMING, GUI_LIST, SIDE, 14, SIDE_COLS, NEXT_ROWS, "");
}

static void take_menu(int line)
{
    switch (line) {
    case M_TODAY:  go(today); break;
    case M_GO:     ask_date(); break;
    case M_FIND:   find(); break;
    case M_MONTH_BACK: go_month(-1); break;
    case M_MONTH_ON:   go_month(1); break;
    case M_YEAR_BACK:  go_month(-12); break;
    case M_YEAR_ON:    go_month(12); break;
    case M_MONDAY:
        monday = !monday;
        save();
        show();
        break;
    case M_HELP:   gui_help("CALENDAR"); break;
    }
}

static void take_key(int key, int id)
{
    int code = KEY_CODE(key);
    if (id == MONTH && code >= KEY_LEFT && code <= KEY_DOWN) {
        go(chosen + (code == KEY_LEFT ? -1 : code == KEY_RIGHT ? 1 : code == KEY_UP ? -7 : 7));
    } else if (id == MONTH && code == KEY_HOME) {
        go(today);
    } else if (id == FIELD && code == KEY_ENTER) {
        add();
    } else if (id == NOTES && code == KEY_DEL) {
        delete();
    }
}

static void take_mouse(struct gui_event *e)
{
    int number;
    static int was_down;
    int down = e->text[0] == 1;
    if (e->text[1]) {
        go_month(e->text[1] > 0 ? 1 : -1);
    } else if (down && !was_down && e->a >= WEEK_W && e->b >= HEAD_H && e->b < HEAD_H + 6 * DAY_H) {
        number = first_shown() + (e->b - HEAD_H) / DAY_H * 7 + (e->a - WEEK_W) / DAY_W;
        if (number != chosen) {
            go(number);
        }
    }
    was_down = down;
}

int main(int argc, char **argv)
{
    struct gui_event e;
    struct datetime now;
    if (help_wanted(argc, argv, "CALENDAR")) {
        return 0;
    }
    if (argc > 1) {
        path_full(path, argv[1]);
    }
    if (gui_start() < 0) {
        return 1;
    }
    dos_gettime(&now);
    chosen = today = number_of(now.year, now.month, now.day);
    build();
    if (!load()) {
        gui_end();
        return 1;
    }
    show();
    for (;;) {
        int result = gui_wait(&e, 60000);
        if (result < 0 || result > 0 && (e.kind == GUI_CLOSE || e.kind == GUI_MENU && e.a == M_LEAVE)) {
            break;
        }
        dos_gettime(&now);
        if (number_of(now.year, now.month, now.day) != today) {        /* midnight has passed */
            today = number_of(now.year, now.month, now.day);
            show();
        }
        if (result == 0) {
            continue;
        }
        switch (e.kind) {
        case GUI_CLICK:
            if (e.id == PREVIOUS || e.id == NEXT) {
                go_month(e.id == NEXT ? 1 : -1);
            } else if (e.id == TODAY) {
                go(today);
            } else if (e.id == ADD) {
                add();
            } else if (e.id == DELETE) {
                delete();
            }
            break;
        case GUI_CHANGE:
            if (e.id == FIELD) {
                strcpy(typed, e.text);
            } else if (e.id == NOTES) {
                note_row = e.a;
                gui_enable(window, DELETE, note_row >= 0);
            }
            break;
        case GUI_TAKEN:
            if (e.id == COMING && coming_first + e.a < count) {
                go(notes[coming_first + e.a].day);
            }
            break;
        case GUI_MENU:  take_menu(e.a); break;
        case GUI_KEY:   take_key(e.a, e.id); break;
        case GUI_MOUSE: take_mouse(&e); break;
        }
    }
    gui_end();
    return 0;
}
