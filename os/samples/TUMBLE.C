/* TUMBLE.C - a lighthouse that sometimes stands on its head.

   Pip lights the lamps in it. The left and right arrows walk. Up makes the
   ceiling the floor, and Down puts it back, but only while Pip stands on
   something. In the mist nothing pulls at all: there the four arrows float.
   So gravity is a trit: + down, - up, 0 in the mist.

   Light all lamps, then the door opens. Thorns hurt: the room begins anew.
   A gamepad works, too (view Pins of the page). R begins the room again,
   Esc ends. TUMBLE /D shows how it can be done. */

#include <conio.h>
#include <dos.h>
#include <graph.h>
#include <pins.h>
#include <stdio.h>
#include <string.h>

#define COLS 27                         /* 27 x 18 tiles of 9 x 9 dots */
#define ROWS 18
#define TILE 9
#define WIDE 6                          /* the size of Pip */
#define TALL 8
#define FEW  3                          /* places are counted in thirds of a dot */

/* # wall  * lamp  x thorns  ~ mist  D door  P Pip */
const char *const rooms[][ROWS] = {
    {
        "###########################",
        "#                         #",
        "#                         #",
        "#            *            #",
        "#        #########        #",
        "#                         #",
        "#                         #",
        "#                         #",
        "#                         #",
        "#                         #",
        "#   *                     #",
        "######               ######",
        "#                         #",
        "#                         #",
        "#                         #",
        "#                         #",
        "#  P                   D  #",
        "###########################"
    }, {
        "###########################",
        "#      #           #      #",
        "#      #           #      #",
        "#  *   #           #   *  #",
        "#####  #   #####   #  #####",
        "#          #   #          #",
        "#          #   #          #",
        "#          # * #          #",
        "#   ########   ########   #",
        "#                         #",
        "#                         #",
        "#          #   #          #",
        "#xxx       #   #       xxx#",
        "#######    #   #    #######",
        "#          #   #          #",
        "#          #   #          #",
        "#  P       #   #       D  #",
        "###########################"
    }, {
        "###########################",
        "#             x           #",
        "#             x           #",
        "#    *        #        *  #",
        "#  ######     #     ##### #",
        "#             #           #",
        "#~~~~~        #           #",
        "#~~~~~        #      xxxxx#",
        "#~~~~~   #    #     #######",
        "#~~~~~   #    #           #",
        "#~~~~~   #                #",
        "#~~~~~   #                #",
        "#~~~~~   #    #    ~~~~~~~#",
        "#~~~~~   #    #    ~~~~~~~#",
        "#######  #    #    ~~~~~~~#",
        "#        #    #    ~~~~~~~#",
        "#  P     #  * #    ~~~~ D #",
        "###########################"
    }, {
        "###########################",
        "#   xxxx         xxxx     #",
        "#                         #",
        "#                         #",
        "# *                     * #",
        "####   #####   #####   ####",
        "#        x       x        #",
        "#                         #",
        "#                         #",
        "#           ~~~           #",
        "#    ####   ~~~   ####    #",
        "#    #      ~~~      #    #",
        "#    #  *   ~~~   D  #    #",
        "#    #################    #",
        "#                         #",
        "#                         #",
        "# P      xxx   xxx        #",
        "###########################"
    }, {
        "###########################",
        "#      #    xxx    #      #",
        "#  *   #           #   *  #",
        "#      #           #      #",
        "####   #   #   #   #   ####",
        "#          #   #          #",
        "#          # * #          #",
        "#   x      #####      x   #",
        "#   #                 #   #",
        "#   #  ~~~~~~~~~~~~~  #   #",
        "#   #  ~~x~~~~~~~x~~  #   #",
        "#   #  ~~~~~~x~~~~~~  #   #",
        "#   ####  #######  ####   #",
        "#      #  #     #  #      #",
        "#      #  #     #  #      #",
        "#         #  D  #         #",
        "#  P   x             x    #",
        "###########################"
    }
};
#define ROOMS ((int)(sizeof(rooms) / sizeof(rooms[0])))

/* A letter is what the arrows do, the number behind it for how many times six
   frames: L R U D, two letters are two arrows, . is none. Found by
   tools/tumble/solve.mjs, which plays by the same rules. */
#include "TUMBLE.H"

/* Pictures of nine rows; a trit is a dot. */
#define EMPTY GR_BLACK
#define STONE GR_RGB(-6, -8, -4)
#define JOINT GR_RGB(-10, -11, -9)
#define MIST  GR_RGB(-9, -5, -1)
#define LIGHT GR_RGB(13, 9, -7)

static const char wall[TILE] = {
    0t111T11111, 0t111T11111, 0t111T11111, 0tTTTTTTTTT, 0t11111T111,
    0t11111T111, 0t11111T111, 0t11111T111, 0tTTTTTTTTT
};
static const char lamp[TILE] = {
    0t000010000, 0t000111000, 0t001111100, 0t0011T1100, 0t001111100,
    0t000111000, 0t000TTT000, 0t000TTT000, 0t000000000
};
static const char thorns[TILE] = {
    0t000000000, 0t100010001, 0t010010010, 0t011010110, 0t001111100,
    0t111111111, 0t001111100, 0t011010110, 0t100010001
};
static const char mist[TILE] = {
    0t000000000, 0t001000000, 0t000000000, 0t000000010, 0t000000000,
    0t010000000, 0t000000000, 0t000010000, 0t000000000
};
static const char door[TILE] = {
    0t001111100, 0t011111110, 0t011TTT110, 0t011TTT110, 0t011TTT110,
    0t011TTT110, 0t0111TT110, 0t011TTT110, 0t011TTT110
};
/* Pip, six dots wide: the cap, a face, a coat, two feet */
static const char pip[TALL] = {
    0t011110, 0t111111, 0t0T11T0, 0t011110, 0tTTTTTT, 0tTTTTTT, 0t0TTTT0, 0t010010
};
static const char tumbled[TALL] = {
    0t010010, 0t0TTTT0, 0tTTTTTT, 0tTTTTTT, 0t011110, 0t0T11T0, 0t111111, 0t011110
};

static char room[ROWS][COLS];
static int number;                      /* of the room */
static int x, y;                        /* the left upper corner of Pip, in thirds of a dot */
static int speed;                       /* up or down */
static trit gravity;
static int lamps;                       /* still dark */

/* --- the rules --------------------------------------------------------- */

static int tile_at(int px, int py)
{
    return room[py / TILE][px / TILE];
}

static int is_blocked(int at_x, int at_y)
{
    int l = at_x / FEW;
    int t = at_y / FEW;
    int r = l + WIDE - 1;
    int b = t + TALL - 1;
    return tile_at(l, t) == '#' || tile_at(r, t) == '#' || tile_at(l, b) == '#' || tile_at(r, b) == '#';
}

/* Goes as far as there is room. -> 0 when something is in the way */
static int go(int across, int down)
{
    int dx = across <=> 0;
    int dy = down <=> 0;
    for (int n = across ? across * dx : down * dy; n > 0; n--) {
        if (is_blocked(x + dx, y + dy)) {
            return 0;
        }
        x += dx;
        y += dy;
    }
    return 1;
}

/* One frame. across, down: what the arrows say. */
static void move(int across, int down)
{
    int here = tile_at(x / FEW + WIDE / 2, y / FEW + TALL / 2);
    if (here == '~') {
        speed = 0;
        go(3 * across, 0);
        go(0, 3 * down);
        return;
    }
    if (down && down != gravity && is_blocked(x, y + gravity)) {
        gravity = down;
    }
    go(4 * across, 0);
    speed += gravity;
    speed = speed > 9 ? 9 : speed < -9 ? -9 : speed;
    if (!go(0, speed)) {
        speed = 0;
    }
}

/* --- the picture ------------------------------------------------------- */

static void draw_tile(int col, int row)
{
    int px = col * TILE;
    int py = row * TILE;
    switch (room[row][col]) {
    case '#': gr_sprite(px, py, TILE, TILE, wall, STONE, EMPTY, JOINT); break;
    case '*': gr_sprite(px, py, TILE, TILE, lamp, GR_RGB(-3, -3, -3), EMPTY, STONE); break;
    case '+': gr_sprite(px, py, TILE, TILE, lamp, LIGHT, EMPTY, GR_RGB(5, 0, -9)); break;
    case 'x': gr_sprite(px, py, TILE, TILE, thorns, GR_RGB(4, -9, -7), EMPTY, EMPTY); break;
    case '~': gr_sprite(px, py, TILE, TILE, mist, MIST, GR_RGB(-12, -10, -8), EMPTY); break;
    case 'D': gr_sprite(px, py, TILE, TILE, door, GR_RGB(-1, -5, -9), EMPTY, lamps ? JOINT : LIGHT); break;
    default:  gr_fill(px, py, TILE, TILE, EMPTY); break;
    }
}

static void draw_around(int px, int py)         /* the tiles behind Pip */
{
    for (int row = py / TILE; row <= (py + TALL - 1) / TILE; row++) {
        for (int col = px / TILE; col <= (px + WIDE - 1) / TILE; col++) {
            draw_tile(col, row);
        }
    }
}

static void draw_pip(void)
{
    gr_sprite(x / FEW, y / FEW, WIDE, TALL, gravity > 0 ? pip : tumbled, LIGHT, GR_NONE, GR_RGB(2, -7, 9));
}

static void enter_room(void)
{
    lamps = 0;
    gravity = 1;
    speed = 0;
    for (int row = 0; row < ROWS; row++) {
        for (int col = 0; col < COLS; col++) {
            int c = rooms[number][row][col];
            if (c == 'P') {
                x = (col * TILE + 1) * FEW;
                y = (row * TILE + 1) * FEW;
                c = ' ';
            }
            lamps += c == '*';
            room[row][col] = c;
        }
    }
    for (int row = 0; row < ROWS; row++) {
        for (int col = 0; col < COLS; col++) {
            draw_tile(col, row);
        }
    }
    draw_pip();
}

static void note(int hertz, int steps)          /* short, and it fades by itself */
{
    dos_voice(1, hertz, 0, 11);
    dos_envelope(1, 0tTTTTTTTTTTTTTTTT, steps);
}

/* --- playing ----------------------------------------------------------- */

static const char *script;              /* the demo, or NULL */
static int script_left;
static int script_across, script_down;

/* What the arrows do in this frame */
static void ask(int *across, int *down)
{
    if (script) {
        if (script_left == 0 && *script) {
            script_across = script_down = 0;
            for (; *script > '9' || *script == '.'; script++) {
                script_across += (*script == 'R') - (*script == 'L');
                script_down += (*script == 'D') - (*script == 'U');
            }
            for (; *script >= '0' && *script <= '9'; script++) {
                script_left = 10 * script_left + *script - '0';
            }
            script_left *= 6;
        }
        if (script_left > 0) {
            script_left--;
        } else {
            script_across = script_down = 0;
        }
        *across = script_across;
        *down = script_down;
        return;
    }
    *across = dos_held(KEY_RIGHT) - dos_held(KEY_LEFT);
    *down = dos_held(KEY_DOWN) - dos_held(KEY_UP);
    if (*across == 0) {
        *across = pin_read(PIN_B(0));
    }
    if (*down == 0) {
        *down = pin_read(PIN_B(1));
    }
}

/* -> 1: through the door, 0: Esc */
static int play_room(void)
{
    enter_room();
    script_left = 0;
    for (;;) {
        int before_x = x / FEW;
        int before_y = y / FEW;
        int before = gravity;
        int across;
        int down;
        int col;
        int row;
        ask(&across, &down);
        move(across, down);
        gr_waitframe();
        if (x / FEW != before_x || y / FEW != before_y || gravity != before) {
            draw_around(before_x, before_y);
            draw_pip();
        }
        if (gravity != before) {
            note(gravity > 0 ? 262 : 392, -2);
        }
        col = (x / FEW + WIDE / 2) / TILE;
        row = (y / FEW + TALL / 2) / TILE;
        switch (room[row][col]) {
        case '*':
            room[row][col] = '+';
            draw_tile(col, row);
            draw_pip();
            lamps--;
            note(lamps ? 659 : 880, 0);
            if (lamps == 0) {                   /* the door opens */
                for (int i = 0; i < ROWS * COLS; i++) {
                    if (room[i / COLS][i % COLS] == 'D') {
                        draw_tile(i % COLS, i / COLS);
                    }
                }
            }
            break;
        case 'x':
            note(98, 0);
            dos_sleep(400);
            if (script) {
                return 0;
            }
            enter_room();
            break;
        case 'D':
            if (lamps == 0) {
                note(1047, 0);
                dos_sleep(500);
                return 1;
            }
            break;
        }
        while (con_keyready()) {
            int key = con_getch();
            if (key == 27) {
                return 0;
            }
            if (key == 'r' || key == 'R') {
                enter_room();
            }
        }
    }
}

int main(int argc, char **argv)
{
    int demo = argc > 1 && (strcmp(argv[1], "/D") == 0 || strcmp(argv[1], "/d") == 0);

    if (gr_open() < 0) {
        puts("Another program has the graphics. End it first.");
        return 1;
    }
    for (number = 0; number < ROOMS; number++) {
        script = demo ? ways[number] : NULL;
        if (!play_room()) {
            break;
        }
    }
    gr_close();
    printf("Pip has lit %d of %d rooms.\n", number, ROOMS);
    return 0;
}
