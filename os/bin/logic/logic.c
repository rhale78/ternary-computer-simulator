/* logic.c - a small laboratory for ternary gates. Three switches A, B, C and four gates; each gate may take the switches and
   the gates before it, so there is never a loop and one pass from left to right gives all values. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>
#include <gui.h>

#define NAME    "Logic"
#define GATES   4
#define INPUTS  3                      /* sources 0 to 2 are the switches, 3 to 6 the gates */
#define COLS    76
#define ROWS    19
#define SIDE    49

/* The picture, in pixels. Each source has a row of its own and each gate a column, so no wire runs through a gate. */
#define ROW_H   14
#define GATE_X  60
#define GATE_W  36
#define STEP_X  54
#define PICTURE_COLS 46
#define PICTURE_ROWS 15

#define TABLE_X    18
#define TABLE_ROW  2
#define TABLE_STEP 48
#define CELL_W     12

enum { PICTURE = 1, FORMULA, KINDS, FIRST, SECOND, HEAD, TABLE, PICK = 20 };
enum { M_NEW = 1, M_OPEN, M_SAVE, M_LEAVE = 5, M_HALF = 7, M_SUM, M_EQUAL, M_MORGAN, M_HELP = 12 };

static const char menu[] =
    "&File\n &New\tCtrl+N\n &Open\u{2026}\tCtrl+O\n &Save as\u{2026}\tCtrl+S\n -\n L&eave\n"
    "&Examples\n &Half adder\n &Sum of three trits\n Are all three &equal\n &De Morgan's rule\n&Help\n &Help\tF1\n";

enum { NONE, MIN, MAX, SUM, CONS, ANY, MUL, SAME, NMIN, NMAX, STI, PTI, NTI, KIND_COUNT };
static const char *kinds[] = { "none", "MIN", "MAX", "SUM", "CONS", "ANY", "MUL", "SAME", "NMIN", "NMAX", "STI", "PTI", "NTI" };
static const char *meanings[] = {
    "nothing here; its wire is 0", "the smaller one", "the larger one", "the sum without the carry",
    "the carry: + or - when both agree", "the sign of the sum", "the product", "+ when both are equal, else -",
    "MIN, turned around", "MAX, turned around", "+ and - change places", "- for +, else +", "+ for -, else -"
};

struct gate { int kind; int from[2]; };

static struct gate gates[GATES];
static int values[INPUTS + GATES];
static int chosen;                     /* a gate */
static int window;

static int two_inputs(int kind)
{
    return kind >= MIN && kind <= NMAX;
}

static int work(int kind, int a, int b)
{
    switch (kind) {
    case MIN:  return a < b ? a : b;
    case MAX:  return a > b ? a : b;
    case SUM:  return __trit(a + b, 0);
    case CONS: return __trit(a + b, 1);
    case ANY:  return a + b > 0 ? 1 : a + b < 0 ? -1 : 0;
    case MUL:  return a * b;
    case SAME: return a == b ? 1 : -1;
    case NMIN: return a < b ? -a : -b;
    case NMAX: return a > b ? -a : -b;
    case STI:  return -a;
    case PTI:  return a == 1 ? -1 : 1;
    case NTI:  return a == -1 ? 1 : -1;
    }
    return 0;
}

static void compute(int *all)
{
    for (int i = 0; i < GATES; i++) {
        all[INPUTS + i] = work(gates[i].kind, all[gates[i].from[0]], all[gates[i].from[1]]);
    }
}

static const char *name_of(int source)
{
    static const char *names[] = { "A", "B", "C", "G1", "G2", "G3", "G4" };
    return names[source];
}

static int sign(int value)
{
    return "-0+"[value + 1];
}

/* --- the picture ----------------------------------------------------------------------------------------------------------------- */

static int color_of(int value)
{
    return value > 0 ? RED : value < 0 ? BLUE : GREY;
}

static int middle(int row)
{
    return row * ROW_H + ROW_H / 2;
}

static int row_of(int source)          /* A 0, G1 2, B 4, G2 6, C 8, G3 10, G4 13 */
{
    static const char rows[] = { 0, 4, 8, 2, 6, 10, 13 };
    return rows[source];
}

static int gate_x(int gate)
{
    return GATE_X + gate * STEP_X;
}

static void across(int x1, int x2, int y, int color)
{
    gui_fill(window, PICTURE, x1, y, x2 - x1 + 2, 2, color);
}

static void upright(int x, int y1, int y2, int color)
{
    gui_fill(window, PICTURE, x, y1 < y2 ? y1 : y2, 2, abs(y2 - y1) + 2, color);
}

static void draw_wire(int gate, int pin)
{
    int source = gates[gate].from[pin];
    int color = color_of(values[source]);
    int x = gate_x(gate);
    int lane = x - (pin == 0 ? 15 : 9);
    int from = middle(row_of(source));
    int to = middle(row_of(INPUTS + gate) + (pin == 0 ? -1 : 1));
    across(source < INPUTS ? 24 : gate_x(source - INPUTS) + GATE_W, lane, from, color);
    upright(lane, from, to, color);
    across(lane, x, to, color);
    gui_fill(window, PICTURE, lane - 2, from - 2, 6, 6, color);
}

static void draw(void)
{
    char say[8];
    gui_clear(window, PICTURE, WHITE);
    for (int i = GATES - 1; i >= 0; i--) {
        for (int pin = 0; pin < (gates[i].kind == NONE ? 0 : two_inputs(gates[i].kind) ? 2 : 1); pin++) {
            draw_wire(i, pin);
        }
    }
    for (int i = 0; i < INPUTS; i++) {
        int y = row_of(i) * ROW_H;
        gui_fill(window, PICTURE, 0, y, 24, ROW_H, color_of(values[i]));
        sprintf(say, "%s %c", name_of(i), sign(values[i]));
        gui_draw(window, PICTURE, 3, y + 2, say, WHITE);
    }
    for (int i = 0; i < GATES; i++) {
        int row = row_of(INPUTS + i);
        int x = gate_x(i);
        int y = (row - 1) * ROW_H;
        int color = gates[i].kind == NONE ? GREY : BLACK;
        int value = values[INPUTS + i];
        gui_fill(window, PICTURE, x, y, GATE_W, 3 * ROW_H, color);
        gui_fill(window, PICTURE, x + 2, y + 2, GATE_W - 4, 3 * ROW_H - 4, i == chosen ? YELLOW : CREAM);
        gui_draw(window, PICTURE, x + 12, y + 3, name_of(INPUTS + i), color);
        gui_draw(window, PICTURE, x + 6, y + 16, kinds[gates[i].kind], color);
        if (gates[i].kind != NONE) {
            across(x + GATE_W, x + GATE_W + 4, middle(row), color_of(value));
            sprintf(say, "%c", sign(value));
            gui_draw(window, PICTURE, x + GATE_W + 6, middle(row) - 12, say, color_of(value));
        }
    }
}

/* --- the right half ----------------------------------------------------------------------------------------------------------------- */

/* All 27 cases of the chosen gate at once: three squares for C, in each of them A goes across and B down. */
static void show_table(void)
{
    char say[20];
    int all[INPUTS + GATES];
    sprintf(say, "%s for every A, B, C", name_of(INPUTS + chosen));
    gui_text(window, HEAD, say);
    gui_clear(window, TABLE, WHITE);
    for (int i = 0; i < 27; i++) {
        int x;
        int y;
        for (int j = 0; j < INPUTS; j++) {
            all[j] = __trit(i - 13, j);
        }
        compute(all);
        x = TABLE_X + (all[2] + 1) * TABLE_STEP + (all[0] + 1) * CELL_W;
        y = (all[1] + 1 + TABLE_ROW) * ROW_H;
        gui_fill(window, TABLE, x, y, CELL_W, ROW_H, color_of(all[INPUTS + chosen]));
        sprintf(say, "%c", sign(all[INPUTS + chosen]));
        gui_draw(window, TABLE, x + 3, y + 2, say, WHITE);
        if (all[0] == values[0] && all[1] == values[1] && all[2] == values[2]) {                /* the case that the switches show */
            gui_fill(window, TABLE, x, y, CELL_W, 2, BLACK);
            gui_fill(window, TABLE, x, y + ROW_H - 2, CELL_W, 2, BLACK);
        }
    }
    for (int i = 0; i < 3; i++) {
        int x = TABLE_X + i * TABLE_STEP;
        sprintf(say, "C %c", sign(i - 1));
        gui_draw(window, TABLE, x + 9, 2, say, BLACK);
        gui_draw(window, TABLE, x + 3, ROW_H + 2, "- 0 +", GREY);
        sprintf(say, "%c", sign(i - 1));
        gui_draw(window, TABLE, 3, (i + TABLE_ROW) * ROW_H + 2, say, GREY);
    }
    gui_draw(window, TABLE, 3, 6 * ROW_H + 2, "A across, B down", BLACK);
}

static void show_gate(void)
{
    struct gate *g = &gates[chosen];
    char say[80];
    int two = two_inputs(g->kind);
    gui_value(window, PICK + chosen, 1);
    gui_value(window, KINDS, g->kind);
    sprintf(say, "&1: %s", name_of(g->from[0]));
    gui_text(window, FIRST, say);
    sprintf(say, "&2: %s", two ? name_of(g->from[1]) : "-");
    gui_text(window, SECOND, say);
    gui_enable(window, FIRST, g->kind != NONE);
    gui_enable(window, SECOND, two);
    if (g->kind == NONE) {
        sprintf(say, "%s: %s", name_of(INPUTS + chosen), meanings[NONE]);
    } else if (two) {
        sprintf(say, "%s = %s( %s, %s ): %s", name_of(INPUTS + chosen), kinds[g->kind], name_of(g->from[0]),
                name_of(g->from[1]), meanings[g->kind]);
    } else {
        sprintf(say, "%s = %s( %s ): %s", name_of(INPUTS + chosen), kinds[g->kind], name_of(g->from[0]), meanings[g->kind]);
    }
    gui_text(window, FORMULA, say);
}

static void show_all(void)
{
    compute(values);
    draw();
    show_gate();
    show_table();
}

static void build(void)
{
    char items[80] = "";
    char say[8];
    window = gui_window(NAME, COLS, ROWS);
    gui_menu(window, menu);
    gui_control(window, PICTURE, GUI_CANVAS, 1, 1, PICTURE_COLS, PICTURE_ROWS, "");
    gui_control(window, FORMULA, GUI_LABEL, 1, 17, PICTURE_COLS + 1, 1, "");
    for (int i = 0; i < GATES; i++) {
        sprintf(say, "G%d", i + 1);
        gui_control(window, PICK + i, GUI_CHOICE, SIDE + 7 * i, 0, 6, 1, say);
    }
    for (int i = 0; i < KIND_COUNT; i++) {
        strcat(items, kinds[i]);
        strcat(items, "\n");
    }
    gui_control(window, KINDS, GUI_LIST, SIDE, 2, 14, 5, items);
    gui_control(window, FIRST, GUI_BUTTON, SIDE + 15, 2, 11, 1, "");
    gui_control(window, SECOND, GUI_BUTTON, SIDE + 15, 4, 11, 1, "");
    gui_control(window, HEAD, GUI_LABEL, SIDE, 8, 26, 1, "");
    gui_control(window, TABLE, GUI_CANVAS, SIDE, 9, 26, 7, "");
}

/* --- files ------------------------------------------------------------------------------------------------------------------------------ */

static int find_name(const char *const *list, int count, const char *word)
{
    for (int i = 0; i < count; i++) {
        if (stricmp(list[i], word) == 0) {
            return i;
        }
    }
    return -1;
}

static void open_file(const char *path)
{
    char *text = gui_load(NAME, path, 2000, NULL);
    struct gate read[GATES];
    char *word;
    int fine;
    if (text == NULL) {
        return;
    }
    word = strtok(text, " \r\n");
    fine = word != NULL && strcmp(word, "LOGIC") == 0;
    for (int i = 0; fine && i < GATES; i++) {
        word = strtok(NULL, " \r\n");
        read[i].kind = word ? find_name(kinds, KIND_COUNT, word) : -1;
        fine = read[i].kind >= 0;
        for (int pin = 0; fine && pin < 2; pin++) {
            int source = 0;
            word = strtok(NULL, " \r\n");
            while (word && source < INPUTS + i && stricmp(name_of(source), word) != 0) {
                source++;
            }
            fine = word != NULL && source < INPUTS + i;        /* only what stands before this gate */
            read[i].from[pin] = source;
        }
    }
    free(text);
    if (fine) {
        memcpy(gates, read, sizeof(gates));
        show_all();
    } else {
        gui_message(NAME, "This is not a circuit of LOGIC.", "&OK");
    }
}

static void save_file(const char *path)
{
    char text[120] = "LOGIC\n";
    char *to = text + strlen(text);
    for (int i = 0; i < GATES; i++) {
        to += sprintf(to, "%s %s %s\n", kinds[gates[i].kind], name_of(gates[i].from[0]), name_of(gates[i].from[1]));
    }
    gui_save(NAME, path, text, to - text);
}

/* --- what the user does -------------------------------------------------------------------------------------------------------------------- */

static void set_gate(int gate, int kind, int first, int second)
{
    gates[gate].kind = kind;
    gates[gate].from[0] = first;
    gates[gate].from[1] = second;
}

static void clear(void)
{
    for (int i = 0; i < GATES; i++) {
        set_gate(i, NONE, 0, 1);
    }
    chosen = 0;
}

static void take_menu(int line)
{
    static char path[PATH_MAX] = "";
    switch (line) {
    case M_NEW:
        clear();
        break;
    case M_OPEN:
        if (gui_file("Open a circuit", path, "*.LGC", 0) == 1) {
            open_file(path);
        }
        return;
    case M_SAVE:
        if (gui_file("Save the circuit", path, "*.LGC", 1) == 1) {
            save_file(path);
        }
        return;
    case M_HALF:                       /* A + B = 3 * G2 + G1 */
        clear();
        set_gate(0, SUM, 0, 1);
        set_gate(1, CONS, 0, 1);
        break;
    case M_SUM:                        /* the lowest trit of A + B + C, and the two carries it leaves behind */
        clear();
        set_gate(0, SUM, 0, 1);
        set_gate(1, CONS, 0, 1);
        set_gate(2, SUM, 3, 2);
        set_gate(3, CONS, 3, 2);
        break;
    case M_EQUAL:
        clear();
        set_gate(0, SAME, 0, 1);
        set_gate(1, SAME, 1, 2);
        set_gate(2, MIN, 3, 4);
        break;
    case M_MORGAN:                     /* turning MIN around is the same as MAX of both turned around */
        clear();
        set_gate(0, STI, 0, 1);
        set_gate(1, STI, 1, 1);
        set_gate(2, MAX, 3, 4);
        set_gate(3, NMIN, 0, 1);
        break;
    case M_HELP:
        gui_help("LOGIC");
        return;
    default:
        return;
    }
    show_all();
}

static void next_source(int pin)
{
    gates[chosen].from[pin] = (gates[chosen].from[pin] + 1) % (INPUTS + chosen);
    show_all();
}

static void turn_switch(int number)
{
    values[number] = values[number] == 1 ? -1 : values[number] + 1;
    show_all();
}

static void click(int x, int y)
{
    int row = y / ROW_H;
    for (int i = 0; i < INPUTS; i++) {
        if (x < 24 && row == row_of(i)) {
            turn_switch(i);
            return;
        }
    }
    for (int i = 0; i < GATES; i++) {
        int from = row - row_of(INPUTS + i);
        if (from < -1 || from > 1 || x < gate_x(i) - 18 || x >= gate_x(i) + GATE_W) {
            continue;
        }
        chosen = i;
        if (x < gate_x(i) && from != 0 && (from < 0 ? gates[i].kind != NONE : two_inputs(gates[i].kind))) {
            next_source(from > 0);     /* the end of a wire */
        } else {
            draw();
            show_gate();
            show_table();
        }
        return;
    }
}

/* A click on a case sets the switches to it. */
static void click_table(int x, int y)
{
    int square = (x - TABLE_X) / TABLE_STEP;
    int across = (x - TABLE_X) % TABLE_STEP / CELL_W;
    int down = y / ROW_H - TABLE_ROW;
    if (x >= TABLE_X && square < 3 && across < 3 && down >= 0 && down < 3) {
        values[0] = across - 1;
        values[1] = down - 1;
        values[2] = square - 1;
        show_all();
    }
}

static void take_key(int key)
{
    int letter = KEY_CHAR(key);
    letter = letter >= 'a' && letter <= 'z' ? letter - 32 : letter;
    if (letter >= 'A' && letter <= 'C') {
        turn_switch(letter - 'A');
    } else if (letter >= '1' && letter <= '4') {
        chosen = letter - '1';
        draw();
        show_gate();
        show_table();
    }
}

int main(int argc, char **argv)
{
    struct gui_event e;
    int was_down = 0;
    if (help_wanted(argc, argv, "LOGIC")) {
        return 0;
    }
    if (gui_start() < 0) {
        return 1;
    }
    build();
    take_menu(M_HALF);
    if (argc > 1) {
        open_file(argv[1]);
    }
    while (gui_wait(&e, -1) > 0 && e.kind != GUI_CLOSE && !(e.kind == GUI_MENU && e.a == M_LEAVE)) {
        if (e.kind == GUI_MENU) {
            take_menu(e.a);
        } else if (e.kind == GUI_CLICK) {
            next_source(e.id == SECOND);
        } else if (e.kind == GUI_CHANGE && e.id == KINDS && e.a >= 0 && e.a < KIND_COUNT) {
            gates[chosen].kind = e.a;
            show_all();
        } else if (e.kind == GUI_CHANGE && e.id >= PICK && e.a) {
            chosen = e.id - PICK;
            draw();
            show_gate();
            show_table();
        } else if (e.kind == GUI_KEY && e.id == PICTURE) {
            take_key(e.a);
        } else if (e.kind == GUI_MOUSE) {
            int down = __trit(e.text[0], 0) == 1;
            if (down && !was_down && e.id == PICTURE) {
                click(e.a, e.b);
            } else if (down && !was_down) {
                click_table(e.a, e.b);
            }
            was_down = down;
        }
    }
    gui_end();
    return 0;
}
