/* map.c - special registers, pages that lie somewhere else, and SWP, which nobody can interrupt. */
#include "step.h"
#include <thread.h>

#define MFS        -2
#define MAP        729                     /* trits in CFG */
#define GUARD      243
#define TRUSTED    -9                      /* step_flags of a program like this one, no interrupts */
#define ORDINARY   18                      /* and of an ordinary one */

/* ---------------------------------------------------------------- special registers */

/* Numbers as in an instruction. mask: the trits that it has. */
struct special { const char *name; int number; int mask; };

static const struct special specials[] = {
    { "SCR1", -4, MAX_WORD }, { "SCR0", -3, MAX_WORD }, { "EPC", 1, MAX_WORD }, { "EFL", 2, 40 },
    { "IVEC", 3, MAX_WORD - 364 }, { "CFG", 4, 1093 },
};
#define SPECIALS (sizeof(specials) / sizeof(struct special))

static int code(int op, int rd, int rs)
{
    return -6561 + op * 81 + (rd - 4) * 9 + rs - 4;
}

/* Three short instructions in one step: save it in C, write A to it, read it into B. Then the old value goes back. */
static void try_special(const struct special *s, int value)
{
    int number = s->number + 4;
    int old;
    prepare();
    step_in[A] = value;
    step_code[0] = code(MFS, C, number);
    step_code[1] = code(MTS, A, number);
    step_code[2] = code(MFS, B, number);
    expect_all();
    go();
    old = want[C] = step_out[C];
    want[B] = value @ s->mask;
    is_right(s->name, FELL);
    prepare();
    step_in[A] = old;
    put(FORM_R, MTS, A, number, 0);
    step_code[1] = code(MFS, B, number);
    expect_all();
    go();
    want[B] = s->number == 4 ? step_out[B] : old;          /* step_run() empties the caches with a trit that is not kept */
    is_right(s->name, FELL);
}

static void try_ports(int value)
{
    prepare();                             /* the block mover is at rest, and one of its registers holds any tryte */
    step_in[B] = MOVER_VALUE;
    step_in[A] = value;
    put(FORM_R, OUT, A, B, 0);
    step_code[1] = code(IN, C, B);
    expect_all();
    want[C] = value;
    go();
    is_right("OUT, IN", FELL);
    prepare();
    step_in[A] = -value;
    put(FORM_I, OUT, A, A, MOVER_VALUE);
    expect_all();
    go();
    is_right("OUT", FELL);
    prepare();
    put(FORM_I, IN, D, A, MOVER_VALUE);
    expect_all();
    want[D] = -value;
    go();
    is_right("IN", FELL);
}

void test_special(void)
{
    static const int patterns[] = { MAX_WORD, -MAX_WORD, 145282683, 0 };
    int enabled;
    int enabled2;
    int taken;
    alone();                               /* the kernel uses SCR0 and SCR1 when it is interrupted */
    for (int i = 0; i < SPECIALS; i++) {
        for (int n = 0; n < 4; n++) {
            try_special(&specials[i], patterns[n]);
        }
    }
    for (int flags = -4; flags <= 4; flags++) {
        prepare();
        step_in[A] = QUIET + flags;
        put(FORM_R, MTS, A, 4, 0);
        step_code[1] = code(MFS, B, 4);
        expect_all();
        want[B] = QUIET + flags;
        go();
        is_right("FLAGS", FELL) && same_flags("FLAGS", flags);
    }
    prepare();
    put(FORM_R, MFS, B, 3, 0);             /* CYC */
    step_code[2] = code(MFS, C, 3);
    expect_all();
    go();
    want[B] = step_out[B];
    want[C] = step_out[C];
    is_right("CYC", FELL);
    taken = step_out[C] - step_out[B];
    if (taken < 1 || taken > 100) {
        fail("CYC counts %d in two instructions, not 1 to 100", taken);
    }
    enabled = __in(PORT_ENABLE);           /* EI, but no line is enabled */
    enabled2 = __in(PORT_ENABLE2);
    __out(PORT_ENABLE, 0);
    __out(PORT_ENABLE2, 0);
    prepare();
    put(FORM_R, SEI, A, B, 0);             /* the number of B is + */
    step_code[1] = code(MFS, C, 4);
    step_code[2] = code(SEI, A, 3);           /* and -1 is DI */
    expect_all();
    want[C] = QUIET + 2 * FLAG_I;
    go();
    is_right("EI", FELL) && same_flags("DI", 0);
    __out(PORT_ENABLE, enabled);
    __out(PORT_ENABLE2, enabled2);
    prepare();
    put(FORM_R, 1, A, A, 0);
    expect_all();
    go();
    is_right("NOP", FELL) && same_flags("NOP", 0);
    try_ports(9841);
    try_ports(4711);
    __out(MOVER_VALUE, 0);
    interrupts_on();
    note("%d registers, FLAGS, CYC, EI, IN, OUT", SPECIALS);
}

/* ---------------------------------------------------------------- pages that lie somewhere else */

static int list[9];                        /* what step_run() puts into the guard */
static int listed;

static void enter(int page, int right, int frame)
{
    list[listed++] = page * PAGE + right;
    list[listed++] = frame;
    list[listed] = 0;
}

static void mapped(int mode)
{
    prepare();
    listed = 0;
    list[0] = 0;
    step_pages = list;
    step_features = (read_features() @ MAP) == MAP ? 0 : MAP;
    step_flags = mode;
}

static void missing(const char *name, int cause, int page)
{
    must_trap(name, cause, 0);
    if (step_path == TRAPPED && (step_cause >> 6) != page) {
        fail("%s: CAUSE has page %d, not %d", name, step_cause >> 6, page);
    }
}

static void is_value(const char *name, int got, int right)
{
    if (got != right) {
        fail("%s: %d, not %d", name, got, right);
    }
}

/* page and the next one have room in the guard; first and other are two frames of ours that are no neighbours in order. */
static void try_data(int page, int first, int other)
{
    int *there = (int *)(first * PAGE + 5);
    int address = page * PAGE + 5;
    char *low = (char *)(first * PAGE + 364);
    char *high = (char *)(other * PAGE - 364);
    int word = 4711 * 19683 - 1234;        /* tryte -1234, then 4711 */

    *there = 123456789;
    mapped(TRUSTED);
    enter(page, 0, first);
    step_in[B] = address;
    put(FORM_R, LD, C, B, 0);
    expect_all();
    want[C] = 123456789;
    go();
    is_right("LD, mapped", FELL);

    mapped(TRUSTED);
    enter(page, 1, first);
    step_in[B] = address;
    step_in[A] = -987654;
    put(FORM_R, ST, A, B, 0);
    expect_all();
    go();
    is_right("ST, mapped", FELL);
    is_value("ST, mapped, writes", *there, -987654);

    /* a word that begins in one page and ends in the next, and the two lie in two places */
    *low = -1234;
    *high = 4711;
    mapped(TRUSTED);
    enter(page, 0, first);
    enter(page + 1, 0, other);
    step_in[B] = page * PAGE + 364;
    put(FORM_R, LD, C, B, 0);
    expect_all();
    want[C] = word;
    go();
    is_right("LD over two mapped pages", FELL);

    for (int mode = TRUSTED; mode <= ORDINARY; mode += ORDINARY - TRUSTED) {
        mapped(mode);
        step_in[B] = address;
        put(FORM_R, LD, C, B, 0);
        missing("LD, not mapped", -4, page);

        mapped(mode);
        enter(page, 0, first);
        step_in[B] = address;
        put(FORM_R, ST, A, B, 0);
        missing("ST, mapped, read only", -5, page);
        is_value("A refused ST has written", *there, -987654);

        mapped(mode);
        enter(page, 0, first);
        step_in[B] = address;
        put(FORM_R, SWP, A, B, 0);
        missing("SWP, mapped, read only", -5, page);
        is_value("A refused SWP has written", *there, -987654);

        mapped(mode);
        enter(page, 1, first);             /* the second half of the word is missing */
        step_in[B] = page * PAGE + 364;
        put(FORM_R, ST, A, B, 0);
        missing("ST over two pages, one mapped", -4, page + 1);
        is_value("Half of a refused ST was written", *low, -1234);
    }
    if (read_features() @ GUARD) {         /* MAP alone checks as well */
        mapped(TRUSTED);
        step_features -= GUARD;
        step_in[B] = address;
        put(FORM_R, LD, C, B, 0);
        missing("LD, not mapped, GUARD off", -4, page);
    }
    /* Two pages with the same frame: what is written through one is seen through the other. */
    mapped(TRUSTED);
    enter(page, 1, first);
    enter(page + 1, 0, first);
    step_in[B] = address;
    step_in[D] = address + PAGE;
    step_in[A] = 31415926;
    put(FORM_R, ST, A, B, 0);
    step_code[1] = code(LD, C, D);
    expect_all();
    want[C] = 31415926;
    go();
    is_right("Two mapped pages, one frame", FELL);
}

/* step_left once more, but in a page far away that shows the frame in which it lies. */
static void try_code(int page)
{
    int target = (int)step_left - ((int)step_left >> 6) * PAGE + page * PAGE;
    mapped(TRUSTED);
    enter(page, 0, (int)step_left >> 6);
    enter(page + 1, 0, ((int)step_left >> 6) + 1);
    step_in[B] = target;
    put(FORM_R, JMP, B, 4, 0);
    expect_all();
    go();
    is_right("Code in a mapped page", WENT_LEFT);

    mapped(TRUSTED);
    step_in[B] = target;
    put(FORM_R, JMP, B, 4, 0);
    step_cause = 0;
    expect_all();
    go();
    if (step_path != TRAPPED || (step_cause @ 40) != -6) {
        fail("JMP to a page not mapped: trap %d, not -6", step_path == TRAPPED ? step_cause @ 40 : 0);
    } else if (step_epc != target || (step_cause >> 6) != page) {
        fail("JMP to a page not mapped: page %d, not %d", step_cause >> 6, page);
    }
}

void test_map(void)
{
    char *block = malloc(4 * PAGE);
    int frame = ((int)block + 364 + PAGE - 1) / PAGE;
    int page = 100000;
    if (block == NULL) {
        skip("too little memory is free");
        return;
    }
    for (int i = 0; i < 9; i++) {
        for (page++; !is_free_set(page) || !is_free_set(page + 1); page++) {
        }
        try_data(page, frame + 2 * (i % 2), frame + 2 - 2 * (i % 2));
        try_code(page - 207000);           /* the same two sets */
        progress(i, 9);
    }
    free(block);
    note("pages elsewhere, missing, protected");
}

/* ---------------------------------------------------------------- SWP */

/* Three threads exchange what they have for what lies in one cell, again and again. Whatever happens in between, each of
   the four numbers must still be there once at the end. If reading and writing were two steps, one would get lost. */
static int cell;
static int times;

static int exchange(void *place)
{
    int mine = *(int *)place;
    for (int i = 0; i < times; i++) {
        mine = __swap(&cell, mine);
    }
    *(int *)place = mine;
    return 0;
}

void test_threads(void)
{
    int have[4] = { 1, 10, 100, 1000 };
    int first;
    int second;
    int sum;
    times = quick ? 20000 : 200000;
    cell = have[3];
    first = thread_start(exchange, &have[0]);
    second = thread_start(exchange, &have[1]);
    exchange(&have[2]);
    if (first > 0) {
        thread_join(first);
    }
    if (second > 0) {
        thread_join(second);
    }
    if (first <= 0 || second <= 0) {
        skip("no room for two more threads");
        return;
    }
    have[3] = cell;
    sum = have[0] + have[1] + have[2] + have[3];
    if (sum != 1111) {
        fail("SWP has lost a number: the sum is %d, not 1111", sum);
    }
    note("%d exchanges, nothing lost", 3 * times);
}
