/* talk.c - the chips that talk to the world outside: clock, keyboard and mouse, sound, serial port, network. */
#include "diag.h"

#define PORT_RANDOM   101
#define PORT_SECRET   97
#define PORT_KILOHERTZ 103

static int between(const char *name, int port, int low, int high)
{
    int value = __in(port);
    if (value < low || value > high) {
        fail("%s is %d", name, value);
        return 0;
    }
    return 1;
}

/* ---------------------------------------------------------------- clock and random numbers */

/* 1800 words: each trit takes all three levels, about 600 times. 480 to 720 is six times the usual scatter. */
static void scatter(const char *kind, int port)
{
    int counts[18][3];
    int last = 0;
    int same = 0;
    memset(counts, 0, sizeof(counts));
    for (int i = 0; i < 1800; i++) {
        int word = __in(port);
        same += word == last;
        last = word;
        for (int place = 0; place < 18; place++) {
            counts[place][__trit(word, 0) + 1]++;
            word >>= 1;
        }
    }
    for (int place = 0; place < 18; place++) {
        for (int level = 0; level < 3; level++) {
            if (counts[place][level] < 480 || counts[place][level] > 720) {
                fail("In 1800 %s words trit %d is %d %d times, not about 600", kind, place, level - 1, counts[place][level]);
            }
        }
    }
    if (same > 2) {
        fail("%d of 1800 %s words are the same as the one before", same, kind);
    }
}

/* Whether the numbers can be guessed is nothing that a test could see, only that they are not plainly bad. */
void test_secret(void)
{
    scatter("secret", PORT_SECRET);
    note("1800 words, all levels in each trit");
}

void test_clock(void)
{
    int start = __in(PORT_MILLIS);
    int looks = 0;
    while (__in(PORT_MILLIS) - start < 3) {
        if (++looks > 5000000) {
            fail("The clock stands still");
            break;
        }
    }
    between("The second", 73, 0, 59);
    between("The minute", 74, 0, 59);
    between("The hour", 75, 0, 23);
    between("The day", 76, 1, 31);
    between("The month", 71, 1, 12);
    between("The year", 70, 2000, 9841);
    between("The weekday", 69, 0, 6);
    between("The speed of the processor in kHz", PORT_KILOHERTZ, 1, MAX_WORD);

    scatter("random", PORT_RANDOM);
    note("clock runs, 1800 random words");
}

/* ---------------------------------------------------------------- keyboard and mouse */

#define PORT_WHEEL  39
#define PORT_EVENTS 40

/* Only looking: what is typed belongs to other programs. */
void test_input(void)
{
    int mode = __in(45);
    between("KEYBOARD STATUS", 28, 0, 243);
    between("MODIFIERS", 29, 0, 13);
    between("The column of the mouse", 36, 0, 79);
    between("The row of the mouse", 37, 0, 24);
    between("BUTTONS", 38, 0, 13);
    between("X of the mouse", 35, 0, mode == 2 ? 647 : 242);
    between("Y of the mouse", 34, 0, mode == 2 ? 485 : 161);
    interrupts_off();                      /* reading them empties them. A turn of the wheel at this moment is lost */
    __in(PORT_WHEEL);
    __in(PORT_EVENTS);
    if (__in(PORT_WHEEL) || __in(PORT_EVENTS)) {
        fail("WHEEL and EVENTS are %d and %d when read again, not 0", __in(PORT_WHEEL), __in(PORT_EVENTS));
    }
    interrupts_on();
    note("both controllers answer");
}

/* ---------------------------------------------------------------- what only a person can tell */

#define PATIENCE 8000                      /* milliseconds */

static int nobody;                         /* the first question had no answer, so there is no second one */

/* A key or 0 when the time is over. With `mouse` also -1 for a button that was pressed. */
static int answer(int mouse)
{
    int start = dos_millis();
    struct mouse m;
    int pressed = 0;
    while (dos_millis() - start < PATIENCE) {
        int key = dos_readkey(KEY_NOWAIT);
        if (key > 0) {
            return key;
        }
        dos_mouse(&m);
        if (mouse && m.buttons) {
            pressed = 1;
        } else if (mouse && pressed) {
            return -1;                     /* let go again */
        }
        dos_sleep(20);
    }
    nobody = 1;
    return 0;
}

static int can_ask(void)
{
    if (!person || nobody) {
        skip(person ? "nobody was here to answer" : "needs a person: DIAG keys, DIAG tone");
        return 0;
    }
    while (dos_readkey(KEY_NOWAIT) > 0) {
    }
    return 1;
}

/* Takes the question away again, so that the result stands beside the name. */
static void ask(const char *question)
{
    static int length;
    for (int i = 0; i < length; i++) {
        printf("\b \b");
    }
    length = strlen(question);
    printf("%s", question);
    fflush(stdout);
}

void test_keys(void)
{
    static const char wanted[] = "abc";
    if (!can_ask()) {
        return;
    }
    ask("Press the keys a, b and c ");
    for (int i = 0; i < 3; i++) {
        int key = answer(0);
        if (key == 0) {
            skip("no key was pressed in %d seconds", PATIENCE / 1000);
            break;
        }
        if (tolower(KEY_CHAR(key)) != wanted[i]) {
            fail("The key %c gives the code %d, not %d", wanted[i], KEY_CHAR(key), wanted[i]);
            break;
        }
    }
    if (!nobody && !errors()) {
        int result;
        ask("Click with the mouse, or press Esc ");
        result = answer(1);
        if (result == 0) {
            skip("the keys are right; no click in %d seconds", PATIENCE / 1000);
        } else if (result > 0) {
            skip("the keys are right; the mouse was not tested");
        }
    }
    ask("");
    note("three keys and a click");
}

void test_tone(void)
{
    int key;
    if (!can_ask()) {
        return;
    }
    ask("Do you hear a tone? y or n ");
    dos_voice(0, 440, 0, 8);
    do {                                   /* any other key is no answer */
        key = answer(0);                   /* on its own: KEY_CHAR is a macro and would ask twice */
        key = tolower(KEY_CHAR(key));
    } while (key != 'y' && key != 'n' && !nobody);
    dos_voice(0, 0, 0, 0);
    ask("");
    if (key == 'n') {
        fail("The chip plays 440 Hz, and nobody hears it: is the sound on?");
    } else if (key != 'y') {
        skip("no answer in %d seconds", PATIENCE / 1000);
    }
    note("440 Hz were heard");
}

/* ---------------------------------------------------------------- sound */

#define PORT_VOICE     81
#define PORT_FREQUENCY 82
#define PORT_VOLUME    83
#define PORT_WAVE      84

void test_sound(void)
{
    int before[3][3];
    int busy = 0;
    int voice;
    interrupts_off();
    voice = __in(PORT_VOICE);
    for (int v = -1; v <= 1; v++) {
        __out(PORT_VOICE, v);
        for (int i = 0; i < 3; i++) {
            before[v + 1][i] = __in(PORT_FREQUENCY + i);
        }
        busy += before[v + 1][0] > 0;
        __out(PORT_FREQUENCY, 0);
        for (int i = 0; i <= 13; i++) {
            __out(PORT_VOLUME, i);
            __out(PORT_WAVE, i % 3 - 1);
            if (__in(PORT_VOLUME) != i || __in(PORT_WAVE) != i % 3 - 1 || __in(PORT_VOICE) != v) {
                fail("Voice %d does not keep volume and wave", v);
            }
        }
        __out(PORT_VOLUME, 0);
        for (int hertz = 1; hertz < 20000; hertz *= 3) {
            __out(PORT_FREQUENCY, hertz);
            if (__in(PORT_FREQUENCY) != hertz) {
                fail("Voice %d has %d Hz, not %d", v, __in(PORT_FREQUENCY), hertz);
            }
        }
        for (int i = 2; i >= 0; i--) {
            __out(PORT_FREQUENCY + i, before[v + 1][i]);
        }
    }
    __out(PORT_VOICE, voice);
    interrupts_on();
    if (!busy && !quick) {                 /* three notes, unless there is music already. The kernel ends a note when it ends us */
        dos_beep(262, 120);
        dos_beep(330, 120);
        dos_beep(392, 120);
        interrupts_off();
        for (int v = -1; v <= 1; v++) {
            __out(PORT_VOICE, v);
            for (int i = 0; i < 3; i++) {
                __out(PORT_FREQUENCY + i, before[v + 1][i]);
            }
        }
        __out(PORT_VOICE, voice);
        interrupts_on();
    }
    note("3 voices%s", busy || quick ? "" : ", and three notes to listen to");
}

/* ---------------------------------------------------------------- serial port */

#define PORT_DATA     90
#define PORT_LINE     91
#define PORT_RATE     92
#define PORT_CONTROL  93
#define PORT_ERRORS   94

/* The loopback is inside the chip: sender and receiver work, and a cable hears nothing of it. Interrupts are off for two
   milliseconds, so nobody can end this program while the port listens to itself. */
void test_serial(void)
{
    static const int trytes[] = { 0, 9841, -9841, 7381, -7381, 1, 4711, -2, 88 };
    int rate = __in(PORT_RATE);
    int start;
    if (__in(PORT_CONTROL) || __in(PORT_LINE) % 9 != 0 && __trit(__in(PORT_LINE), 3) == 1) {
        skip("another program uses the port");
        return;
    }
    interrupts_off();
    __out(PORT_CONTROL, 3);
    while (__trit(__in(PORT_LINE), 0) + 3 * __trit(__in(PORT_LINE), 1)) {
        __in(PORT_DATA);
    }
    __in(PORT_ERRORS);
    for (int i = 0; i < 9; i++) {
        int got;
        __out(PORT_RATE, i < 6 ? 81 : 27);
        __out(PORT_DATA, trytes[i]);
        start = read_cycles();
        while (__trit(__in(PORT_LINE), 0) != 1 && read_cycles() - start < 100000) {
        }
        got = __trit(__in(PORT_LINE), 0) == 1 ? __in(PORT_DATA) : 12345;
        if (got == 12345) {
            fail("Tryte %d does not come back", trytes[i]);
        } else if (got != trytes[i]) {
            fail("Tryte %d comes back as %d", trytes[i], got);
        }
        start = read_cycles();             /* the stop trit, before the rate changes */
        while (read_cycles() - start < 300) {
        }
    }
    if (__in(PORT_ERRORS)) {
        fail("The port reports errors");
    }
    __out(PORT_RATE, rate);
    __out(PORT_CONTROL, 0);
    interrupts_on();
    note("9 trytes through its loopback");
}

/* ---------------------------------------------------------------- network */

#define NET_STATION  107
#define NET_COMMAND  108
#define NET_ADDRESS  109
#define NET_LENGTH   110
#define NET_STATUS   111

/* With a cable the other computers would hear a test, so then this only looks. */
void test_network(void)
{
    static char frame[20];
    int start;
    int status;
    int sent = 0;
    if (!between("STATION", NET_STATION, 0, 13)) {
        return;
    }
    if (__in(NET_STATION)) {
        note("station %d, the controller answers", __in(NET_STATION));
        return;
    }
    /* The disk may be writing behind the scenes, and then the chip and we wait for the bus. So it may take several tries. */
    for (int tries = 0; tries < 3 && (sent < 150 || sent > 400); tries++) {
        if (tries) {
            dos_sleep(50);
        }
        interrupts_off();
        if (__in(NET_STATUS) >= 9) {
            frame[0] = 13;
            __out(NET_ADDRESS, (int)frame);
            __out(NET_LENGTH, 20);
            __out(NET_COMMAND, 1);
            start = read_cycles();
            /* + 27 while the chip copies the frame out of memory, - 9 while it sends */
            do {
                status = __in(NET_STATUS);
            } while ((status < 0 || status > 13) && read_cycles() - start < 2000);
            sent = read_cycles() - start;
        }
        interrupts_on();
    }
    if (sent < 150 || sent > 400) {        /* 21 trytes, a trit in every cycle */
        fail("The sender takes %d cycles for a frame of 189", sent);
    }
    note("no cable; the sender works");
}
