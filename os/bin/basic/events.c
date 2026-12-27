/* events.c - ON TIMER, ON KEY, ON COM and ON PLAY ... GOSUB: something happens, and the program goes to a line as if a GOSUB
   stood there. The translator puts an O_EVENT in front of each statement, but only in programs with such a line. */
#include "basic.h"

#define PORT_MILLIS 72
#define KEY_EVENTS  31                 /* KEY(1) to KEY(31) */
#define SLOW        20                 /* milliseconds between two looks that need the kernel */

/* The state is a trit, as the three words are: ON 1, STOP 0 (it is only remembered), OFF -1. */
struct event {
    int *handler;
    trit state;
    char waiting;                      /* it has happened, and nobody was told yet */
    int depth;                         /* its lines are running: GOSUBs there were then, and 1. Meanwhile it is as with STOP */
};

int events_on;                         /* how many are not OFF */
static struct event events[EVENT_KEY + KEY_EVENTS + 1];
static int keys_on;
static int own_keys[KEY_EVENTS + 1];   /* code + 243 * (shift + 3 * ctrl + 9 * alt) of KEY(15) to KEY(25) */
static int interval;                   /* of the timer */
static int timer_next;
static int notes_wanted;               /* ON PLAY(n) */
static int notes_before;
static int clock;                      /* milliseconds, as dos_millis() counts them */
static int looked;                     /* what the port showed last */
static int looked_slowly;              /* and when the kernel was asked */
static int fresh;                      /* something has changed since we found nothing to do */

void events_reset(void)
{
    for (int i = 0; i <= EVENT_KEY + KEY_EVENTS; i++) {
        events[i].handler = NULL;
        events[i].state = -1;
        events[i].waiting = 0;
        events[i].depth = 0;
    }
    events_on = 0;
    keys_on = 0;
}

static void happened(int number)
{
    struct event *e = &events[number];
    if (e->state >= 0 && e->handler) {
        e->waiting = 1;
        fresh = 1;
    }
}

/* --- keys --- */

static int key_number(int key)
{
    int code = KEY_CODE(key);
    int with = code + 243 * (HAS_SHIFT(key) + 3 * HAS_CTRL(key) + 9 * HAS_ALT(key));
    for (int i = 15; i <= 25; i++) {
        if (own_keys[i] == with) {
            return i;
        }
    }
    if (code >= KEY_F1 && code < KEY_F1 + 10) {
        return code - KEY_F1 + 1;
    }
    switch (code) {
    case KEY_UP:         return 11;
    case KEY_LEFT:       return 12;
    case KEY_RIGHT:      return 13;
    case KEY_DOWN:       return 14;
    case KEY_F1 + 10:    return 30;
    case KEY_F1 + 11:    return 31;
    }
    return 0;
}

/* Does this key belong to an event? Then INKEY$ and INPUT do not get it. */
int event_key(int key)
{
    int number;
    if (!keys_on) {
        return 0;
    }
    number = key_number(key);
    if (number == 0 || events[EVENT_KEY + number].state < 0 || !events[EVENT_KEY + number].handler) {
        return 0;
    }
    happened(EVENT_KEY + number);
    return 1;
}

int event_keys(void)
{
    return keys_on;
}

/* --- what has happened? --- */

/* The port with the milliseconds costs almost nothing, but it is a tryte and begins again after 19683 of them. The kernel
   knows the time as a whole word, and we ask it now and then. */
static void look(void)
{
    int time = __in(PORT_MILLIS);
    int passed = time - looked;
    if (passed == 0) {
        return;
    }
    looked = time;
    clock += passed < 0 ? passed + 19683 : passed;
    if (clock - looked_slowly >= SLOW) {
        clock = looked_slowly = dos_millis();
        if (keys_on) {
            hear();
        }
        if (events[EVENT_COM].state >= 0 && port_waiting()) {
            happened(EVENT_COM);
        }
    }
    if (events[EVENT_TIMER].state >= 0 && events[EVENT_TIMER].handler && clock - timer_next >= 0) {
        happened(EVENT_TIMER);
        timer_next += interval;
        if (clock - timer_next >= 0) { /* we are late by more than one: these are lost */
            timer_next = clock + interval;
        }
    }
    if (events[EVENT_PLAY].state >= 0) {
        int notes = music_count();
        if (notes < notes_wanted && notes_before >= notes_wanted) {
            happened(EVENT_PLAY);
        }
        notes_before = notes;
    }
}

static struct event *ready(void)
{
    look();
    if (!fresh) {
        return NULL;
    }
    for (int i = 0; i <= EVENT_KEY + KEY_EVENTS; i++) {
        struct event *e = &events[i];
        if (e->waiting && e->state > 0 && !e->depth) {
            if (i != EVENT_COM || port_waiting()) {            /* somebody may have read it meanwhile */
                return e;
            }
            e->waiting = 0;
        }
    }
    fresh = 0;
    return NULL;
}

int event_waits(void)
{
    return events_on && ready() != NULL;
}

/* The place to go to, or NULL. The caller does the GOSUB. */
int *event_due(void)
{
    struct event *e = ready();
    if (e == NULL) {
        return NULL;
    }
    e->waiting = 0;
    e->depth = machine.gosubs + 1;
    return e->handler;
}

/* After a RETURN, and when an error has thrown GOSUBs away */
void events_returned(void)
{
    for (int i = 0; i <= EVENT_KEY + KEY_EVENTS; i++) {
        if (events[i].depth > machine.gosubs) {
            events[i].depth = 0;
            fresh = 1;
        }
    }
}

/* --- the statements --- */

static int checked_number(int kind, int n)
{
    if (kind == EVENT_COM && n != 1) {
        fail("There is only COM(1)");
    }
    if (kind != EVENT_KEY) {
        return kind;
    }
    if (n < 0 || n > KEY_EVENTS || n > 25 && n < 30) {
        fail("KEY has the numbers 1 to 14 (F1 to F10, up, left, right, down), 15 to 25 (your own), 30 and 31 (F11, F12)");
    }
    return EVENT_KEY + n;
}

/* ON TIMER(n) GOSUB line: the value in brackets (milliseconds for TIMER), which event, the place or 0 */
union cell *do_on_event(union cell *sp)
{
    int kind = sp[-1].whole;
    int n = sp[-2].whole;
    int number = checked_number(kind, n);
    if (kind == EVENT_TIMER) {
        if (n < 1 || n > 86400000) {
            fail("ON TIMER needs a time from 0.001 to 86400 seconds");
        }
        interval = n;
        timer_next = dos_millis() + n;
    } else if (kind == EVENT_PLAY) {
        if (n < 1 || n > 242) {
            fail("ON PLAY needs a number of notes from 1 to 242");
        }
        notes_wanted = n;
        notes_before = music_count();
    } else if (kind == EVENT_KEY && n == 0) {
        fail("ON KEY needs the number of a key. Only KEY(0) ON, OFF and STOP mean all of them");
    }
    events[number].handler = (int *)sp->whole;
    events[number].waiting = 0;
    return sp - 3;
}

static void set_state(struct event *e, int state)
{
    if (e->state < 0) {
        e->waiting = 0;
    }
    e->state = state;
    fresh = 1;
}

/* TIMER ON, KEY(3) STOP ...: the number in brackets, which event, the state */
union cell *do_event_state(union cell *sp)
{
    int kind = sp[-1].whole;
    int number = checked_number(kind, sp[-2].whole);
    int state = sp->whole;
    if (number == EVENT_TIMER && events[number].state < 0) {
        timer_next = dos_millis() + interval;
    }
    if (number == EVENT_PLAY && events[number].state < 0) {
        notes_before = music_count();
    }
    if (kind == EVENT_KEY && number == EVENT_KEY) {
        for (int i = 1; i <= KEY_EVENTS; i++) {
            set_state(&events[EVENT_KEY + i], state);
        }
    } else {
        set_state(&events[number], state);
    }
    events_on = 0;
    keys_on = 0;
    for (int i = 0; i <= EVENT_KEY + KEY_EVENTS; i++) {
        if (events[i].state >= 0) {
            events_on++;
            keys_on |= i > EVENT_KEY;
        }
    }
    return sp - 3;
}

/* KEY 15, CHR$(4) + "S": Ctrl+S. The first character says what is held down: 1 to 3 Shift, 4 Ctrl, 8 Alt. */
union cell *do_own_key(union cell *sp)
{
    struct text *t = sp->text;
    int n = sp[-1].whole;
    int with;
    int code;
    if (n < 15 || n > 25) {
        fail("KEY gives a meaning to the numbers 15 to 25. The others have their keys already");
    }
    if (text_length(t) != 2) {
        fail("KEY needs a text of two characters, such as CHR$(4) + \"S\" for Ctrl+S");
    }
    with = t->at[0];
    code = toupper(t->at[1]);
    if (with < 0 || with > 15 || code < 1 || code > 242) {
        fail("The first character for KEY goes up to CHR$(15): 1 to 3 Shift, 4 Ctrl, 8 Alt, and their sums");
    }
    own_keys[n] = code + 243 * ((with % 4 > 0) + 3 * (with / 4 % 2) + 9 * (with / 8));
    text_drop(t);
    return sp - 2;
}
