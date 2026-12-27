/* TICTAC.C - tic-tac-toe. A square is a trit: 0 is empty, 1 is you, -1 is the computer.

   Three trits in a row that are all 1 or all T have won, which is the consensus of the three. The computer
   looks at every possible game, so the best you can get is a draw. */

#include <stdio.h>
#include <conio.h>

trit board[9];
int  looked;                            /* positions the computer has looked at */

char lines[8][3] = {
    { 0, 1, 2 }, { 3, 4, 5 }, { 6, 7, 8 },
    { 0, 3, 6 }, { 1, 4, 7 }, { 2, 5, 8 },
    { 0, 4, 8 }, { 2, 4, 6 }
};

/* 1 when you have three in a row, -1 when the computer has, otherwise 0. */
trit winner(void)
{
    int i;
    trit all;

    for (i = 0; i < 8; i++) {
        all = __cons(board[lines[i][0]], board[lines[i][1]]);
        all = __cons(all, board[lines[i][2]]);
        if (all) {
            return all;
        }
    }
    return 0;
}

int is_full(void)
{
    int i;

    for (i = 0; i < 9; i++) {
        if (board[i] == 0) {
            return 0;
        }
    }
    return 1;
}

/* How the game ends when both play well: 1, 0 or -1. `who` is to move. */
trit outcome(trit who)
{
    trit best = -who;
    trit result;
    int i;

    looked++;
    result = winner();
    if (result || is_full()) {
        return result;
    }
    for (i = 0; i < 9 && best != who; i++) {
        if (board[i] == 0) {
            board[i] = who;
            result = outcome(-who);
            board[i] = 0;
            if (result * who > best * who) {
                best = result;
            }
        }
    }
    return best;
}

int computer_move(void)
{
    int choice = -1;
    trit best = 1;
    trit result;
    int i;

    looked = 0;
    for (i = 0; i < 9; i++) {
        if (board[i] == 0) {
            board[i] = -1;
            result = outcome(1);
            board[i] = 0;
            if (choice < 0 || result < best) {
                choice = i;
                best = result;
            }
        }
    }
    return choice;
}

void draw(const char *message)
{
    int i;
    int col;
    int row;

    con_fill(0, 0, con.cols, con.rows, ' ', ATTR(WHITE, DARKBLUE));
    con_text(30, 2, "TIC - TAC - TOE", ATTR(YELLOW, DARKBLUE));
    for (i = 0; i < 9; i++) {
        col = 28 + 7 * (i % 3);
        row = 6 + 4 * (i / 3);
        con_fill(col, row, 6, 3, ' ', ATTR(WHITE, board[i] ?? DARKRED : BLUE : DARKGREEN));
        if (board[i]) {
            con_put(col + 3, row + 1, board[i] ?? 'O' : ' ' : 'X', ATTR(WHITE, board[i] ?? DARKRED : BLUE : DARKGREEN));
        } else {
            con_put(col + 3, row + 1, '1' + i, ATTR(LIGHTBLUE, BLUE));
        }
    }
    con_text(20, 19, message, ATTR(CREAM, DARKBLUE));
    if (looked) {
        con_printf(20, 21, ATTR(LIGHTBLUE, DARKBLUE), "I looked at %d positions.", looked);
    }
}

int main(void)
{
    int key;
    int i;
    trit result;

    con_open();
    con_cursor(0, 0, CURSOR_HIDDEN);
    do {
        looked = 0;
        for (i = 0; i < 9; i++) {
            board[i] = 0;
        }
        while (winner() == 0 && !is_full()) {
            draw("Press the number of a square. Esc ends.");
            key = con_getch();
            if (key == 27) {
                con_close();
                return 0;
            }
            if (key < '1' || key > '9' || board[key - '1']) {
                continue;
            }
            board[key - '1'] = 1;
            if (winner() == 0 && !is_full()) {
                draw("Thinking ...");
                board[computer_move()] = -1;
            }
        }
        result = winner();
        draw(result ?? "I have won. Another game? (Y/N)" : "A draw. Another game? (Y/N)" : "You have won! (Y/N)");
        key = con_getch();
    } while (key == 'y' || key == 'Y');
    con_close();
    return 0;
}
