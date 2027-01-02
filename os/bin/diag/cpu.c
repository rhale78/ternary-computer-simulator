/* cpu.c - the tests of the processor. Each instruction runs alone between two pictures of all registers (step.asm), so
   what it should have left alone is checked as well. */
#include "step.h"

extern int diag_vectors[];                 /* vectors.asm */

static const char *const registers[REGISTERS] = { "SP", "FP", "Y", "X", "A", "B", "C", "D", "E" };
static const char *const names[] = { "MOV", "ADD", "SUB", "ADC", "SBB", "CMP", "NEG", "ABS", "SGN", "AND", "OR", "XOR", "MSK",
    "SHL", "SHR", "ROL", "NTI", "PTI", "MUL", "MULH", "DIV", "MOD", "SET", "CNS", "DAA", "DAS", "DOT" };      /* from 5 on */

int want[REGISTERS];
static char table[2 * PAGE];               /* room for 81 vectors at a multiple of 729 */

/* The number of a register is its index in the arrays; in an instruction it is 4 less. */
void put(int form, int op, int rd, int rs, int immediate)
{
    step_code[0] = form * 6561 + op * 81 + (rd - 4) * 9 + rs - 4;
    step_code[1] = NOP_CODE;
    step_code[2] = NOP_CODE;
    if (form == FORM_I) {
        step_code[1] = immediate;
    } else if (form == FORM_L) {
        *(int *)(step_code + 1) = immediate;
    }
}

/* Every register gets a number of its own, and all vectors lead to step_trap. */
void prepare(void)
{
    if (step_vectors == 0) {
        int centre = ((int)table + 364 + 728) / 729 * 729;
        for (int i = -40; i <= 40; i++) {
            char *slot = (char *)centre + 9 * i;
            slot[0] = 6561 + JMP * 81;
            *(int *)(slot + 1) = (int)step_trap - (int)(slot + 3);
        }
        step_vectors = centre;
    }
    for (int i = 0; i < REGISTERS; i++) {
        step_in[i] = 20000003 * (i - 4) + 1111;
    }
    step_flags = QUIET;
    step_guard = 0;
    step_pages = NULL;
    step_features = 0;
}

void go(void)
{
    step_path = 99;
    step_run();
}

void expect_all(void)
{
    for (int i = 0; i < REGISTERS; i++) {
        want[i] = step_in[i];
    }
}

/* 1 when the step went where it should and all registers are right. */
int is_right(const char *name, int path)
{
    if (step_path != path) {
        if (step_path == TRAPPED) {
            fail("%s: trap %d, page %d", name, step_cause @ 40, step_cause >> 6);
        } else {
            fail("%s went the wrong way", name);
        }
        return 0;
    }
    for (int i = 0; i < REGISTERS; i++) {
        if (step_out[i] != want[i]) {
            fail("%s: %s is %d, not %d", name, registers[i], step_out[i], want[i]);
            return 0;
        }
    }
    return 1;
}

int same_flags(const char *name, int flags)
{
    if (step_after - QUIET != flags) {
        fail("%s: S and C are %d, not %d", name, step_after - QUIET, flags);
        return 0;
    }
    return 1;
}

/* ---------------------------------------------------------------- what calculates */

static int has_form(int op, int form)
{
    if (form == FORM_R) {
        return 1;
    }
    if (op >= 18 && op <= 20) {
        return form == FORM_I;
    }
    return op <= CMP || op >= 14 && op <= 17 || op >= 23 && op <= MOD || op == 28 || op == 31;
}

static void run_case(const int *v, int form, int n)
{
    int op = v[0];
    int rd = n % 9;
    int rs = form == FORM_R ? (rd + 1 + n / 9 % 8) % 9 : n / 9 % 9;
    const char *name = names[op - 5];
    prepare();
    if (form == FORM_R) {
        step_in[rd] = v[1];
        step_in[rs] = v[2];
        put(form, op, rd, rs, 0);
    } else {
        if (op != MOV) {
            step_in[rs] = v[1];
        }
        put(form, op, op == CMP ? A : rd, op == MOV ? A : rs, v[2]);
    }
    step_flags = QUIET + v[3];
    expect_all();
    if (op != CMP) {
        want[rd] = v[4];
    }
    go();
    is_right(name, FELL) && same_flags(name, v[5]);
}

/* All cases of the operations from `first` to `last` and of `more`, in every form and with every pair of registers. */
static void run_cases(int first, int last, int more, int another)
{
    int n = 0;
    for (const int *v = diag_vectors; v[0]; v += 6) {
        if ((v[0] < first || v[0] > last) && v[0] != more && v[0] != another) {
            continue;
        }
        for (int form = FORM_R; form <= FORM_L; form++) {
            if (has_form(v[0], form) && (form != FORM_I || v[2] >= -9841 && v[2] <= 9841)) {
                run_case(v, form, n++);
            }
        }
        progress(n, 700);
    }
    note("%d cases", n);
}

/* And what must be true for any two numbers. */
static int one, two;

void test_arithmetic(void)
{
    run_cases(5, 13, 0, 0);
    for (int i = 0; i < 300; i++) {
        one = dos_random();
        two = dos_random();
        if (one + two - two != one || one - two != -(two - one) || (one <=> two) != -(two <=> one)) {
            fail("ADD and SUB do not agree for %d and %d", one, two);
        }
    }
}

void test_logic(void)
{
    run_cases(14, 22, 28, 31);
    for (int i = 0; i < 300; i++) {
        one = dos_random();
        two = dos_random();
        if ((one ^ two ^ two ^ two) != one || -(one & two) != (-one | -two) || (one @ two) != (two @ one)) {
            fail("AND, OR, XOR and MSK do not agree for %d and %d", one, two);
        }
    }
}

/* MULW and DIVM: rs and rd in, and a result for each of them. In one register there is room for the one of rd only. */
static void run_pair(const char *name, int op, int n)
{
    int rd = n % 9;
    int rs = n / 9 % 9;
    int rest;
    prepare();
    step_in[rs] = dos_random();
    step_in[rd] = dos_random() >> n % 14 | 1;
    one = step_in[rs];
    two = step_in[rd];
    put(FORM_R, op, rd, rs, 0);
    expect_all();
    rest = op == MULW ? __mulh(one, two) : one % two;
    want[rs] = rest;
    want[rd] = op == MULW ? one * two : one / two;
    go();
    is_right(name, FELL) && same_flags(name, rest <=> 0);
}

void test_products(void)
{
    run_cases(23, 26, 29, 30);
    for (int i = 0; i < 162; i++) {
        run_pair("MULW", MULW, i);
        run_pair("DIVM", DIVM, i);
    }
    for (int i = 0; i < 300; i++) {
        one = dos_random();
        two = dos_random() >> i % 14;
        if (one * two != two * one || __mulh(one, two) != __mulh(two, one)) {
            fail("MUL gives two answers for %d and %d", one, two);
        }
        if (two && (one / two * two + one % two != one || abs(one % two) >= abs(two))) {
            fail("DIV and MOD do not agree for %d and %d", one, two);
        }
    }
}

/* ---------------------------------------------------------------- jumps */

static int holds(int condition, int s, int c)
{
    switch (condition) {
    case -4: return s != -1;
    case -3: return s != 0;
    case -2: return s != 1;
    case -1: return c == 0;
    case 0:  return 1;
    case 1:  return c != 0;
    case 2:  return s == -1;
    case 3:  return s == 0;
    }
    return s == 1;
}

static int stack[9];

/* JMP, CALL and RET with one condition and one pair of flags, and SET, which asks the same question. */
static void run_condition(int condition, int s, int c, int n)
{
    int yes = holds(condition, s, c);
    int rs = condition + 4;
    int flags = s + 3 * c;
    for (int form = FORM_R; form <= FORM_L; form++) {
        int length = 2 + form;
        int there = form == FORM_R ? 0 : (int)step_right - (int)step_code - length;
        int rd = form == FORM_R ? n % 9 : A;
        prepare();
        step_flags = QUIET + flags;
        if (form == FORM_R) {
            step_in[rd] = (int)step_right;
        }
        put(form, JMP, rd, rs, there);
        expect_all();
        go();
        is_right("JMP", yes ? WENT_RIGHT : FELL) && same_flags("JMP", flags);

        if (form == FORM_R) {
            step_in[rd] = 5;
            rd = 1 + n % 8;                /* not SP */
            step_in[rd] = (int)step_right;
        }
        step_in[SP] = (int)&stack[4];
        stack[3] = 77;
        stack[4] = 78;
        put(form, CALL, rd, rs, there);
        expect_all();
        want[SP] -= 2 * yes;
        go();
        if (is_right("CALL", yes ? WENT_RIGHT : FELL) && same_flags("CALL", flags)
            && (stack[3] != (yes ? (int)step_code + length : 77) || stack[4] != 78)) {
            fail("CALL: the stack is wrong");
        }
    }
    prepare();
    step_flags = QUIET + flags;
    step_in[SP] = (int)&stack[4];
    stack[4] = (int)step_right;
    put(FORM_R, RET, A, rs, 0);
    expect_all();
    want[SP] += 2 * yes;
    go();
    is_right("RET", yes ? WENT_RIGHT : FELL) && same_flags("RET", flags);

    prepare();
    step_flags = QUIET + flags;
    put(FORM_R, SET, n % 9, rs, 0);
    expect_all();
    want[n % 9] = yes;
    go();
    is_right("SET", FELL) && same_flags("SET", flags);
}

void test_jumps(void)
{
    static const int counts[] = { 5, 2, 1, 0, -1, MAX_WORD, -MAX_WORD };
    int n = 0;
    for (int condition = -4; condition <= 4; condition++) {
        for (int s = -1; s <= 1; s++) {
            for (int c = -1; c <= 1; c++) {
                run_condition(condition, s, c, n++);
            }
        }
        progress(n, 90);
    }
    for (int s = -1; s <= 1; s++) {
        prepare();
        step_flags = QUIET + s;
        put(FORM_L, BR3, A, A, 0);
        step_code[1] = (int)step_left - (int)step_code - 3;
        step_code[2] = (int)step_right - (int)step_code - 3;
        expect_all();
        go();
        is_right("BR3", s) && same_flags("BR3", s);
    }
    for (int i = 0; i < 7; i++) {
        for (int rd = 0; rd < REGISTERS; rd++) {
            int form = rd % 2;
            prepare();
            step_flags = QUIET - 4;
            step_in[rd] = counts[i];
            put(form, DJNZ, rd, A, (int)step_right - (int)step_code - 2 - form);
            expect_all();
            want[rd] = counts[i] == -MAX_WORD ? MAX_WORD : counts[i] - 1;
            go();
            is_right("DJNZ", counts[i] == 1 ? FELL : WENT_RIGHT) && same_flags("DJNZ", -4);
        }
    }
    note("%d conditions, BR3, DJNZ", n);
}

/* ---------------------------------------------------------------- loads and stores */

struct access { const char *name; char op; char store; char size; char step; char absolute; };     /* store 2: and loads too */

static const struct access accesses[] = {
    { "LD", LD, 0, 2, 0, 0 },      { "ST", ST, 1, 2, 0, 0 },      { "LDT", LDT, 0, 1, 0, 0 },    { "STT", STT, 1, 1, 0, 0 },
    { "LDA", LDA, 0, 2, 0, 1 },    { "STA", STA, 1, 2, 0, 1 },    { "LDTA", LDTA, 0, 1, 0, 1 },  { "STTA", STTA, 1, 1, 0, 1 },
    { "LDP", LDP, 0, 2, 1, 0 },    { "STP", STP, 1, 2, 1, 0 },    { "LDM", LDM, 0, 2, -1, 0 },   { "STM", STM, 1, 2, -1, 0 },
    { "LDTP", LDTP, 0, 1, 1, 0 },  { "STTP", STTP, 1, 1, 1, 0 },  { "LDTM", LDTM, 0, 1, -1, 0 }, { "STTM", STTM, 1, 1, -1, 0 },
    { "SWP", SWP, 2, 2, 0, 0 },
};
#define ACCESSES (sizeof(accesses) / sizeof(struct access))
#define PLACE 12

static void run_access(const struct access *a, int form, int place, int rd, int rs)
{
    static char memory[PLACE];
    static char after[PLACE];
    static const int far[3] = { 0, -9000, 100000000 };
    int address = (int)&memory[place];
    int offset = a->absolute ? address : far[form + 1];
    int value;
    prepare();
    for (int i = 0; i < PLACE; i++) {
        memory[i] = after[i] = 1000 * i - 5003;
    }
    if (!a->absolute) {
        step_in[rs] = address - offset - (a->step < 0 ? -a->size : 0);
    }
    put(form, a->op, rd, a->absolute ? A : rs, offset);
    expect_all();
    if (a->step) {
        want[rs] += a->step * a->size;
    }
    value = a->size == 2 ? *(int *)&memory[place] : memory[place];
    if (a->store != 1) {
        want[rd] = value;                  /* also when it is the register with the address */
    }
    if (a->store) {
        if (a->size == 2) {
            *(int *)&after[place] = step_in[rd];
        } else {
            after[place] = step_in[rd];
        }
    }
    go();
    if (is_right(a->name, FELL) && same_flags(a->name, 0)) {
        for (int i = 0; i < PLACE; i++) {
            if (memory[i] != after[i]) {
                fail("%s: %d in memory, not %d, %d places away", a->name, memory[i], after[i], i - place);
                break;
            }
        }
    }
}

void test_loads(void)
{
    int n = 0;
    for (int i = 0; i < ACCESSES; i++) {
        const struct access *a = &accesses[i];
        for (int form = FORM_R; form <= FORM_L; form++) {
            if (a->step && form != FORM_R || a->absolute && form != FORM_L) {
                continue;
            }
            for (int pair = 0; pair < 81; pair += 4) {       /* 4 and 81 have no common factor, so all registers get their turn */
                run_access(a, form, 4 + n % 3, pair % 9, pair / 9);
                n++;
            }
        }
        progress(i, ACCESSES);
    }
    note("%d accesses, all three banks", n);
}

/* ---------------------------------------------------------------- traps and modes */

void must_trap(const char *name, int cause, int length)
{
    int flags = step_flags;
    step_epc = 0;
    step_efl = 0;
    step_cause = 0;
    expect_all();
    go();
    if (step_path != TRAPPED) {
        fail("%s: no trap %d", name, cause);
    } else if ((step_cause @ 40) != cause) {
        fail("%s: trap %d, not %d", name, step_cause @ 40, cause);
    } else if (step_epc != (int)step_code + length) {
        fail("%s: EPC is wrong by %d", name, step_epc - (int)step_code - length);
    } else if (step_efl != flags || step_after >> 2 != -4) {
        fail("%s: the flags of the trap are wrong", name);
    } else {
        is_right(name, TRAPPED);
    }
}

static void test_refused(const char *name, int form, int op, int rd, int rs, int immediate)
{
    prepare();
    step_flags = -FLAG_KERNEL - FLAG_I;    /* an ordinary program */
    put(form, op, rd, rs, immediate);
    must_trap(name, -3, 0);
}

/* The guard has nine sets of three entries, and the lowest two trits of a page choose the set. step_run() needs up to four
   pages itself. A page of another set cannot push one of them out. (Until 2026-12-26 there were 27 sets of one.)
   The large guard has 27 sets of three. Two pages in different sets of the nine are in different sets of the 27 as well. */
int is_free_set(int page)
{
    int used[4];
    used[0] = (int)step_in;
    used[1] = (int)step_in + 71;       /* the last tryte of old_vectors, see step.asm */
    used[2] = (int)step_code;
    used[3] = (int)step_end;
    for (int i = 0; i < 4; i++) {
        if (((page - (used[i] >> 6)) @ 4) == 0) {
            return 0;
        }
    }
    return 1;
}

/* A page that the guard does not know, and one that is read only. */
static void test_guard(int mode)
{
    char *pages = malloc(4 * PAGE);
    int address = 0;
    if (pages == NULL) {
        return;
    }
    for (int i = 1; i < 3 && address == 0; i++) {
        int page = ((int)pages + 364) / PAGE + i;
        if (is_free_set(page)) {
            address = page * PAGE;
        }
    }
    for (int store = 0; store <= 1 && address; store++) {
        prepare();
        step_flags = mode;
        step_in[B] = address;
        put(FORM_R, store ? ST : LD, A, B, 0);
        must_trap(store ? "ST to an unknown page" : "LD from an unknown page", -4, 0);
        if (step_cause - (step_cause @ 40) != address) {
            fail("CAUSE has page %d, not %d", step_cause >> 6, address >> 6);
        }
    }
    if (address) {
        *(int *)address = 4711;
        prepare();
        step_flags = mode;
        step_guard = address;              /* the right is 0 */
        step_in[B] = address;
        put(FORM_R, ST, A, B, 0);
        must_trap("ST to a read-only page", -5, 0);
        if (*(int *)address != 4711) {
            fail("ST to a read-only page has written");
        }
    }
    free(pages);
}

void test_traps(void)
{
    prepare();
    put(FORM_I, 0, A, A, 0);
    must_trap("Cleared memory", -1, 0);
    prepare();
    put(FORM_R, 40, A, A, 0);
    must_trap("An illegal instruction", -1, 0);
    prepare();
    put(FORM_L, HLT, A, A, 0);
    must_trap("An illegal form", -1, 0);
    for (int form = FORM_R; form <= FORM_L; form++) {
        prepare();
        step_in[B] = 0;
        put(form, DIV, A, B, 0);
        must_trap("DIV by zero", -2, 0);
        prepare();
        step_in[B] = 0;
        put(form, MOD, A, B, 0);
        must_trap("MOD by zero", -2, 0);
    }
    for (int i = 1; i <= 40; i++) {
        prepare();
        step_flags = QUIET + i % 9 - 4;
        put(FORM_I, INT, A, A, i);
        must_trap("INT", i, 2);
        progress(i, 60);
    }
    test_refused("HLT", FORM_R, HLT, A, A, 0);
    test_refused("RETI", FORM_R, RETI, A, A, 0);
    test_refused("EI", FORM_R, SEI, A, B, 0);
    test_refused("MTS", FORM_R, MTS, A, A, 0);
    test_refused("IN", FORM_I, IN, A, A, 101);
    test_refused("OUT", FORM_I, OUT, A, A, 100);
    test_guard(-FLAG_I);
    test_guard(-FLAG_KERNEL - FLAG_I);
    for (int flags = -4; flags <= 4; flags++) {
        prepare();
        step_epc = (int)step_right;
        step_efl = QUIET + flags;
        put(FORM_R, RETI, A, A, 0);
        expect_all();
        go();
        is_right("RETI", WENT_RIGHT) && same_flags("RETI", flags);
    }
    note("40 INT, refusals, page guard");
}

int own_interrupt(int line)
{
    prepare();
    step_flags = FLAG_KERNEL + FLAG_I;
    put(FORM_R, 1, A, A, 0);
    go();
    return step_path == TRAPPED && (step_cause @ 40) == -10 - line;
}

int own_halt(int line)
{
    prepare();
    step_flags = FLAG_KERNEL + FLAG_I;
    put(FORM_R, HLT, A, A, 0);
    go();
    return step_path == TRAPPED && (step_cause @ 40) == -10 - line && step_epc == (int)step_code + 1;
}

/* ---------------------------------------------------------------- pipeline and caches */

static int cells[1000];                    /* more than the small data cache holds */

static int follow(int n, int by)
{
    return n < 2 ? by : follow(n - 1, by) + follow(n - 2, -by);
}

/* Something of everything: dependent instructions, loads that are needed at once, branches either way, calls. */
static int work(void)
{
    int sum = 1;
    for (int i = 0; i < 1000; i++) {
        cells[i] = sum;
        sum = sum * 7 + i;
        if (__trit(sum, 3) > 0) {
            sum -= cells[i / 2];
        } else if (sum % 5 == 1) {
            sum ^= cells[i];
        }
    }
    for (int i = 0; i < 1000; i += 3) {
        cells[i] += cells[999 - i];
        sum += cells[i] >> 2;
    }
    return sum + follow(9, sum);
}

void test_features(void)
{
    int before = read_features();
    int others = before - (before @ 121);
    int right = 0;
    int slowest = 0;
    int fastest = MAX_WORD;
    for (int i = 0; i < 32; i++) {
        int features = 0;
        int answer;
        int took;
        for (int rest = i, weight = 1; rest; rest /= 2, weight *= 3) {
            features += rest % 2 * weight;
        }
        interrupts_off();
        write_features(others + features + 6561);
        took = read_cycles();
        answer = work();
        took = read_cycles() - took;
        write_features(before + 6561);
        interrupts_on();
        if (i == 0) {
            right = answer;
        } else if (answer != right) {
            fail("Another result with%s%s%s%s%s", features @ 1 ? " pipeline" : "", features @ 3 ? " forwarding" : "",
                 features @ 9 ? " prediction" : "", features @ 27 ? " I-cache" : "", features @ 81 ? " D-cache" : "");
        }
        if (took <= 0) {
            fail("The cycle counter does not count");
        }
        slowest = took > slowest ? took : slowest;
        fastest = took < fastest ? took : fastest;
        progress(i, 32);
    }
    note("32 combinations, up to %d.%d times as fast", slowest / fastest, slowest * 10 / fastest % 10);
}
