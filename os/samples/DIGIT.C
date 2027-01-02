/* DIGIT.C - draw a digit, and the machine says which one it is.

   It has never been told what a 3 looks like. It has 54 units that look at
   the whole drawing, 18 by 18 places, and each place counts for a unit (+1),
   against it (-1), or not at all (0). On the right you see these weights:
   yellow for, blue against. A yellow frame lights up when a unit has found
   what it looks for, a blue one when it has found the opposite. Ten sums of
   what the units say are the bars; the longest one wins.

   Nothing is multiplied. A drawing is 18 words of trits, and so are the
   weights of a unit. __dot(a, b) adds, subtracts or leaves out 18 places in
   one instruction. The weights are in DIGITNET.H.

   Draw with the left button. The right one or C clears, Esc ends. */

#include <conio.h>
#include <dos.h>
#include <graph.h>
#include <stdio.h>
#include <string.h>
#include "DIGITNET.H"

#define PAD   81                        /* where you draw: 81 x 81 pixels */
#define LEFT  6
#define TOP   14
#define BASE  142                       /* where the bars begin */

#define PAPER GR_RGB(-11, -11, -9)
#define FOR   GR_YELLOW
#define AGAINST GR_RGB(-10, -2, 13)
#define QUIET GR_RGB(-8, -8, -8)

char pad[PAD][PAD];                     /* 1: ink */
int  seen[18];                          /* the drawing for the net: a word is a row, + ink, - paper, 0 between */
trit says[UNITS];
int  score[10];

/* Moves the drawing to the middle, makes its longer side 16 places long, and
   looks three times in both directions for each place. 0: there is nothing. */
int look(void)
{
    static char count[18][18];
    int x1 = PAD, x2 = -1, y1 = PAD, y2 = -1;
    int side, x, y, i, k;

    for (y = 0; y < PAD; y++) {
        for (x = 0; x < PAD; x++) {
            if (pad[y][x]) {
                if (x < x1) { x1 = x; }
                if (x > x2) { x2 = x; }
                if (y < y1) { y1 = y; }
                if (y > y2) { y2 = y; }
            }
        }
    }
    if (x2 < 0) {
        return 0;
    }
    side = (x2 - x1 > y2 - y1 ? x2 - x1 : y2 - y1) + 1;
    memset(count, 0, sizeof(count));
    for (i = 0; i < 54; i++) {
        y = ((y1 + y2) * 48 + (2 * i - 53) * side) / 96;
        if (y < 0 || y >= PAD) {
            continue;
        }
        for (k = 0; k < 54; k++) {
            x = ((x1 + x2) * 48 + (2 * k - 53) * side) / 96;
            if (x >= 0 && x < PAD && pad[y][x]) {
                count[i / 3][k / 3]++;
            }
        }
    }
    for (y = 0; y < 18; y++) {
        seen[y] = 0;
        for (x = 17; x >= 0; x--) {     /* the leftmost place is the lowest trit */
            seen[y] = 3 * seen[y] + (count[y][x] >= 6 ? 1 : count[y][x] <= 2 ? -1 : 0);
        }
    }
    return 1;
}

/* The whole net. Returns the digit. */
int think(void)
{
    int words[UNITS / 18];
    int best = 0;
    int u, d, i, sum;

    for (u = 0; u < UNITS; u++) {
        sum = unit_start[u];
        for (i = 0; i < 18; i++) {
            sum += __dot(seen[i], first[u][i]);
        }
        says[u] = sum >= THRESHOLD ? 1 : sum <= -THRESHOLD ? -1 : 0;
    }
    for (i = 0; i < UNITS / 18; i++) {
        words[i] = 0;
        for (u = 17; u >= 0; u--) {
            words[i] = 3 * words[i] + says[18 * i + u];
        }
    }
    for (d = 0; d < 10; d++) {
        score[d] = digit_start[d];
        for (i = 0; i < UNITS / 18; i++) {
            score[d] += __dot(words[i], second[d][i]);
        }
        if (score[d] > score[best]) {
            best = d;
        }
    }
    return best;
}

/* The weights of a unit are a picture: a word is a row of 18 dots. */
void show_unit(int u)
{
    int x = 101 + 20 * (u % 7);
    int y = 1 + 20 * (u / 7);

    gr_box(x, y, 20, 20, says[u] > 0 ? FOR : says[u] < 0 ? AGAINST : QUIET);
}

void show_net(void)
{
    for (int u = 0; u < UNITS; u++) {
        gr_sprite(102 + 20 * (u % 7), 2 + 20 * (u / 7), 18, 18, (char *)first[u], FOR, GR_BLACK, AGAINST);
        show_unit(u);
    }
}

void show_answer(int best)              /* -1: none */
{
    char text[2];

    text[1] = 0;
    gr_fill(LEFT, 99, 92, 53, GR_BLACK);
    for (int d = 0; d < 10; d++) {
        int x = LEFT + 1 + 8 * d;
        int length = best < 0 ? 0 : (score[d] + 40) / 2;
        text[0] = '0' + d;
        if (length > 0) {
            gr_fill(x, BASE - length, 6, length, d == best ? FOR : GR_GREY);
        }
        gr_text(x, BASE + 2, text, d == best ? FOR : GR_GREY);
    }
}

void clear_pad(void)
{
    memset(pad, 0, sizeof(pad));
    memset(says, 0, sizeof(says));
    gr_fill(LEFT, TOP, PAD, PAD, PAPER);
    show_net();
    show_answer(-1);
}

void dab(int x, int y)                  /* a round brush, 5 across */
{
    for (int dy = -2; dy <= 2; dy++) {
        for (int dx = -2; dx <= 2; dx++) {
            if (dx * dx + dy * dy < 7 && x + dx >= 0 && x + dx < PAD && y + dy >= 0 && y + dy < PAD) {
                pad[y + dy][x + dx] = 1;
                gr_pixel(LEFT + x + dx, TOP + y + dy, GR_WHITE);
            }
        }
    }
}

/* The mouse jumps when it is fast, so fill the way between two places. */
void stroke(int x1, int y1, int x2, int y2)
{
    int dx = x2 - x1;
    int dy = y2 - y1;
    int steps = (dx < 0 ? -dx : dx) > (dy < 0 ? -dy : dy) ? (dx < 0 ? -dx : dx) : (dy < 0 ? -dy : dy);

    for (int i = 0; i <= steps; i++) {
        dab(x1 + (steps ? dx * i / steps : 0), y1 + (steps ? dy * i / steps : 0));
    }
}

int main(void)
{
    struct mouse now;
    int x = 0, y = 0;
    int down = 0;                       /* was the button down the last time? */
    int changed = 0;
    int answer = -1;

    if (gr_open() < 0) {
        puts("Another program has the graphics. End it first.");
        return 1;
    }
    gr_text(LEFT, 3, "Draw a digit", GR_WHITE);
    gr_box(LEFT - 1, TOP - 1, PAD + 2, PAD + 2, GR_GREY);
    clear_pad();
    for (;;) {
        dos_mouse(&now);
        now.px -= LEFT;
        now.py -= TOP;
        if (now.buttons == 1) {
            stroke(down ? x : now.px, down ? y : now.py, now.px, now.py);
            changed = 1;
        } else if (now.buttons == 3) {
            clear_pad();
            answer = -1;
        } else if (changed) {           /* the button was let go: think */
            changed = 0;
            if (look()) {
                answer = think();
                for (int u = 0; u < UNITS; u++) {
                    show_unit(u);
                }
                show_answer(answer);
            }
        }
        down = now.buttons == 1;
        x = now.px;
        y = now.py;
        if (con_keyready()) {
            switch (con_getch()) {
            case 'c': case 'C':
                clear_pad();
                answer = -1;
                break;
            case 27:
                gr_close();
                if (answer >= 0) {
                    printf("The last drawing looked like a %d.\n", answer);
                }
                return 0;
            }
        }
        dos_sleep(10);
    }
}
