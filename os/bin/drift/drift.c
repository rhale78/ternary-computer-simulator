/* DRIFT - a puzzle with a boat on a river. Each place of the river has a current: left, straight on or right, which is a trit.
   Turning a row adds 1 to all its trits without a carry, so each row has three positions, and any of them is one turn away
   at most. DRIFT [level] */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <conio.h>
#include <tools.h>

#define WIDTH 19
#define MOST_ROWS 16
#define START (WIDTH / 2)
#define ROCK 2                             /* instead of a trit */
#define LEFT 10                            /* the column of the screen with the bank */
#define TOP 3
#define LAST_LEVEL 9841

#define BACK    ATTR(GREY, BLACK)
#define TITLE   ATTR(BLACK, CYAN)
#define WATER   ATTR(LIGHTBLUE, DARKBLUE)
#define WAY     ATTR(BLACK, LIGHTCYAN)
#define LIGHT   ATTR(YELLOW, DARKBLUE)
#define PASSED  ATTR(BLACK, YELLOW)
#define STONE   ATTR(GREY, DARKRED)
#define BOAT    ATTR(WHITE, RED)
#define BRIGHT  ATTR(WHITE, BLACK)

static int level;
static int rows;
static int river[MOST_ROWS][WIDTH];        /* as it was in the beginning */
static int turned[MOST_ROWS];              /* a trit: what is added to the row */
static int lights[MOST_ROWS];              /* the column of the light in the row, or -1 */
static int harbour;
static int needed;                         /* rows to turn on the best way */
static int chosen;
static char note[81];

static int current(int row, int col)
{
    return river[row][col] == ROCK ? ROCK : river[row][col] ^ turned[row];
}

/* --- making a river --- */

/* The fewest rows that have to be turned. best[c]: to arrive in column c of this row. -1 when there is no way. */
static int count_turns(void)
{
    int best[WIDTH];
    for (int c = 0; c < WIDTH; c++) {
        best[c] = c == START ? 0 : 99;
    }
    for (int r = 0; r < rows; r++) {
        int next[WIDTH];
        for (int c = 0; c < WIDTH; c++) {
            next[c] = 99;
        }
        for (int c = 0; c < WIDTH; c++) {
            if (best[c] == 99 || river[r][c] == ROCK || lights[r] >= 0 && lights[r] != c) {
                continue;
            }
            for (int turn = -1; turn <= 1; turn++) {
                int to = c + (river[r][c] ^ turn);
                int cost = best[c] + (turn != 0);
                if (to >= 0 && to < WIDTH && cost < next[to]) {
                    next[to] = cost;
                }
            }
        }
        memcpy(best, next, sizeof(best));
    }
    return best[harbour] == 99 ? -1 : best[harbour];
}

/* The same level is the same river every time. First comes a way by chance with a secret turn in each row; lights stand on it,
   and rocks beside it. So there is always one way at least, and count_turns() finds the best. */
static void make_river(void)
{
    rows = level < 11 ? level + 5 : MOST_ROWS;
    srand(level * 27 + 1);
    do {
        int at = START;
        for (int r = 0; r < rows; r++) {
            int step;
            for (int c = 0; c < WIDTH; c++) {
                river[r][c] = rand() % 9 == 0 ? ROCK : rand() % 3 - 1;
            }
            if (river[r][at] == ROCK) {
                river[r][at] = 0;
            }
            do {
                step = rand() % 3 - 1;
            } while (at + step < 0 || at + step >= WIDTH);
            lights[r] = r % 3 == 2 && r < rows - 1 ? at : -1;
            river[r][at] = step ^ -(rand() % 3 - 1);
            at += step;
            turned[r] = 0;
        }
        harbour = at;
        needed = count_turns();
    } while (needed < 2);
    chosen = 0;
}

/* --- the screen --- */

static int column(int col)
{
    return LEFT + 1 + 3 * col;
}

/* on_way: the boat comes through here as the rows stand now */
static void draw_cell(int row, int col, int on_way)
{
    int t = current(row, col);
    int light = lights[row] == col;
    char text[4];
    int color = t == ROCK ? STONE : light ? on_way ? PASSED : LIGHT : on_way ? WAY : WATER;
    strcpy(text, t == ROCK ? "###" : light ? "* *" : "   ");
    if (t != ROCK) {
        text[1] = t ?? '<' : 'v' : '>';
    }
    con_text(column(col), TOP + row, text, color);
}

static int count_turned(void)
{
    int count = 0;
    for (int r = 0; r < rows; r++) {
        count += turned[r] != 0;
    }
    return count;
}

static void draw(void)
{
    char text[81];
    int at = START;                        /* -1: it does not come this far */
    sprintf(text, " DRIFT  level %d   rows turned %d, needed %d", level, count_turned(), needed);
    con_field(0, 0, con.cols, text, TITLE);
    con_fill(0, 1, con.cols, con.rows - 2, ' ', BACK);
    con_text(column(START), TOP - 1, " B ", BOAT);
    for (int r = 0; r < rows; r++) {
        int next = -1;
        con_put(LEFT, TOP + r, '│', BACK);
        con_put(column(WIDTH), TOP + r, '│', BACK);
        for (int c = 0; c < WIDTH; c++) {
            draw_cell(r, c, c == at);
        }
        if (at >= 0 && current(r, at) != ROCK) {
            next = at + current(r, at);
            next = next >= WIDTH ? -1 : next;
        }
        at = next;
        con_text(LEFT - 6, TOP + r, r == chosen ? "row ►" : "", BRIGHT);
        if (turned[r]) {
            con_text(column(WIDTH) + 2, TOP + r, turned[r] > 0 ? "turned >" : "turned <", BACK);
        }
    }
    con_put(LEFT, TOP + rows, '└', BACK);
    for (int c = 0; c < WIDTH; c++) {
        con_text(column(c), TOP + rows, c == harbour ? " H " : "───", c == harbour ? at == c ? PASSED : LIGHT : BACK);
    }
    con_put(column(WIDTH), TOP + rows, '┘', BACK);
    con_field(0, con.rows - 3, con.cols, note, BRIGHT);
    con_field(0, con.rows - 1, con.cols, " F1 Help  Arrows choose and turn a row  Enter Go  U Undo  N P Level  Esc Leave", TITLE);
    con_cursor(0, 0, CURSOR_HIDDEN);
}

/* The boat goes. Returns 1 when it arrives and has passed every light. */
static int go(void)
{
    int at = START;
    for (int r = 0; r < rows; r++) {
        if (current(r, at) == ROCK) {
            con_text(column(at), TOP + r, "XXX", BOAT);
            sprintf(note, " The boat has run onto a rock in row %d.", r + 1);
            return 0;
        }
        con_text(column(at), TOP + r, " B ", BOAT);
        dos_sleep(100);
        draw_cell(r, at, 1);
        if (lights[r] >= 0 && lights[r] != at) {
            sprintf(note, " The boat has missed the light in row %d.", r + 1);
            return 0;
        }
        at += current(r, at);
        if (at < 0 || at >= WIDTH) {
            sprintf(note, " The boat has run onto the bank in row %d.", r + 1);
            return 0;
        }
    }
    if (at != harbour) {
        strcpy(note, " The boat has come down, but the harbour is somewhere else.");
        return 0;
    }
    con_text(column(at), TOP + rows, " B ", BOAT);
    return 1;
}

static void new_level(int number)
{
    level = number < 1 ? 1 : number > LAST_LEVEL ? LAST_LEVEL : number;
    make_river();
}

static void arrive(void)
{
    int extra = count_turned() - needed;
    if (extra) {
        sprintf(note, " The boat is in the harbour, with %d %s more than needed. Enter: next level", extra, extra == 1 ? "row" : "rows");
    } else {
        strcpy(note, " The boat is in the harbour, and nobody can do it with fewer rows. Enter: next level");
    }
    con_field(0, con.rows - 3, con.cols, note, BRIGHT);
    note[0] = 0;
    if (KEY_CODE(con_key()) == KEY_ENTER) {
        new_level(level + 1);
    }
}

/* Returns 0 at the end. */
static int act(int key)
{
    note[0] = 0;
    switch (KEY_CODE(key)) {
    case KEY_ESC:   return 0;
    case KEY_F1:    tool_helpwindow("DRIFT"); break;
    case KEY_UP:    chosen = (chosen + rows - 1) % rows; break;
    case KEY_DOWN:  chosen = (chosen + 1) % rows; break;
    case KEY_RIGHT: turned[chosen] ^= 1; break;             /* the sum without a carry: T, 0, 1, T ... */
    case KEY_LEFT:  turned[chosen] ^= -1; break;
    case KEY_ENTER:
        if (go()) {
            arrive();
        }
        break;
    case 'U': memset(turned, 0, sizeof(turned)); break;
    case 'N': new_level(level + 1); break;
    case 'P': new_level(level - 1); break;
    }
    return 1;
}

int main(int argc, char **argv)
{
    int first = 1;
    char *end = "";
    if (help_wanted(argc, argv, "DRIFT")) {
        return 0;
    }
    if (argc == 2) {
        first = strtol(argv[1], &end, 10);
    }
    if (argc > 2 || *end || first < 1 || first > LAST_LEVEL) {
        fprintf(stderr, "DRIFT takes the number of a level, 1 to %d. Try HELP DRIFT\n", LAST_LEVEL);
        return 2;
    }
    if (!isatty(0) || !isatty(1)) {
        fprintf(stderr, "DRIFT needs a screen and a keyboard\n");
        return 2;
    }
    con_open();
    new_level(first);
    do {
        dos_coninfo(&con);
        draw();
    } while (act(con_key()));
    con_close();
    return 0;
}
