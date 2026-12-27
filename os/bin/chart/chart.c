/* chart.c - draws a table of numbers: lines, bars or a pie. The table is a text with commas (csv.h). The first line has the
   names of the columns, the first column the names of the rows; every other column that holds only numbers can be drawn. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>
#include <float.h>
#include <dos.h>
#include <csv.h>
#include <gui.h>

#define NAME       "Chart"
#define COLUMNS    6                   /* that can be drawn */
#define ALL        20                  /* columns in a file */
#define ROWS       243
#define WORD       40
#define LONGEST    60000
#define SLICES     11                  /* the rest of a pie is one more slice */
#define LETTER     6                   /* pixels */
#define SIDE       20                  /* cells for the check boxes */

enum { LINES = 1, BARS, PIE, PICTURE, SAY, CHECKS = 10 };
enum { M_OPEN = 1, M_AGAIN, M_LEAVE = 4, M_LINES = 6, M_BARS, M_PIE, M_HELP = 10 };

static const char menu[] =
    "&File\n &Open\u{2026}\tCtrl+O\n &Read again\tF5\n -\n L&eave\n&View\n &Lines\tCtrl+L\n &Bars\tCtrl+B\n &Pie\tCtrl+P\n"
    "&Help\n &Help\tF1\n";

static const int colors[] = { BLUE, RED, DARKGREEN, ORANGE, PURPLE, DARKCYAN, YELLOW, DARKRED, LIGHTGREEN, PINK, OLIVE, GREY };

static char labels[ROWS][WORD];
static char names[COLUMNS][WORD];
static float values[COLUMNS][ROWS];
static char there[COLUMNS][ROWS];      /* 0: the table has no number here */
static char shown[COLUMNS];
static int rows;
static int columns;
static char path[PATH_MAX];
static int kind = LINES;
static int cols = 76;                  /* of the window */
static int lines = 21;
static int window;
static int coarse;                     /* on a text screen, where a dot is 6 x 7 pixels */

static int width;                      /* of the picture */
static int height;
static int left;                       /* where the axes are */
static int bottom;
static int top = 8;
static float lowest;
static float highest;

/* --- the table ------------------------------------------------------------------------------------------------------------ */

static int is_number(const char *word)
{
    char *end;
    strtod(word, &end);
    while (*end == ' ') {
        end++;
    }
    return end != word && *end == 0;
}

/* Reads the text twice: first to learn which columns hold only numbers. */
static int parse(const char *text)
{
    char word[WORD];
    char usable[ALL];
    char filled[ALL];
    char place[ALL];                   /* which of the columns that can be drawn, or -1 */
    const char *at = text;
    int row = 0;
    int column = 0;
    int more;
    int head = 0;                      /* 1: the first line has names */
    memset(usable, 1, ALL);
    memset(filled, 0, ALL);
    while ((more = csv_read(&at, word, WORD)) >= 0) {
        if (column > 0 && column < ALL && word[0]) {
            if (row == 0) {
                head |= !is_number(word);
            } else {
                usable[column] &= is_number(word);
                filled[column] = 1;
            }
        }
        column = more ? column + 1 : 0;
        row += !more;
    }
    columns = 0;
    for (int i = 1; i < ALL; i++) {
        place[i] = usable[i] && filled[i] && columns < COLUMNS ? columns++ : -1;
    }
    at = text;
    rows = head ? -1 : 0;
    column = 0;
    memset(there, 0, sizeof(there));
    memset(labels, 0, sizeof(labels));
    for (int i = 0; i < COLUMNS; i++) {
        sprintf(names[i], "Column %d", i + 1);
        shown[i] = i < columns;
    }
    while (rows < ROWS && (more = csv_read(&at, word, WORD)) >= 0) {
        int to = column > 0 && column < ALL ? place[column] : -1;
        if (rows < 0 && to >= 0) {
            strcpy(names[to], word);
        } else if (rows >= 0 && column == 0) {
            strcpy(labels[rows], word);
        } else if (rows >= 0 && to >= 0 && word[0]) {
            values[to][rows] = atof(word);
            there[to][rows] = 1;
        }
        if (more) {
            column++;
        } else {
            rows += column > 0 || rows < 0 || labels[rows][0];         /* an empty line is no row */
            column = 0;
        }
    }
    if (rows == ROWS && *at) {
        gui_message(NAME, "Only the first 243 rows are drawn.", "&OK");
    }
    rows = rows < 0 ? 0 : rows;
    return columns > 0 && rows > 0;
}

/* --- drawing --------------------------------------------------------------------------------------------------------------------- */

static void write_at(int x, int y, const char *text, int color)
{
    gui_draw(window, PICTURE, x, y, text, color);
}

static int y_of(float value)
{
    return bottom - (int)round((value - lowest) / (highest - lowest) * (bottom - top));
}

/* The distance between two lines of the scale: 1, 2 or 5 with zeros */
static float nice_step(float range, int most)
{
    float step = pow(10.0, floor(log10(range / most)));
    while (range / step > most) {
        if (range / (2 * step) <= most) {
            return 2 * step;
        }
        if (range / (5 * step) <= most) {
            return 5 * step;
        }
        step *= 10;
    }
    return step;
}

static void axes(int with_zero)
{
    char word[20];
    float step;
    int widest = 1;
    int longest = 1;
    int first;
    int last;
    int every;
    int slot;
    lowest = FLT_MAX;
    highest = -FLT_MAX;
    for (int i = 0; i < columns; i++) {
        for (int j = 0; j < rows; j++) {
            if (shown[i] && there[i][j]) {
                lowest = values[i][j] < lowest ? values[i][j] : lowest;
                highest = values[i][j] > highest ? values[i][j] : highest;
            }
        }
    }
    if (lowest > 0 && (with_zero || lowest < highest * 0.6)) {
        lowest = 0;
    }
    if (highest < 0 && (with_zero || highest > lowest * 0.6)) {
        highest = 0;
    }
    if (highest == lowest) {
        highest += highest == 0 ? 1 : fabs(highest) / 10;
    }
    bottom = height - 18;
    step = nice_step(highest - lowest, (bottom - top) / 28);
    first = floor(lowest / step);
    last = ceil(highest / step);
    lowest = first * step;
    highest = last * step;
    for (int i = first; i <= last; i++) {
        int length = sprintf(word, "%g", i * step);
        widest = length > widest ? length : widest;
    }
    left = (widest + 2) * LETTER;
    for (int i = first; i <= last; i++) {
        int y = y_of(i * step);
        int length = sprintf(word, "%g", i * step);
        if (i == 0 || !coarse) {
            gui_line(window, PICTURE, left, y, width - 4, y, i == 0 ? BLACK : GREY);
        }
        write_at((widest + 1 - length) * LETTER, y - 5, word, BLACK);
    }
    gui_line(window, PICTURE, left, top, left, bottom, BLACK);
    for (int j = 0; j < rows; j++) {
        int length = strlen(labels[j]);
        longest = length > longest ? length : longest;
    }
    longest = longest > 12 ? 12 : longest;
    slot = (width - 4 - left) / rows;
    every = ((longest + 1) * LETTER + slot - 1) / (slot < 1 ? 1 : slot);       /* so many rows for each name that fits */
    every = every < 1 ? 1 : every;
    for (int j = 0; j < rows; j += every) {
        int x = left + (2 * j + 1) * (width - 4 - left) / (2 * rows);
        strlcpy(word, labels[j], 13);
        x -= strlen(word) * LETTER / 2;
        x = x > width - (int)strlen(word) * LETTER ? width - (int)strlen(word) * LETTER : x;
        write_at(x, bottom + 5, word, BLACK);
    }
}

static int x_of(int row)               /* the middle of its place */
{
    return left + (2 * row + 1) * (width - 4 - left) / (2 * rows);
}

static void draw_lines(void)
{
    axes(0);
    for (int i = 0; i < columns; i++) {
        int before = -1;               /* the row of the last point */
        if (!shown[i]) {
            continue;
        }
        for (int j = 0; j < rows; j++) {
            int x = x_of(j);
            int y;
            if (!there[i][j]) {
                continue;              /* a gap is crossed by the line */
            }
            y = y_of(values[i][j]);
            if (before >= 0) {
                int from = y_of(values[i][before]);
                gui_line(window, PICTURE, x_of(before), from, x, y, colors[i]);
                if (!coarse) {
                    gui_line(window, PICTURE, x_of(before), from + 1, x, y + 1, colors[i]);
                }
            }
            if (width / rows > 12 && !coarse) {
                gui_fill(window, PICTURE, x - 2, y - 2, 5, 6, colors[i]);
            }
            before = j;
        }
    }
}

static void draw_bars(void)
{
    int count = 0;
    int nth = 0;
    int slot;
    int wide;
    int zero;
    axes(1);
    zero = y_of(0);
    for (int i = 0; i < columns; i++) {
        count += shown[i];
    }
    slot = (width - 4 - left) / rows;
    wide = slot * 4 / 5 / count;
    wide = wide < 1 ? 1 : wide > 40 ? 40 : wide;
    for (int i = 0; i < columns; i++) {
        if (!shown[i]) {
            continue;
        }
        for (int j = 0; j < rows; j++) {
            int y = there[i][j] ? y_of(values[i][j]) : zero;
            int x = x_of(j) - wide * count / 2 + nth * wide;
            if (y != zero) {
                gui_fill(window, PICTURE, x, y < zero ? y : zero + 1, wide > 3 ? wide - 1 : wide, abs(zero - y), colors[i]);
            }
        }
        nth++;
    }
}

/* Row by row: where a row crosses the lines between the slices a new colour begins. */
static void draw_pie(void)
{
    static float ends[SLICES + 2];     /* the angle at which each slice ends, clockwise from the top */
    float slices[SLICES + 2];
    int along[SLICES + 2];             /* the line at the end of each slice: so far to the right for each row down ... */
    char is_below[SLICES + 2];         /* ... and whether it goes down from the middle */
    int half = 0;                      /* the row reaches so far to both sides */
    float sum = 0;
    float angle = 0;
    char say[60];
    int column = 0;
    int count = 0;
    int others = 0;
    int radius = (height - 40) / 2;
    int middle_x;
    int middle_y;
    int step = coarse ? 7 : 1;
    while (!shown[column]) {
        column++;
    }
    for (int j = 0; j < rows; j++) {
        float value = there[column][j] ? values[column][j] : 0;
        if (value < 0) {
            write_at(12, 12, "A pie cannot show numbers below zero.", RED);
            return;
        }
        if (j < SLICES || rows == SLICES + 1) {
            slices[count++] = value;
        } else {
            others = 1;
            count = SLICES + 1;
            slices[SLICES] = (j == SLICES ? 0 : slices[SLICES]) + value;
        }
        sum += value;
    }
    if (sum == 0) {
        write_at(12, 12, "All numbers are zero.", RED);
        return;
    }
    radius = radius > width / 4 ? width / 4 : radius;
    middle_x = radius + 14;
    middle_y = 24 + radius;
    write_at(12, 6, names[column], BLACK);
    for (int i = 0; i < count; i++) {
        angle += slices[i] / sum * 6.2831853;
        ends[i] = angle;
    }
    ends[count - 1] = 7;               /* no gap when the sum was rounded */
    /* Reals take long here, so the rows are done in whole numbers: 300 is one pixel. */
    for (int i = 0; i < count; i++) {
        float end = i == count - 1 ? 0 : ends[i];              /* the last one ends at the top */
        float down = -cos(end);
        float slope = sin(end) / (down == 0 ? 0.001 : down);
        is_below[i] = down > 0;
        along[i] = (int)(300 * (slope > 1000 ? 1000 : slope < -1000 ? -1000 : slope));
    }
    for (int y = -radius; y < radius; y += step) {
        int middle = 2 * (y + step / 2) + 1;                   /* in halves of a pixel */
        int cross[SLICES + 3];
        int behind[SLICES + 3];        /* the slice on the right of it */
        int n = 1;
        while (4 * half * half + middle * middle < 4 * radius * radius) {
            half++;
        }
        while (half > 0 && 4 * half * half + middle * middle > 4 * radius * radius) {
            half--;
        }
        cross[0] = -half * 300;
        for (int i = 0; i < count; i++) {
            int x = along[i] * middle / 2;
            int at = n;
            if (is_below[i] != (middle > 0) || x <= cross[0] || x >= -cross[0]) {
                continue;              /* this line goes to the other side, or leaves the circle before */
            }
            /* From left to right the slices follow each other above the middle, and the other way round below it. */
            while (at > 1 && (middle < 0 ? cross[at - 1] > x : cross[at - 1] >= x)) {
                cross[at] = cross[at - 1];
                behind[at] = behind[at - 1];
                at--;
            }
            cross[at] = x;
            behind[at] = middle < 0 ? (i + 1) % count : i;
            n++;
        }
        cross[n] = -cross[0];
        behind[0] = 0;
        if (n > 1) {
            behind[0] = (behind[1] + (middle < 0 ? count - 1 : 1)) % count;
        } else {                       /* the whole row is in one slice: the one that holds its middle */
            while (ends[behind[0]] < (middle < 0 ? 0 : 3.1415927)) {
                behind[0]++;
            }
        }
        for (int i = 0; i < n; i++) {
            int from = cross[i] / 300;
            int to = cross[i + 1] / 300;
            if (to > from) {
                gui_fill(window, PICTURE, middle_x + from, middle_y + y, to - from, step, colors[behind[i]]);
            }
        }
    }
    for (int i = 0; i < count; i++) {
        int y = 24 + i * 14;
        int x = 2 * radius + 36;
        gui_fill(window, PICTURE, x, y + 1, 12, 9, colors[i]);
        snprintf(say, sizeof(say), "%4.1f%%  %s", slices[i] / sum * 100, others && i == SLICES ? "others" : labels[i]);
        write_at(x + 18, y, say, BLACK);
    }
}

static void draw(void)
{
    int any = 0;
    gui_canvas_size(window, PICTURE, &width, &height);
    gui_text(window, SAY, "");
    gui_clear(window, PICTURE, WHITE);
    for (int i = 0; i < columns; i++) {
        any |= shown[i];
        /* the colour of each column, beside its check box; in a pie the colours are for the rows */
        gui_control(window, CHECKS + COLUMNS + i, GUI_CANVAS, cols - SIDE + 1, 2 + 2 * i, kind == PIE ? 0 : 2, 1, "");
        if (kind != PIE) {
            gui_clear(window, CHECKS + COLUMNS + i, colors[i]);
        }
    }
    if (rows == 0) {
        write_at(12, 12, "File, Open reads a table, for example", BLACK);
        write_at(12, 26, "C:\\SAMPLES\\PLANETS.CSV", BLACK);
    } else if (!any) {
        write_at(12, 12, "Choose a column on the right.", BLACK);
    } else if (kind == PIE) {
        draw_pie();
    } else if (kind == BARS) {
        draw_bars();
    } else {
        draw_lines();
    }
}

/* --- the window --------------------------------------------------------------------------------------------------------------------- */

static void place_all(void)
{
    char name[SIDE];
    int x = cols - SIDE + 1;
    gui_control(window, LINES, GUI_CHOICE, 1, 0, 10, 1, "&Lines");
    gui_control(window, BARS, GUI_CHOICE, 12, 0, 9, 1, "&Bars");
    gui_control(window, PIE, GUI_CHOICE, 22, 0, 8, 1, "&Pie");
    gui_value(window, kind, 1);
    gui_control(window, PICTURE, GUI_CANVAS, 1, 2, cols - SIDE - 1, lines - 4, "");
    gui_control(window, SAY, GUI_LABEL, 1, lines - 1, cols - 2, 1, "");
    for (int i = 0; i < COLUMNS; i++) {
        int is = i < columns;
        strlcpy(name, names[i], SIDE - 6);
        for (char *p = name; *p; p++) {
            *p = *p == '&' ? '+' : *p;
        }
        if (!is) {
            gui_control(window, CHECKS + COLUMNS + i, GUI_CANVAS, x, 2 + 2 * i, 0, 1, "");
        }
        gui_control(window, CHECKS + i, GUI_CHECK, x + 3, 2 + 2 * i, is ? SIDE - 5 : 0, 1, name);
        if (is) {
            gui_value(window, CHECKS + i, shown[i]);
        }
    }
}

static void read_file(void)
{
    char title[40];
    char *text = gui_load(NAME, path, LONGEST, NULL);
    if (text == NULL) {
        return;
    }
    if (!parse(text)) {
        rows = 0;
        columns = 0;
        gui_message(NAME, "This table has no column that holds only numbers.\nThe first column is for the names.", "&OK");
    }
    free(text);
    snprintf(title, sizeof(title), "%s - %s", NAME, path_name(path));
    gui_title(window, title);
    place_all();
    draw();
}

static void choose_kind(int id)
{
    kind = id;
    gui_value(window, id, 1);
    draw();
}

/* The numbers of the row below the mouse */
static void tell(int x)
{
    char say[120] = "";
    int row;
    if (rows == 0 || kind == PIE || x < left || x >= width - 4) {
        gui_text(window, SAY, "");
        return;
    }
    row = (x - left) * rows / (width - 4 - left);
    snprintf(say, sizeof(say), "%s: ", labels[row]);
    for (int i = 0; i < columns; i++) {
        int length = strlen(say);
        if (shown[i] && there[i][row]) {
            snprintf(say + length, sizeof(say) - length, " %.12s %g ", names[i], values[i][row]);
        }
    }
    gui_text(window, SAY, say);
}

static void take_menu(int line)
{
    char other[PATH_MAX];
    switch (line) {
    case M_OPEN:
        strcpy(other, path[0] ? path : "C:\\SAMPLES\\");
        if (gui_file("Open a table", other, "*.CSV", 0) == 1) {
            strcpy(path, other);
            read_file();
        }
        break;
    case M_AGAIN:
        if (path[0]) {
            read_file();
        }
        break;
    case M_LINES: choose_kind(LINES); break;
    case M_BARS:  choose_kind(BARS); break;
    case M_PIE:   choose_kind(PIE); break;
    case M_HELP:  gui_help("CHART"); break;
    }
}

int main(int argc, char **argv)
{
    struct gui_event e;
    if (help_wanted(argc, argv, "CHART")) {
        return 0;
    }
    coarse = gui_start();
    if (coarse < 0) {
        return 1;
    }
    coarse = coarse == GUI_TEXT;
    window = gui_window(NAME, cols + GUI_GROWS, lines);
    gui_menu(window, menu);
    if (argc > 1) {
        path_full(path, argv[1]);
        read_file();
    }
    if (rows == 0) {
        place_all();
        draw();
    }
    while (gui_wait(&e, -1) > 0 && e.kind != GUI_CLOSE && !(e.kind == GUI_MENU && e.a == M_LEAVE)) {
        if (e.kind == GUI_MENU) {
            take_menu(e.a);
        } else if (e.kind == GUI_CHANGE && e.id <= PIE && e.a) {
            kind = e.id;
            draw();
        } else if (e.kind == GUI_CHANGE && e.id >= CHECKS && e.id < CHECKS + COLUMNS) {
            shown[e.id - CHECKS] = e.a;
            draw();
        } else if (e.kind == GUI_MOUSE && e.id == PICTURE) {
            tell(e.a);
        } else if (e.kind == GUI_SIZE) {
            cols = e.a < 44 ? 44 : e.a;
            lines = e.b < 10 ? 10 : e.b;
            place_all();
            draw();
        }
    }
    gui_end();
    return 0;
}
