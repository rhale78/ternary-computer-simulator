/* DIAG - tests the whole computer: the processor, all of the memory, the picture and every other chip.

       DIAG                every test once
       DIAG /Q             the quick ones, with less memory and fewer sectors: a few seconds
       DIAG 10             ten rounds; DIAG 0 goes on until a key is pressed. A table at the end counts
       DIAG disk           only tests with this word in their names, also DIAG 10 /Q disk
       DIAG /L             the tests and what they do

   Two more forms are for WIN, which shows the tests in a window and starts each of them as a program of its own:
       DIAG /L 2           the second 25 lines of the list. A line is the letter of the group, * for a quick test, the
                           name, and from column 30 on what the test does
       DIAG /T 5 [/Q]      test 5 alone. The first line of the screen is =percent while it runs; the second one is the
                           result: + and a note, ! errors and the first of them, or - and why it was left out */
#include "diag.h"

enum { QUICK = 1, ASKS };                  /* in a quick run as well, or only when somebody is there */

struct test { char group; char how; const char *name; const char *does; void (*run)(void); };

/* A new chip needs a line here; diag.h says what else. No name is longer than 26 characters, and `does` not than 48. */
static const struct test tests[] = {
    { 'P', QUICK, "Arithmetic", "MOV to SGN with every pair of registers", test_arithmetic },
    { 'P', QUICK, "Logic and shifts", "AND to PTI, CNS and DOT, all forms", test_logic },
    { 'P', QUICK, "Multiply, divide, decimal", "MUL to MOD, MULW, DIVM, DAA and DAS", test_products },
    { 'P', QUICK, "Jumps and conditions", "JMP to DJNZ, SET, each condition and flag", test_jumps },
    { 'P', QUICK, "Loads and stores", "LD to STTM and SWP over the three banks", test_loads },
    { 'P', QUICK, "Special registers", "writes and reads all nine, ports, EI, DI", test_special },
    { 'P', QUICK, "Traps and modes", "INT, what is refused, the page guard", test_traps },
    { 'P', QUICK, "Page map", "a page elsewhere, a missing, a protected one", test_map },
    { 'P', QUICK, "Exchange by threads", "three threads and SWP: no number gets lost", test_threads },
    { 'P', QUICK, "Pipeline and caches", "the same result in all 32 settings", test_features },
    { 'M', 0, "RAM, every trit", "each trit takes three levels, all addresses", test_ram },
    { 'M', QUICK, "RAM, addresses", "each word holds its own address", test_addresses },
    { 'M', QUICK, "RAM, march", "up and down through free RAM, address lines", test_march },
    { 'M', QUICK, "Upper RAM", "the same for the second block of memory", test_upper },
    { 'M', QUICK, "ROM", "two readers agree, and nothing can be written", test_rom },
    { 'M', 0, "Video memory", "each trit takes three levels", test_vram },
    { 'V', QUICK, "Video chip", "modes, start, cursor, 27 colours, frames", test_video },
    { 'V', 0, "Pictures on the screen", "two pictures to look at, read back", test_pictures },
    { 'V', 0, "Page flip", "two pictures change places between two frames", test_flip },
    { 'B', QUICK, "Interrupts and timer", "U9 and U10: ENABLE, tick, HLT wakes up", test_interrupts },
    { 'B', QUICK, "Second interrupt chip", "U24: lines 9 and 10, and who wins", test_second },
    { 'B', QUICK, "Counters", "three counters, a chain, line 7", test_counters },
    { 'B', QUICK, "Pins", "three levels on 18 pins, line 8", test_pins },
    { 'B', QUICK, "Wires on the header", "looks for wires on J10, pins and counters", test_wires },
    { 'B', QUICK, "Block mover", "copy, fill, search, rectangles", test_mover },
    { 'B', QUICK, "Disk, drive C", "reads each sector twice, writes a file", test_disk },
    { 'B', QUICK, "Disk, orders and limits", "registers, 14 wrong orders, writes a sector", test_orders },
    { 'B', QUICK, "Disk, copies by itself", "two sectors inside a file of its own, overlaps", test_copies },
    { 'B', QUICK, "Disk and bus together", "disk, block mover and interrupts at once", test_together },
    { 'B', 0, "Host bridge, drive H", "writes, reads and deletes a file on H:", test_host },
    { 'B', QUICK, "Clock and random numbers", "milliseconds, ranges, 1800 random words", test_clock },
    { 'B', QUICK, "Clock, setting and alarm", "sets, holds, rings; two midnights if not quick", test_alarm },
    { 'B', QUICK, "Secret numbers", "1800 words of port 97, none like the last", test_secret },
    { 'B', QUICK, "Keyboard and mouse", "ranges; WHEEL and EVENTS are empty once read", test_input },
    { 'B', ASKS, "Keys and a click", "asks you for three keys and a click", test_keys },
    { 'B', QUICK, "Sound", "registers of three voices, three notes", test_sound },
    { 'B', ASKS, "A tone to listen to", "asks you whether you hear it", test_tone },
    { 'B', QUICK, "Serial port", "nine trytes through its loopback", test_serial },
    { 'B', QUICK, "Network", "the sender takes its time; no cable needed", test_network },
    { 'B', QUICK, "Math chip", "U25: 8 orders against the library, line 11", test_math },
    { 'B', QUICK, "Binary coprocessor", "U27: orders against the library, CRC-32", test_binary },
};
#define TESTS (sizeof(tests) / sizeof(struct test))

static int count;                          /* errors of the test that runs */
static int skipped;
static char text[72];                      /* the first error, or the note */
static int in_window;                      /* /T: WIN reads the screen */
int quick;
int person;
static int passed[TESTS];                  /* the table */
static int wrong[TESTS];
static char *first_error[TESTS];

void fail(const char *format, ...)
{
    if (count++ == 0) {
        va_list args;
        va_start(args, format);
        vsnprintf(text, sizeof(text), format, args);
        va_end(args);
    }
}

void note(const char *format, ...)
{
    if (count == 0 && !skipped) {
        va_list args;
        va_start(args, format);
        vsnprintf(text, sizeof(text), format, args);
        va_end(args);
    }
}

void skip(const char *format, ...)
{
    if (count == 0) {
        va_list args;
        va_start(args, format);
        vsnprintf(text, sizeof(text), format, args);
        va_end(args);
        skipped = 1;
    }
}

int errors(void)
{
    return count;
}

void progress(int part, int whole)
{
    static int last;
    int percent = whole >= 1000 ? part / (whole / 100) : part * 100 / whole;
    if (in_window && percent != last) {
        last = percent;
        printf("\r=%d ", percent);
    }
}

static void run(const struct test *t)
{
    count = 0;
    skipped = 0;
    text[0] = 0;
    t->run();
}

static int has_word(const char *name, const char *word)
{
    int length = strlen(word);
    for (; *name; name++) {
        if (strnicmp(name, word, length) == 0) {
            return 1;
        }
    }
    return 0;
}

static int for_window(int number)
{
    if (number < 0 || number >= TESTS) {
        return 1;
    }
    in_window = 1;
    printf("=0 ");
    run(&tests[number]);
    if (count) {
        printf("\n!%d %s\n", count, text);
    } else {
        printf("\n%c%s\n", skipped ? '-' : '+', text);
    }
    return 0;
}

/* Part 0 is the whole list, part 1 its first 25 lines ... */
static void show_list(int part)
{
    int from = part > 0 ? 25 * part - 25 : 0;
    for (int i = from; i < TESTS && (part <= 0 || i < from + 25); i++) {
        /* WIN reads them from the screen, which has 25 lines: a new line after the last one would push out the first. */
        printf("%s%c%c%-28s%s", i > from ? "\n" : "", tests[i].group, tests[i].how == QUICK ? '*' : ' ', tests[i].name, tests[i].does);
    }
}

static int is_chosen(int i, const char *word)
{
    if (word[0] && !has_word(tests[i].name, word)) {
        return 0;
    }
    return !quick || tests[i].how == QUICK;
}

/* Two tests side by side, and then the first error of each that had one. */
static void show_table(const char *word)
{
    int column = 0;
    for (int i = 0; i < TESTS; i++) {
        char counts[30];
        if (!is_chosen(i, word)) {
            continue;
        }
        if (wrong[i]) {
            if (column) {
                printf("\n");
            }
            printf("%-27s%d ok, %d ERROR%s\n", tests[i].name, passed[i], wrong[i], wrong[i] == 1 ? "" : "S");
            column = 0;
            continue;
        }
        if (passed[i]) {
            sprintf(counts, "%d ok", passed[i]);
        } else {
            strcpy(counts, "left out");
        }
        printf(column ? "%-27s%s\n" : "%-27s%-13s", tests[i].name, counts);
        column = !column;
    }
    if (column) {
        printf("\n");
    }
}

static void show_errors(void)
{
    for (int i = 0; i < TESTS; i++) {
        if (first_error[i]) {
            printf("%s: %s\n", tests[i].name, first_error[i]);
        }
    }
}

int main(int argc, char **argv)
{
    char word[40];
    int rounds = 1;
    int chosen = 0;
    int done = 0;
    int left_out = 0;
    int bad = 0;
    asm(".equ __trusted, 1");              /* ports, all of the memory, and traps of its own */
    if (help_wanted(argc, argv, "DIAG")) {
        return 0;
    }
    if (argc >= 2 && argc <= 3 && stricmp(argv[1], "/L") == 0) {
        show_list(argc == 3 ? atoi(argv[2]) : 0);
        return 0;
    }
    if (argc >= 3 && stricmp(argv[1], "/T") == 0) {
        quick = argc == 4 && stricmp(argv[3], "/Q") == 0;
        return for_window(atoi(argv[2]));
    }
    word[0] = 0;
    for (int i = 1; i < argc; i++) {
        if (stricmp(argv[i], "/Q") == 0) {
            quick = 1;
        } else if (word[0] == 0 && isdigit(argv[i][0])) {
            rounds = atoi(argv[i]);
        } else {
            if (word[0]) {
                strlcat(word, " ", sizeof(word));
            }
            strlcat(word, argv[i], sizeof(word));
        }
    }
    for (int i = 0; i < TESTS; i++) {
        chosen += is_chosen(i, word);
    }
    if (chosen == 0) {
        fprintf(stderr, "There is no%s test with \"%s\" in its name. DIAG /L shows the names\n", quick ? " quick" : "", word);
        return 1;
    }
    person = rounds == 1 && isatty(0) && isatty(1);
    for (int round = 1; round <= rounds || rounds == 0; round++) {
        if (rounds != 1) {
            printf("Round %d\n", round);
        }
        for (int i = 0; i < TESTS; i++) {
            if (!is_chosen(i, word)) {
                continue;
            }
            printf("%-27s", tests[i].name);
            fflush(stdout);                /* what runs now shall be on the screen while it runs */
            run(&tests[i]);
            printf("%s%s\n", count ? "ERROR  " : skipped ? "left out: " : "ok  ", text);
            done++;
            if (count) {
                bad++;
                if (wrong[i]++ == 0) {
                    first_error[i] = strdup(text);
                }
            } else if (skipped) {
                left_out++;
            } else {
                passed[i]++;
            }
            if (rounds == 0 && isatty(0) && dos_readkey(KEY_NOWAIT) > 0) {
                rounds = round;
                break;
            }
        }
    }
    if (done > chosen) {
        show_table(word);
    }
    if (bad && done > 1) {
        show_errors();                     /* they may have left the screen long ago */
    }
    if (bad) {
        printf("%d tests, %d with errors, %d left out\n", done, bad, left_out);
    } else {
        printf("%d tests, no errors, %d left out\n", done, left_out);
    }
    return bad > 0;
}
