/* chat.c - NET CHAT: one room for everybody who has typed it. What somebody says goes to all stations at once.

   Such a message is one datagram: its kind, the name of the sender, a 0, and the words. Nobody acknowledges it, so a
   message can get lost, as in a loud room. */
#include "netcmd.h"
#include <conio.h>

#define SAYS   1
#define COMES  2                           /* the others answer it with IS_HERE */
#define LEAVES 3
#define IS_HERE 4

#define WORDS  200                         /* longest message */
#define A_TITLE ATTR(WHITE, DARKCYAN)
#define A_HINT  ATTR(BLACK, GREY)
#define A_MINE  ATTR(WHITE, BLACK)
#define A_THEIRS ATTR(YELLOW, BLACK)
#define A_NEWS  ATTR(GREY, BLACK)

static struct netmsg message;
static char own_name[17];

/* Adds a text at the bottom, over as many rows as it needs. */
static void show(const char *text, int attr)
{
    int rows = con.rows - 3;
    do {
        con_scroll(0, 1, con.cols, rows, 1);
        con_field(0, rows, con.cols, text, attr);
        text += strlen(text) < con.cols ? strlen(text) : con.cols;
    } while (*text);
}

static void tell(int handle, int station, int kind, const char *words)
{
    int name = strlen(own_name);
    message.station = station;
    message.port = CHAT_PORT;
    message.data[0] = kind;
    strcpy(message.data + 1, own_name);
    strcpy(message.data + 2 + name, words);
    message.length = 2 + name + strlen(words);
    if (dos_netsend(handle, &message) < 0) {
        show("The cable is not plugged in: nobody can hear you.", A_NEWS);
    }
}

/* Copies text from another computer, without control characters. Returns how many trytes it has used. */
static int copy_text(char *to, const char *from, int length, int size)
{
    int used = 0;
    int count = 0;
    while (used < length && from[used]) {
        if (count < size - 1) {
            to[count++] = from[used] < ' ' || from[used] == 127 ? '?' : from[used];
        }
        used++;
    }
    to[count] = 0;
    return used + 1;
}

static void hear(int handle)
{
    static char line[WORDS + 40];
    char words[WORDS + 1];
    char name[17];
    int kind = message.data[0];
    int from = message.station;
    int used;
    if (message.length < 2) {
        return;                            /* station from has no chat open */
    }
    used = 1 + copy_text(name, message.data + 1, message.length - 1, 17);
    copy_text(words, message.data + used, message.length - used, WORDS + 1);
    if (*name == 0) {
        sprintf(name, "Station %d", from);
    }
    if (kind == SAYS) {
        sprintf(line, "%s: %s", name, words);
        show(line, A_THEIRS);
    } else if (kind == COMES || kind == IS_HERE || kind == LEAVES) {
        sprintf(line, kind == COMES ? "%s has come in" : kind == LEAVES ? "%s has left" : "%s is here", name);
        show(line, A_NEWS);
        if (kind == COMES) {
            tell(handle, from, IS_HERE, "");
        }
    }
}

static void show_typed(const char *typed, int length)
{
    int first = length >= con.cols - 2 ? length - con.cols + 3 : 0;
    con_put(0, con.rows - 2, '>', A_MINE);
    con_put(1, con.rows - 2, ' ', A_MINE);
    con_field(2, con.rows - 2, con.cols - 2, typed + first, A_MINE);
    con_cursor(2 + length - first, con.rows - 2, CURSOR_LINE);
}

int net_chat(void)
{
    static char typed[WORDS + 1];
    static char line[WORDS + 10];
    struct netinfo info;
    int length = 0;
    int before;
    int handle;
    if (!net_plugged()) {
        return 1;
    }
    handle = dos_netopen(CHAT_PORT);
    if (handle < 0) {
        fprintf(stderr, handle == E_EXISTS ? "NET CHAT is running already\n" : "NET CHAT: %s\n", strerror(handle));
        return 1;
    }
    dos_netinfo(&info);
    strcpy(own_name, info.name);
    before = dos_breakmode(0);             /* Ctrl+C is a key here: the others are told before we go */
    con_open();
    con_fill(0, 0, con.cols, con.rows, ' ', A_MINE);
    con_printf(0, 0, A_TITLE, "%-*s", con.cols, *own_name ? " Chat on the network" : " Chat on the network    NET NAME gives you a name");
    con_field(0, con.rows - 1, con.cols, " Enter sends to everybody    Esc ends", A_HINT);
    tell(handle, 0, COMES, "");
    while (1) {
        int key;
        int c;
        while (dos_netrecv(handle, &message, 0) == 1) {
            hear(handle);
        }
        show_typed(typed, length);
        key = dos_readkey(KEY_OR_MOUSE);   /* sleeps; a datagram wakes us as well, then the key is 0 */
        if (key == 0) {
            continue;
        }
        c = KEY_CHAR(key);
        if (key < 0 || KEY_CODE(key) == KEY_ESC || KEY_CODE(key) == 'C' && HAS_CTRL(key)) {
            break;
        }
        if (KEY_CODE(key) == KEY_ENTER) {
            if (length) {
                tell(handle, 0, SAYS, typed);
                sprintf(line, "You: %s", typed);
                show(line, A_MINE);
            }
            length = 0;
        } else if (KEY_CODE(key) == KEY_BACKSPACE) {
            length -= length > 0;
        } else if (isprint(c) && length < WORDS) {
            typed[length++] = c;
        }
        typed[length] = 0;
    }
    tell(handle, 0, LEAVES, "");
    con_close();
    dos_breakmode(before);
    dos_close(handle);
    return 0;
}
