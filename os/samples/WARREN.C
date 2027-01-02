/* WARREN.C - a maze, seen from inside.

   Up and Down walk, Left and Right turn. You look for the golden wall. In the
   way hang curtains, red ones of + and blue ones of -. A curtain lets you
   through when you carry the opposite charge, so that both add up to 0. You
   get a charge from a wall that glows: just walk into it. The map shows where
   you have been.

   A gamepad works, too (view Pins of the page). H turns you towards the way,
   Esc ends. WARREN /D walks by itself.

   How it is drawn: for each of 81 strips of the picture a ray goes from cell
   to cell until it meets a wall. The farther the wall, the shorter the strip.
   Places are counted in 729ths of a cell, and the middle of a cell is a whole
   number. >> rounds to the nearest number, so place >> 6 names the cell. */

#include <conio.h>
#include <dos.h>
#include <graph.h>
#include <math.h>
#include <pins.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define MAZES 3
#define MAX   19                       /* cells in a row of the largest maze */
#define ONE   729                       /* one cell */
#define TURN  324                       /* steps in a full turn */
#define RIGHT 81                        /* steps in a right angle */
#define RAYS  81
#define TALL  61                        /* rows above and below the middle */
#define FAR   200000                    /* farther than any wall */
#define BODY  200                       /* room that you need before you */
#define SIDE  150                       /* ... and beside you */

enum { OPEN, STONE, VEIL_PLUS, VEIL_MINUS, WELL_PLUS, WELL_MINUS, EXIT };

/* Four shades of each, from near to far */
#define SHADES(r, g, b) { GR_RGB(r, g, b), \
    GR_RGB((r) - 2, (g) - 2, (b) - 2), \
    GR_RGB((r) - 4, (g) - 4, (b) - 4), \
    GR_RGB((r) - 6, (g) - 6, (b) - 6) }
static const int shades[][4] = {
    SHADES(0, 0, 0), SHADES(-3, -4, -1), SHADES(9, -7, -7), SHADES(-7, -5, 11),
    SHADES(13, 2, 1), SHADES(1, 5, 13), SHADES(13, 9, -7)
};
#define CEILING GR_RGB(-13, -13, -11)
#define GROUND  GR_RGB(-9, -10, -11)

static char maze[MAX][MAX];
static char seen[MAX][MAX];
static int size;
static int number;                      /* of the maze */
static int px, py;                      /* the place, in 729ths of a cell */
static int heading;                     /* 0 east, 81 south, 162 west */
static trit charge;
static int is_out;

static const signed char across[4] = { 1, 0, -1, 0 };   /* four directions */
static const signed char down[4] = { 0, 1, 0, -1 };

static trit sign_of(int kind)
{
    return kind == VEIL_PLUS || kind == WELL_PLUS ? 1
         : kind == VEIL_MINUS || kind == WELL_MINUS ? -1 : 0;
}

static int is_curtain(int kind)
{
    return kind == VEIL_PLUS || kind == VEIL_MINUS;
}

static int is_well(int kind)
{
    return kind == WELL_PLUS || kind == WELL_MINUS;
}

/* --- the way out ------------------------------------------------------- */

/* The steps to the golden wall from each cell with each charge, -1: no way */
static char steps[3][MAX][MAX];
static int queue[3 * MAX * MAX];
static int queued;

static void reach(int q, int x, int y, int n)
{
    int kind = maze[y][x];
    if ((kind == OPEN || is_curtain(kind)) && steps[q + 1][y][x] < 0) {
        steps[q + 1][y][x] = n;
        queue[queued++] = ((q + 1) * MAX + y) * MAX + x;
    }
}

/* Goes backwards from the golden wall */
static void measure_ways(void)
{
    memset(steps, -1, sizeof(steps));
    queued = 0;
    for (int q = -1; q <= 1; q++) {
        reach(q, size - 2, size - 2, 1);
    }
    for (int i = 0; i < queued; i++) {
        int x = queue[i] % MAX;
        int y = queue[i] / MAX % MAX;
        int q = queue[i] / (MAX * MAX) - 1;
        int kind = maze[y][x];
        int n = steps[q + 1][y][x] + 1;
        for (int d = 0; d < 4; d++) {
            int there = maze[y + down[d]][x + across[d]];
            if (kind == OPEN || sign_of(kind) == -q) {
                reach(q, x + across[d], y + down[d], n);
            }
            if (is_well(there) && sign_of(there) == q) {
                for (int before = -1; before <= 1; before++) {
                    reach(before, x, y, n);
                }
            }
        }
    }
}

/* The direction of the next step from a cell */
static int next_step(int x, int y)
{
    int left = steps[charge + 1][y][x];
    for (int d = 0; d < 4; d++) {
        int nx = x + across[d];
        int ny = y + down[d];
        int kind = maze[ny][nx];
        if (kind == EXIT) {
            return d;
        }
        if (is_well(kind) && steps[sign_of(kind) + 1][y][x] == left - 1) {
            return d;
        }
        if ((kind == OPEN || is_curtain(kind) && sign_of(kind) == -charge)
            && steps[charge + 1][ny][nx] == left - 1) {
            return d;
        }
    }
    return 0;
}

/* --- digging ----------------------------------------------------------- */

static int below(int n)
{
    return abs(rand()) % n;
}

static void dig(int x, int y)           /* a random walk that comes back */
{
    int d = below(4);
    int step = below(2) ? 1 : 3;
    maze[y][x] = OPEN;
    for (int i = 0; i < 4; i++) {
        int nx = x + 2 * across[d];
        int ny = y + 2 * down[d];
        if (nx > 0 && ny > 0 && nx < size - 1 && ny < size - 1
            && maze[ny][nx] == STONE) {
            maze[y + down[d]][x + across[d]] = OPEN;
            dig(nx, ny);
        }
        d = (d + step) % 4;
    }
}

/* A wall beside just one open cell, and beside no curtain, begins to glow */
static void place_well(int kind)
{
    for (int tries = 0; tries < 300; tries++) {
        int x = 1 + below(size - 2);
        int y = 1 + below(size - 2);
        int open = 0;
        int curtains = 0;
        for (int d = 0; d < 4; d++) {
            int there = maze[y + down[d]][x + across[d]];
            open += there == OPEN;
            curtains += is_curtain(there);
        }
        if (maze[y][x] == STONE && open == 1 && curtains == 0) {
            maze[y][x] = kind;
            return;
        }
    }
}

/* Digs until a way leads out, through both curtains */
static void dig_maze(void)
{
    charge = 0;
    do {
        int first = below(2);
        int whole;
        int x = 1;
        int y = 1;
        char *hooks[2];
        memset(maze, STONE, sizeof(maze));
        dig(1, 1);
        maze[size - 2][size - 1] = EXIT;
        measure_ways();
        whole = steps[1][1][1];
        for (int n = whole; n > 1; n--) {       /* there is only one way */
            int d = next_step(x, y);
            if (n == whole * 2 / 3) {
                hooks[0] = &maze[y][x];
            }
            if (n == whole / 3) {
                hooks[1] = &maze[y][x];
            }
            x += across[d];
            y += down[d];
        }
        *hooks[0] = first ? VEIL_PLUS : VEIL_MINUS;
        *hooks[1] = first ? VEIL_MINUS : VEIL_PLUS;
        place_well(WELL_PLUS);
        place_well(WELL_MINUS);
        measure_ways();
    } while (steps[1][1][1] < 0);
}

/* --- the picture ------------------------------------------------------- */

static int sine[TURN];                  /* 729 is 1 */
static int slant[RAYS];                 /* how far each ray leans aside */

/* With two pictures, one is seen while the other is drawn. Each remembers
   what it shows in each strip, so only the difference has to be drawn. */
static int is_double;
static int which;
static int highs[2][RAYS];
static int paints[2][RAYS];
static int map_due;                     /* so many pictures have an old map */

static void fill(char *to, int rows, int color)         /* three dots wide */
{
    int two = color * 19683 + color;
    for (; rows > 0; rows--) {
        *(int *)to = two;
        to[2] = color;
        to += GR_WIDTH;
    }
}

static void draw_strip(char *top, int i, int high, int color)
{
    int old = highs[which][i];
    char *middle = top + TALL * GR_WIDTH;
    if (high < old) {
        fill(middle - old * GR_WIDTH, old - high, CEILING);
        fill(middle + (high + 1) * GR_WIDTH, old - high, GROUND);
    }
    if (color != paints[which][i]) {
        fill(middle - high * GR_WIDTH, 2 * high + 1, color);
    } else if (high > old) {
        fill(middle - high * GR_WIDTH, high - old, color);
        fill(middle + (old + 1) * GR_WIDTH, high - old, color);
    }
    highs[which][i] = high;
    paints[which][i] = color;
}

static void draw_view(void)
{
    char *top = gr_address(0, 0);
    int sn = sine[heading];
    int cs = sine[(heading + RIGHT) % TURN];
    int cell_x = px >> 6;
    int cell_y = py >> 6;
    int in_x = px - cell_x * ONE;       /* -364 to 364 */
    int in_y = py - cell_y * ONE;
    for (int i = 0; i < RAYS; i++) {
        int rx = cs - (sn * slant[i] >> 6);
        int ry = sn + (cs * slant[i] >> 6);
        int step_x = rx <=> 0;
        int step_y = ry <=> 0;
        int more_x = rx ? ONE * ONE / (rx * step_x) : FAR;   /* to the next */
        int more_y = ry ? ONE * ONE / (ry * step_y) : FAR;   /* border */
        int far_x;
        int far_y;
        int far;
        int kind;
        int part;
        int shade;
        int high;
        char *at = &maze[cell_y][cell_x];
        int across_wall;
        more_x = more_x > FAR ? FAR : more_x;
        more_y = more_y > FAR ? FAR : more_y;
        far_x = (365 - step_x * in_x) * more_x >> 6;
        far_y = (365 - step_y * in_y) * more_y >> 6;
        step_y *= MAX;
        do {
            if (far_x < far_y) {
                far = far_x;
                far_x += more_x;
                at += step_x;
                across_wall = 0;
            } else {
                far = far_y;
                far_y += more_y;
                at += step_y;
                across_wall = 1;
            }
            kind = *at;
        } while (kind == OPEN);

        /* Where on the wall, from its middle */
        part = across_wall ? px + (rx * far >> 6) : py + (ry * far >> 6);
        part -= (part >> 6) * ONE;
        shade = (far > 1100) + (far > 2600) + across_wall;
        if (is_curtain(kind)) {
            shade += (part >> 4) % 2 != 0;              /* folds */
        } else if (is_well(kind)) {
            shade = abs(part) < 180 ? 0 : 2;
        } else if (abs(part) > 335) {
            shade = 3;                                  /* a joint */
        }
        high = 92 * ONE / (far > 0 ? far : 1);
        draw_strip(top + 3 * i, i, high > TALL ? TALL : high,
                   shades[kind][shade > 3 ? 3 : shade]);
    }
}

static void draw_map(void)
{
    static const char *const carried[] = {
        "You carry -", "You carry no charge", "You carry +"
    };
    int dots = 38 / size;
    gr_fill(0, 2 * TALL + 1, GR_WIDTH, GR_HEIGHT - 2 * TALL - 1, GR_BLACK);
    for (int y = 0; y < size; y++) {
        for (int x = 0; x < size; x++) {
            if (seen[y][x]) {
                gr_fill(4 + x * dots, 124 + y * dots, dots, dots,
                        maze[y][x] == OPEN ? GR_RGB(4, 4, 4)
                                           : shades[maze[y][x]][0]);
            }
        }
    }
    gr_fill(4 + (px >> 6) * dots, 124 + (py >> 6) * dots, dots, dots,
            GR_GREEN);
    gr_disc(62, 142, 12, charge > 0 ? shades[VEIL_PLUS][0] : charge < 0
                         ? shades[VEIL_MINUS][0] : GR_RGB(-8, -8, -8));
    if (charge) {
        gr_fill(56, 141, 13, 3, GR_WHITE);
    }
    if (charge > 0) {
        gr_fill(61, 136, 3, 13, GR_WHITE);
    }
    gr_text(84, 134, carried[charge + 1], GR_WHITE);
    gr_text(84, 146, "Maze", GR_GREY);
    gr_char(84 + 5 * GR_CELLW, 146, '1' + number, GR_GREY);
}

static void draw_all(void)
{
    if (map_due > 0) {
        draw_map();
        map_due--;
    }
    draw_view();
    gr_show();
    if (is_double) {
        which = !which;
    }
}

/* --- walking ----------------------------------------------------------- */

static void note(int hertz)             /* short, and it fades by itself */
{
    dos_voice(1, hertz, 0, 11);
    dos_envelope(1, 0tTTTTTTTTTTTTTTTT, 0);
}

static int is_free(int x, int y)
{
    int kind = maze[y >> 6][x >> 6];
    return kind == OPEN || is_curtain(kind) && sign_of(kind) == -charge;
}

/* You have walked into something */
static void touch(int x, int y)
{
    int kind = maze[y >> 6][x >> 6];
    is_out = is_out || kind == EXIT;
    if (is_well(kind) && charge != sign_of(kind)) {
        charge = sign_of(kind);
        note(charge > 0 ? 880 : 440);
        map_due = 1 + is_double;
    }
}

/* -> 0 when something is in the way. One of the two is mostly blocked at a
   slant, and then you slide along the wall. */
static int walk(int dx, int dy)
{
    int x = px;
    int y = py;
    int front = px + dx + (dx <=> 0) * BODY;
    if (dx) {
        if (is_free(front, py - SIDE) && is_free(front, py + SIDE)) {
            px += dx;
        } else {
            touch(front, py);
        }
    }
    front = py + dy + (dy <=> 0) * BODY;
    if (dy) {
        if (is_free(px - SIDE, front) && is_free(px + SIDE, front)) {
            py += dy;
        } else {
            touch(px, front);
        }
    }
    return px != x || py != y;
}

/* What you see around you goes on the map */
static void look_around(void)
{
    static int last;
    int x = px >> 6;
    int y = py >> 6;
    if (last != (number * MAX + y) * MAX + x + 1) {
        last = (number * MAX + y) * MAX + x + 1;
        for (int row = y - 1; row <= y + 1; row++) {
            for (int col = x - 1; col <= x + 1; col++) {
                seen[row][col] = 1;
            }
        }
        map_due = 1 + is_double;
    }
}

static int at_most(int value, int limit)
{
    return value > limit ? limit : value < -limit ? -limit : value;
}

static int aim = -1;                    /* the demo: a direction, or -1 */
static int aim_x, aim_y;

/* The demo goes from the middle of a cell to the middle of the next one */
static void walk_alone(int stride, int turn)
{
    if (aim < 0) {
        int x = px >> 6;
        int y = py >> 6;
        if (px != x * ONE || py != y * ONE) {
            walk(at_most(x * ONE - px, stride), at_most(y * ONE - py, stride));
            return;
        }
        aim = next_step(x, y);
        aim_x = px + across[aim] * ONE;
        aim_y = py + down[aim] * ONE;
    }
    if (heading != aim * RIGHT) {
        int rest = (aim * RIGHT - heading + TURN) % TURN;
        rest = rest > TURN / 2 ? rest - TURN : rest;
        heading = (heading + at_most(rest, turn) + TURN) % TURN;
        return;
    }
    if (!walk(at_most(aim_x - px, stride), at_most(aim_y - py, stride))
        || px == aim_x && py == aim_y) {
        aim = -1;
    }
}

static int pictures;
static int time_used;

/* -> 1: out of the maze, 0: Esc */
static int play_maze(int demo)
{
    int before;
    memset(seen, 0, sizeof(seen));
    dig_maze();
    px = py = ONE;
    heading = next_step(1, 1) * RIGHT;
    aim = -1;
    is_out = 0;
    before = dos_millis();
    while (!is_out) {
        int now;
        int ms;
        look_around();
        draw_all();
        pictures++;
        now = dos_millis();
        ms = now - before;
        before = now;
        time_used += ms;
        ms = ms > 100 ? 100 : ms;
        if (demo) {
            walk_alone(3 * ms, ms / 2);
        } else {
            int turn = dos_held(KEY_RIGHT) - dos_held(KEY_LEFT);
            int ahead = dos_held(KEY_UP) - dos_held(KEY_DOWN);
            if (turn == 0) {
                turn = pin_read(PIN_B(0));
            }
            if (ahead == 0) {
                ahead = -pin_read(PIN_B(1));
            }
            heading = (heading + turn * ms / 6 + TURN) % TURN;
            ahead *= 2 * ms;
            walk(ahead * sine[(heading + RIGHT) % TURN] >> 6,
                 ahead * sine[heading] >> 6);
        }
        while (con_keyready()) {
            int key = con_getch();
            if (key == 27) {
                return 0;
            }
            if (key == 'h' || key == 'H') {
                heading = next_step(px >> 6, py >> 6) * RIGHT;
            }
        }
    }
    note(1047);
    dos_sleep(500);
    return 1;
}

int main(int argc, char **argv)
{
    int demo = argc > 1 && !stricmp(argv[1], "/D");

    if (gr_open() < 0) {
        puts("Another program has the graphics. End it first.");
        return 1;
    }
    is_double = gr_double(1);
    srand(dos_random());
    for (int i = 0; i < TURN; i++) {
        sine[i] = (int)(ONE * sin(i * 6.2831853 / TURN));
    }
    for (int i = 0; i < RAYS; i++) {
        slant[i] = 12 * (i - RAYS / 2);
        highs[0][i] = highs[1][i] = TALL;
        paints[0][i] = paints[1][i] = GR_NONE;
    }
    for (number = 0; number < MAZES; number++) {
        size = 11 + 4 * number;
        if (!play_maze(demo)) {
            break;
        }
    }
    gr_double(0);
    gr_close();
    printf("You are out of %d of %d mazes.\n", number, MAZES);
    if (time_used >= 1000) {
        printf("%d pictures a second.\n", pictures / (time_used / 1000));
    }
    return 0;
}
