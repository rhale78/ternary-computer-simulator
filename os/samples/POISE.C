/* POISE.C - a game with a pair of scales, for two computers.

   A stone lies in the left pan, and nobody knows what it weighs: 1 to 40.
   There are four weights: 1, 3, 9 and 27. Each of them is in the left pan,
   beside the scales, or in the right pan. So each is a trit, and the four
   together are a number. The players take turns. A move puts one weight
   somewhere else, and nobody may make a position that was there before.
   Who brings the scales into balance wins.

   After each move the scales tell both of you which side is heavier, so a
   good move finds out something, and a better one does not tell too much.

   POISE        against this computer
   POISE /2     two people at this keyboard
   POISE /W     waits for somebody on the network, who types
   POISE 1      the number or the name of the computer that waits

   The keys 1 2 3 4 take a weight, an arrow puts it: left, right, or down for
   beside the scales. Esc ends. */

#include <conio.h>
#include <dos.h>
#include <graph.h>
#include <net.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define WEIGHTS 4
#define MOST 40                         /* all four in the right pan */
#define PORT 27

enum players { MACHINE, PEOPLE, NETWORK };

static const int weight[WEIGHTS] = { 1, 3, 9, 27 };

int stone;                              /* what it weighs, 0 while that is not known */
int places[WEIGHTS];                    /* -1 left, 0 beside the scales, 1 right */
int moves;                              /* so many were made */
int mine;                               /* 1 while the keyboard has the move */
int over;                               /* 1 when the game has ended and waits for a key */
static char seen[2 * MOST + 1];         /* the positions that were there */
static int low = 1;                     /* what the scales have told: the stone weighs low to high */
static int high = MOST;
static enum players other;              /* who plays against us */
static int first = 1;                   /* 1: we make the first move */
static int hand;                        /* the weight that the next arrow moves */
static const char *say = "";

/* --- the rules --------------------------------------------------------- */

/* What the weights outweigh. Left counts against, so this is a number in
   balanced ternary whose trits are the places. */
static int value(void)
{
    int sum = 0;
    for (int i = WEIGHTS - 1; i >= 0; i--) {
        sum = 3 * sum + places[i];
    }
    return sum;
}

static int is_allowed(int which, int place)
{
    return place != places[which] && !seen[value() + (place - places[which]) * weight[which] + MOST];
}

static int can_move(void)
{
    for (int i = 0; i < WEIGHTS; i++) {
        for (int place = -1; place <= 1; place++) {
            if (is_allowed(i, place)) {
                return 1;
            }
        }
    }
    return 0;
}

/* -> 1: the scales are in balance */
static int move(int which, int place)
{
    int now;
    places[which] = place;
    now = value();
    seen[now + MOST] = 1;
    moves++;
    switch (stone <=> now) {            /* the scales compare as the processor does: three answers */
    case 1:
        low = now + 1 > low ? now + 1 : low;
        break;
    case -1:
        high = now - 1 < high ? now - 1 : high;
        break;
    }
    return now == stone;
}

/* Whose turn: 1 ours, 0 the other one's */
static int is_our_turn(void)
{
    return (moves % 2 == 0) == first;
}

/* --- the picture ------------------------------------------------------- */

#define NIGHT GR_RGB(-11, -11, -8)
#define BRASS GR_RGB(8, 4, -6)
#define DARK  GR_RGB(0, -3, -10)
#define ROCK  GR_RGB(1, 1, 2)
#define PALE  GR_RGB(9, 9, 6)
#define GLOW  GR_RGB(13, 11, 0)

static const char width[WEIGHTS] = { 10, 12, 14, 18 };
static const char tall[WEIGHTS] = { 10, 13, 17, 21 };

static void draw_weight(int i, int x, int floor)
{
    char text[4];
    int y = floor - tall[i];
    gr_fill(x, y, width[i], tall[i], i == hand && mine ? GLOW : BRASS);
    gr_box(x, y, width[i], tall[i], DARK);
    gr_hline(x + width[i] / 2 - 2, y - 1, 4, DARK);
    itoa(weight[i], text, 10);
    gr_text(x + (width[i] - 6 * strlen(text) + 1) / 2, y + tall[i] / 2 - 3, text, GR_BLACK);
}

/* A pan on its two cords. side: -1 left, 1 right */
static void draw_pan(int side, int y)
{
    int middle = 121 + 66 * side;
    int x = middle - 44;
    gr_line(middle, y - 38, middle - 44, y, PALE);
    gr_line(middle, y - 38, middle + 44, y, PALE);
    gr_fill(middle - 46, y, 92, 3, BRASS);
    if (side < 0) {
        gr_disc(x + 11, y - 11, 10, ROCK);
        gr_text(x + 9, y - 14, "?", GR_BLACK);
        x += 24;
    }
    for (int i = 0; i < WEIGHTS; i++) {
        if (places[i] == side) {
            draw_weight(i, x, y);
            x += width[i] + 2;
        }
    }
}

static void draw(void)
{
    char line[42];
    int tilt = stone <=> value();       /* + the stone is heavier */
    int x = 86;
    gr_clear(NIGHT);
    sprintf(line, "POISE   move %d", moves + 1);
    gr_text(4, 3, line, PALE);
    if (low == high) {
        sprintf(line, "stone: %d", low);
    } else {
        sprintf(line, "stone: %d to %d", low, high);
    }
    gr_text(150, 3, line, PALE);
    gr_fill(119, 32, 5, 82, BRASS);
    gr_fill(99, 114, 45, 4, BRASS);
    for (int i = -1; i <= 1; i++) {
        gr_line(55, 30 + 8 * tilt + i, 187, 30 - 8 * tilt + i, BRASS);
    }
    gr_disc(121, 30, 4, GLOW);
    draw_pan(-1, 68 + 8 * tilt);
    draw_pan(1, 68 - 8 * tilt);
    for (int i = 0; i < WEIGHTS; i++) {
        if (places[i] == 0) {
            draw_weight(i, x, 142);
        }
        x += width[i] + 6;
    }
    gr_text((GR_WIDTH - 6 * strlen(say)) / 2, 150, say, GLOW);
}

/* --- the network ------------------------------------------------------- */

/* One message is enough, and both sides say it again and again: how many
   moves there were, and the last one. So it does no harm when one gets lost,
   and a message also says "I am still here". Nobody confirms anything: the
   next move does. */
enum fields { MARK, GAME, MOVES, WHICH, PLACE, STONE, LEAVES, LENGTH };
#define POISE_MARK 1987
#define AGAIN 400                       /* milliseconds */
#define PATIENCE 12000

static int handle;
static int partner;                     /* station; 0 until the first one comes */
static int game;                        /* a number that both put into each message of this game */
static int last_which;
static int last_place;
static int said;                        /* when we have said it, */
static int heard;                       /* and when the other one has */
static struct netmsg m;

static void tell(int leaves)
{
    m.station = partner;
    m.port = PORT;
    m.length = LENGTH;
    m.data[MARK] = POISE_MARK;
    m.data[GAME] = game;
    m.data[MOVES] = moves;
    m.data[WHICH] = last_which;
    m.data[PLACE] = last_place;
    m.data[STONE] = stone;
    m.data[LEAVES] = leaves;
    dos_netsend(handle, &m);
    said = dos_millis();
}

/* Waits a moment for a message. -> 1: there is one of this game, and m has it */
static int listen(void)
{
    if (dos_millis() - said >= AGAIN) {
        tell(0);
    }
    if (dos_netrecv(handle, &m, 30) <= 0 || m.length != LENGTH || m.data[MARK] != POISE_MARK) {
        return 0;
    }
    if (m.station != partner || game && m.data[GAME] != game) {
        return 0;
    }
    heard = dos_millis();
    return 1;
}

/* The one who waits chooses the stone. -> 0: Esc */
static int wait_for_somebody(void)
{
    struct netinfo info;
    dos_netinfo(&info);
    printf("On the other computer: POISE %d\nEsc ends.\n", info.station);
    game = 1 + rand() % 9000;
    while (partner == 0) {
        if (con_keyready() && con_getch() == 27) {
            return 0;
        }
        if (dos_netrecv(handle, &m, 200) > 0 && m.length == LENGTH && m.data[MARK] == POISE_MARK && m.data[GAME] == 0) {
            partner = m.station;
        }
    }
    heard = dos_millis();
    tell(0);
    return 1;
}

/* The one who comes asks until it has the stone. */
static int join(const char *who)
{
    partner = net_find(who);
    if (partner < 0) {
        fprintf(stderr, "Nobody here is called %s. NET shows who is there\n", who);
        return 0;
    }
    heard = dos_millis();
    tell(0);
    while (!listen() || m.data[GAME] <= 0 || m.data[STONE] < 1 || m.data[STONE] > MOST) {
        if (dos_millis() - heard > PATIENCE / 2) {
            fprintf(stderr, "Nobody waits there. Type POISE /W on the other computer first\n");
            return 0;
        }
        if (con_keyready() && con_getch() == 27) {
            return 0;
        }
    }
    game = m.data[GAME];
    stone = m.data[STONE];
    return 1;
}

/* --- a move of each kind ------------------------------------------------ */

enum results { NOTHING, MOVED, LEFT, LOST };

/* One key. -> MOVED: last_which and last_place say how */
static int take_key(void)
{
    int key = dos_readkey(0);
    int code = KEY_CODE(key);
    int place = 0;
    if (key <= 0) {
        return NOTHING;
    }
    if (code == KEY_ESC) {
        return LEFT;
    }
    if (!mine) {
        return NOTHING;
    }
    if (code >= '1' && code <= '4') {
        hand = code - '1';
        say = "Left, right, or down for beside";
        draw();
        return NOTHING;
    }
    if (code == KEY_LEFT || code == KEY_RIGHT || code == KEY_DOWN) {
        place = (code == KEY_RIGHT) - (code == KEY_LEFT);
        if (place == places[hand]) {
            say = "It is there already";
        } else if (!is_allowed(hand, place)) {
            say = "That position was there before";
        } else {
            last_which = hand;
            last_place = place;
            return MOVED;
        }
        draw();
    }
    return NOTHING;
}

/* The machine knows no more than you. It likes to try what the stone may
   weigh. When it cannot, it takes a move that tells you nothing new. */
static void think(void)
{
    int best = -1;
    for (int i = 0; i < WEIGHTS; i++) {
        for (int place = -1; place <= 1; place++) {
            int then = value() + (place - places[i]) * weight[i];
            int worth;
            if (!is_allowed(i, place)) {
                continue;
            }
            worth = 27 * (then >= low && then <= high) + rand() % 9;
            if (worth > best) {
                best = worth;
                last_which = i;
                last_place = place;
            }
        }
    }
}

/* Waits for the next move, whoever makes it. */
static int next_move(void)
{
    int ours = is_our_turn();
    mine = ours || other == PEOPLE;
    if (other == PEOPLE) {
        say = ours ? "Player 1: 1 2 3 4, then an arrow" : "Player 2: 1 2 3 4, then an arrow";
    } else {
        say = ours ? "Your move: 1 2 3 4, then an arrow" : other == NETWORK ? "The other one thinks" : "The machine thinks";
    }
    draw();
    if (!ours && other == MACHINE) {
        dos_sleep(900);
        think();
        return MOVED;
    }
    for (;;) {
        int result = take_key();
        if (result != NOTHING) {
            return result;
        }
        if (other != NETWORK) {
            dos_sleep(20);
            continue;
        }
        if (listen()) {
            /* Only the next move of the other one counts, and only one that the rules allow. */
            if (!ours && m.data[MOVES] == moves + 1 && m.data[WHICH] >= 0 && m.data[WHICH] < WEIGHTS
                && m.data[PLACE] >= -1 && m.data[PLACE] <= 1 && is_allowed(m.data[WHICH], m.data[PLACE])) {
                last_which = m.data[WHICH];
                last_place = m.data[PLACE];
                return MOVED;
            }
            if (m.data[LEAVES]) {       /* looked at last: who has won may be gone at once */
                return LOST;
            }
        }
        if (dos_millis() - heard > PATIENCE) {
            return LOST;
        }
    }
}

/* -> what to say at the end */
static const char *play(void)
{
    seen[MOST] = 1;                     /* all weights beside the scales: value 0 */
    for (;;) {
        int ours = is_our_turn();
        int balanced;
        if (!can_move()) {
            return "No move is left. Nobody has balanced it.";
        }
        switch (next_move()) {
        case LEFT:
            return "Nobody has balanced it.";
        case LOST:
            return "The other computer does not answer any more.";
        }
        mine = 0;
        balanced = move(last_which, last_place);
        if (other == NETWORK && ours) {
            tell(0);
        }
        dos_beep(balanced ? 880 : 262 + 4 * value(), 60);
        if (balanced) {
            return other == PEOPLE ? ours ? "Player 1 has balanced it!" : "Player 2 has balanced it!"
                 : ours ? "You have balanced it!" : "The other one has balanced it.";
        }
    }
}

int main(int argc, char **argv)
{
    const char *end;
    srand(dos_millis());
    stone = 1 + rand() % MOST;
    if (argc > 1) {
        other = strcmp(argv[1], "/2") == 0 ? PEOPLE : NETWORK;
    }
    if (other == NETWORK) {
        if (!net_plugged()) {
            return 1;
        }
        handle = dos_netopen(PORT);
        if (handle < 0) {
            fprintf(stderr, "Another POISE on this computer has the network\n");
            return 1;
        }
        first = stricmp(argv[1], "/W") != 0;
        if (first) {
            stone = 0;
        }
        if (first ? !join(argv[1]) : !wait_for_somebody()) {
            return 1;
        }
    }
    if (gr_open() < 0) {
        puts("Another program has the graphics. End it first.");
        return 1;
    }
    end = play();
    if (value() == stone) {
        low = high = stone;
        say = end;
        draw();
        over = 1;
        while (dos_readkey(0) <= 0) {   /* the other one must still hear of our last move */
            if (other == NETWORK) {
                listen();
            } else {
                dos_sleep(20);
            }
        }
    }
    if (other == NETWORK) {
        for (int i = 0; i < 3; i++) {
            tell(1);
        }
    }
    gr_close();
    printf("%s\nThe stone weighs %d.\n", end, stone);
    return 0;
}
