/* music.c - PLAY: "T120 L8 O3 CDE", and the music that plays while the program goes on. */
#include "basic.h"
#include <thread.h>

static int octave = 3;                 /* they stay from one PLAY to the next */
static int length = 4;
static int tempo = 120;
static int legato = 7;                 /* eighths of a note that sound: 7, 8 or 6 */
static int behind;                     /* MB: the program does not wait */

/* --- the music behind the program ---
   A thread plays the notes of a queue. It ends when there are none, so a program without music has no thread. A tone is a
   dos_note(), which the kernel ends when somebody kills us. */

#define NOTES 243
struct note {
    int hertz;                         /* 0: a pause */
    int time;
    int rest;                          /* silence after it */
    int side;                          /* -1 left, 0 both, 1 right */
    int steps;                         /* an envelope, or 0. Such a note is played in one piece */
};
static struct note notes[NOTES];
static int note_first;
static int note_count;                 /* with the one that sounds */
static mutex_t guard;                  /* for these two and `playing` */
static int playing;                    /* the thread will look at the queue once more */
static int player;                     /* its number, 0: there was none yet */
static int quiet;                      /* it shall end */

/* In pieces, so that it can be ended */
static void play_part(int hertz, int time, int side, int steps)
{
    if (hertz && steps) {
        dos_note(hertz, time, side, steps);
        return;
    }
    while (time > 0 && !quiet) {
        int part = time > 200 ? 200 : time;
        if (hertz) {
            dos_note(hertz, part, side, 0);
        } else {
            dos_sleep(part);
        }
        time -= part;
    }
}

static int play_notes(void *unused)
{
    for (;;) {
        struct note now_playing;
        mutex_lock(&guard);
        playing = note_count > 0 && !quiet;
        if (!playing) {
            mutex_unlock(&guard);
            return 0;
        }
        now_playing = notes[note_first];
        mutex_unlock(&guard);
        play_part(now_playing.hertz, now_playing.time, now_playing.side, now_playing.steps);
        play_part(0, now_playing.rest, 0, 0);
        mutex_lock(&guard);
        note_first = (note_first + 1) % NOTES;
        note_count--;
        mutex_unlock(&guard);
    }
}

int music_behind(void)
{
    return behind;
}

/* The next note, for the queue or at once. When the queue is full, the program waits for a place. */
void tone(int hertz, int time, int rest, int side, int steps)
{
    struct note *n;
    int start;
    if (time + rest == 0) {
        return;
    }
    if (behind) {
        while (note_count == NOTES) {
            pause_ms(20);
        }
        mutex_lock(&guard);
        n = &notes[(note_first + note_count) % NOTES];
        n->hertz = hertz;
        n->time = time;
        n->rest = rest;
        n->side = side;
        n->steps = steps;
        note_count++;
        start = !playing;
        playing = 1;
        mutex_unlock(&guard);
        if (!start) {
            return;
        }
        if (player) {
            thread_join(player);
        }
        player = thread_start(play_notes, NULL);
        if (player > 0) {
            return;
        }
        player = playing = note_count = 0;     /* too many programs run: then we wait for the note */
    }
    beep(hertz, time, side, steps);
    beep(0, rest, 0, 0);
}

void music_quiet(void)
{
    if (player) {
        quiet = 1;
        thread_join(player);           /* a fifth of a second at most */
        player = quiet = playing = note_count = 0;
    }
}

void music_stop(void)
{
    music_quiet();
    octave = 3;
    length = 4;
    tempo = 120;
    legato = 7;
    behind = 0;
}

int music_count(void)
{
    return note_count;
}

/* PLAY(0): how many notes are still to come, with the one that sounds */
union cell *do_play_count(union cell *sp)
{
    sp->whole = note_count;
    return sp;
}

/* --- PLAY --- */

/* Hertz times 100 in octave 6. Each octave below has half of it; octave 3 begins with the middle C, and its A has 440 Hz. */
static const int pitches[12] = {
    209300, 221746, 234932, 248902, 263702, 279383, 295996, 313596, 332244, 352000, 372931, 395107
};

static const char *score;

static void skip(void)
{
    while (*score == ' ' || *score == ';') {
        score++;
    }
}

/* The number that follows, or `none` */
static int number(int none, int low, int high, const char *what)
{
    int n = 0;
    skip();
    if (!isdigit(*score)) {
        if (none < 0) {
            failf("PLAY needs a number behind %s", what);
        }
        return none;
    }
    while (isdigit(*score)) {
        n = n < 10000 ? 10 * n + *score - '0' : n;
        score++;
    }
    if (n < low || n > high) {
        failf("In PLAY, the number behind %s goes from %d to %d", what, low, high);
    }
    return n;
}

/* A note, counted in half tones from octave 0, or -1 for silence. `part`: a fourth, an eighth ... */
static void sound(int note, int part)
{
    int time = 240000 / (tempo * part);
    int more = time;
    int on;
    int hertz = 0;
    while (*score == '.') {            /* half as long again */
        more /= 2;
        time += more;
        score++;
    }
    on = note < 0 ? 0 : time * legato / 8;
    if (note >= 0) {
        hertz = pitches[note % 12];
        for (int i = note / 12; i < 6; i++) {
            hertz /= 2;
        }
    }
    tone((hertz + 50) / 100, on, time - on, 0, 0);
}

union cell *do_play(union cell *sp)
{
    static const char tones[] = { 9, 11, 0, 2, 4, 5, 7 };          /* A to G in the octave that begins with C */
    out_flush();
    score = text_at(sp->text);
    for (skip(); *score; skip()) {
        int c = toupper(*score++);
        int n;
        if (c >= 'A' && c <= 'G') {
            n = 12 * octave + tones[c - 'A'];
            if (*score == '#' || *score == '+') {
                n++;
                score++;
            } else if (*score == '-') {
                n--;
                score++;
            }
            if (n < 0 || n > 83) {
                fail("This note is outside of the seven octaves of PLAY");
            }
            sound(n, number(length, 1, 64, "a note"));
            continue;
        }
        switch (c) {
        case 'O':
            octave = number(-1, 0, 6, "O");
            break;
        case '<':
            octave -= octave > 0;
            break;
        case '>':
            octave += octave < 6;
            break;
        case 'L':
            length = number(-1, 1, 64, "L");
            break;
        case 'T':
            tempo = number(-1, 32, 255, "T");
            break;
        case 'N':
            n = number(-1, 0, 84, "N");
            sound(n - 1, length);
            break;
        case 'X':                      /* PLAY "X" + VARPTR$(a$): the text itself follows */
            break;
        case 'P':
        case 'R':
            sound(-1, number(length, 1, 64, "P"));
            break;
        case 'M':
            c = toupper(*score);
            score += c != 0;
            if (c == 'N' || c == 'L' || c == 'S') {
                legato = c == 'N' ? 7 : c == 'L' ? 8 : 6;
            } else if (c == 'B') {
                behind = 1;
            } else if (c == 'F') {     /* what is in the queue comes first */
                while (note_count) {
                    pause_ms(20);
                }
                behind = 0;
            } else {
                fail("Behind M, PLAY knows N, L, S, F and B");
            }
            break;
        default:
            failf("PLAY does not know %c", c);
        }
    }
    text_drop(sp->text);
    return sp - 1;
}
