/* terminal.h - the screen and the keyboard for a program on another computer, which sends and expects UTF-8 and the
   sequences of a terminal. TELNET uses it, for example. */
#ifndef TERMINAL_H
#define TERMINAL_H

#include <stdio.h>
#include <string.h>
#include <dos.h>
#include <inet.h>
#include <binary.h>

#define TERMINAL_PIECE 500             /* the most for one terminal_show */
#define TERMINAL_KEY   3               /* the most that terminal_key writes */

static struct bintext terminal_job;
static char terminal_bytes[TERMINAL_PIECE + 3];            /* half a character may wait here for the rest */
static int  terminal_waiting;

static void terminal_show(const char *bytes, int count, FILE *f)
{
    static char text[TERMINAL_PIECE + 3];
    memcpy(terminal_bytes + terminal_waiting, bytes, count);
    terminal_waiting += count;
    terminal_job.code = TEXT_UTF8;
    terminal_job.replace = '?';
    count = bin_read_text(text, TERMINAL_PIECE + 3, terminal_bytes, terminal_waiting, &terminal_job);
    terminal_waiting -= terminal_job.taken;
    memmove(terminal_bytes, terminal_bytes + terminal_job.taken, terminal_waiting);
    fwrite(text, 1, count, f);
    fflush(f);
}

/* The character of a key, where Ctrl and a letter are 1 to 26. */
static int terminal_char(int key)
{
    int code = KEY_CODE(key);
    return HAS_CTRL(key) && !HAS_ALT(key) && code >= 'A' && code <= 'Z' ? code - 'A' + 1 : KEY_CHAR(key);
}

/* The way out, whatever the other side does. */
static int terminal_leaves(int key)
{
    return key < 0 || KEY_CODE(key) == KEY_F1 + 9;
}

/* What a key sends when the other side does all the rest. Returns how many bytes, perhaps 0. */
static int terminal_key(int key, char *to)
{
    static const char arrows[] = "DACB";                   /* left, up, right, down */
    int code = KEY_CODE(key);
    char c = terminal_char(key);
    if (c > 0) {
        return inet_encode(to, &c, 1, INET_TEXT);
    }
    if (code >= KEY_LEFT && code <= KEY_DOWN) {
        to[0] = KEY_ESC;
        to[1] = '[';
        to[2] = arrows[code - KEY_LEFT];
        return 3;
    }
    return 0;
}

#endif
