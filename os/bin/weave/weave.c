/* WEAVE - a loom for trits. Each line follows from the one above: a new trit depends on the sum of three old ones, and the
   sum, -3 to 3, picks one of the seven trits of the rule. WEAVE [rule] */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <conio.h>
#include <tools.h>

#define MOST 243                           /* columns */
#define TRITS 7
#define LAST_RULE 1093                     /* 1111111 */

#define BACK   ATTR(GREY, BLACK)
#define TITLE  ATTR(BLACK, CYAN)
#define HERE   ATTR(BLACK, YELLOW)
#define BRIGHT ATTR(WHITE, BLACK)

static char cloth[MOST];
static int rule;
static int chosen;                         /* a trit of the rule */
static int line;                           /* where the next line goes; at the bottom the cloth moves up */

static int random_rule(void)
{
    return dos_random() % (LAST_RULE + 1);  /* it can be negative */
}

static void start(int by_chance)
{
    con_fill(0, 0, con.cols, con.rows - 2, ' ', BACK);
    memset(cloth, 0, MOST);
    cloth[con.cols / 2] = 1;
    for (int x = 0; by_chance && x < con.cols; x++) {
        cloth[x] = dos_random() % 3 - 1;
        if (cloth[x] < -1) {
            cloth[x] += 3;
        }
    }
    line = 0;
}

static void draw_line(int y)
{
    int *cell = con_cell(0, y);
    for (int x = 0; x < con.cols; x++) {
        *cell++ = cloth[x] ?? '░' + 19683 * ATTR(PINK, BLACK) : ' ' + 19683 * BACK : '█' + 19683 * ATTR(LIGHTCYAN, BLACK);
    }
}

static void next_line(void)
{
    char trits[TRITS];
    int width = con.cols;
    int first = cloth[0];
    int before = cloth[width - 1];         /* the left edge is sewn to the right one */
    int height = con.rows - 2;
    for (int i = 0; i < TRITS; i++) {
        trits[i] = __trit(rule, i);
    }
    if (line == height) {
        con_scroll(0, 0, width, height, 1);
        line--;
    }
    draw_line(line++);
    for (int x = 0; x < width; x++) {
        int here = cloth[x];
        int after = x + 1 < width ? cloth[x + 1] : first;
        cloth[x] = trits[before + here + after + 3];
        before = here;
    }
}

/* The rule, with the sum that each trit answers written over it. */
static void draw_rule(int stopped)
{
    int y = con.rows - 2;
    int x;
    con_field(0, y, con.cols, "", BACK);
    x = con_printf(1, y, BRIGHT, "rule %d   ", rule);
    for (int i = TRITS - 1; i >= 0; i--) {
        x = con_printf(x, y, BACK, "%d:", i - 3);
        con_put(x, y, __trit(rule, i) ?? 'T' : '0' : '1', i == chosen ? HERE : BRIGHT);
        x += 3;
    }
    con_text(x + 2, y, stopped ? "stopped" : "", BRIGHT);
    con_field(0, y + 1, con.cols, " F1 Help  Arrows T 0 1 Rule  Space Another  S R Start  P Stop  Esc Leave", TITLE);
}

static int power(int n)
{
    int p = 1;
    while (n--) {
        p *= 3;
    }
    return p;
}

int main(int argc, char **argv)
{
    int stopped = 0;
    char *end = "";
    if (help_wanted(argc, argv, "WEAVE")) {
        return 0;
    }
    rule = 100;
    if (argc == 2) {
        rule = strtol(argv[1], &end, 10);
    }
    if (argc > 2 || *end || rule < -LAST_RULE || rule > LAST_RULE) {
        fprintf(stderr, "WEAVE takes a rule from -%d to %d. Try HELP WEAVE\n", LAST_RULE, LAST_RULE);
        return 2;
    }
    if (!isatty(0) || !isatty(1)) {
        fprintf(stderr, "WEAVE needs a screen and a keyboard\n");
        return 2;
    }
    con_open();
    con_cursor(0, 0, CURSOR_HIDDEN);
    start(0);
    draw_rule(0);
    for (;;) {
        int key;
        int c;
        int width = con.cols;
        int height = con.rows;
        if (!stopped) {
            next_line();
            dos_sleep(40);
        }
        dos_coninfo(&con);                 /* the window of DESK may have another size now */
        if (con.cols != width || con.rows != height) {
            start(0);
            draw_rule(stopped);
        }
        if (!stopped && !con_keyready()) {
            continue;
        }
        key = con_key();
        c = toupper(KEY_CHAR(key));
        switch (KEY_CODE(key)) {
        case KEY_ESC:   con_close(); return 0;
        case KEY_F1:    tool_helpwindow("WEAVE"); break;
        case KEY_LEFT:  chosen += chosen < TRITS - 1; break;
        case KEY_RIGHT: chosen -= chosen > 0; break;
        case 'S':       start(0); stopped = 0; break;
        case 'R':       start(1); stopped = 0; break;
        case 'P':       stopped = !stopped; break;
        case KEY_SPACE: rule = random_rule(); start(1); stopped = 0; break;
        default:
            if (c == 'T' || c == '0' || c == '1') {
                rule += ((c == 'T' ? -1 : c - '0') - __trit(rule, chosen)) * power(chosen);
            } else if (c == '-') {
                rule = -rule;
            }
        }
        draw_rule(stopped);
    }
}
