/* protocol.h - what TELNET and TELNETD have in common: the commands between the characters (RFC 854).
   The byte 255, IAC, begins a command: IAC DO option, IAC DONT option, IAC WILL option, IAC WONT option, IAC SB ... IAC SE,
   or one byte such as IP, "interrupt the program". */
#define IAC  255
#define DONT 254
#define DO   253
#define WONT 252
#define WILL 251
#define SB   250
#define IP   244
#define NOP  241
#define SE   240

#define OPTION_ECHO  1                     /* the other side shows what we type */
#define OPTION_AHEAD 3                     /* characters go as they are typed, not as whole lines */

struct commands {
    int state;                             /* 0 text, 1 after IAC, 2 the option comes, 3 inside SB, 4 there after IAC */
    int verb;
    int option;
};

#define GOT_NOTHING -1
#define GOT_OPTION  -2                     /* verb and option */
#define GOT_COMMAND -3                     /* verb */

/* Takes the next byte. Returns a character of the text, or one of these. */
static int next_byte(struct commands *s, int c)
{
    switch (s->state) {
    case 0:
        if (c != IAC) {
            return c;
        }
        s->state = 1;
        return GOT_NOTHING;
    case 1:
        s->state = 0;
        if (c == IAC) {
            return c;                      /* the byte 255 itself */
        }
        s->verb = c;
        if (c >= WILL && c <= DONT) {
            s->state = 2;
            return GOT_NOTHING;
        }
        if (c == SB) {
            s->state = 3;
            return GOT_NOTHING;
        }
        return GOT_COMMAND;
    case 2:
        s->state = 0;
        s->option = c;
        return GOT_OPTION;
    case 3:
        s->state = c == IAC ? 4 : 3;
        return GOT_NOTHING;
    }
    s->state = c == SE ? 0 : 3;
    return GOT_NOTHING;
}
