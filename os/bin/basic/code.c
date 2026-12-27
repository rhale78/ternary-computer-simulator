/* code.c - puts the code together, one word after the other, and improves it a little on the way. */
#include "basic.h"

int code[CODE_SIZE];
int here;
int program_end;
int compiled;

static int last = -1;                  /* where the last instruction begins, -1 when it must stay as it is */
static int previous = -1;              /* and the one before it */

void emit(int word)
{
    if (here >= CODE_SIZE - 1) {
        fail("The program is too long");
    }
    code[here++] = word;
}

void emit_op(int op)
{
    previous = last;
    last = here;
    emit(op);
}

void emit1(int op, int a)
{
    emit_op(op);
    emit(a);
}

void emit_do(action what)
{
    emit1(O_DO, (int)what);
}

void no_fold(void)
{
    last = -1;
}

/* --- where statements begin and end --- in the order of the code */

int marking;
static int *marks;
static int mark_count;
static int mark_room;

void marks_begin(int wanted)
{
    marking = wanted;
    mark_count = 0;
}

void mark(void)
{
    if (!marking) {
        return;
    }
    if (mark_count && marks[mark_count - 1] == here) {
        return;
    }
    if (mark_count == mark_room) {
        int *more = realloc(marks, (mark_room + 729) * sizeof(int));
        if (more == NULL) {
            fail("There is not enough memory for this program");
        }
        marks = more;
        mark_room += 729;
    }
    marks[mark_count++] = here;
    no_fold();
}

int mark_around(int at, int behind)
{
    int low = 0;
    int high = mark_count - 1;
    while (low < high) {               /* the last one up to this place */
        int middle = (low + high + 1) / 2;
        if (marks[middle] <= at) {
            low = middle;
        } else {
            high = middle - 1;
        }
    }
    return marks[behind && low < mark_count - 1 ? low + 1 : low];
}

static int last_is(int op)
{
    return last >= 0 && code[last] == op;
}

/* An IF that follows a comparison: one instruction does both, which saves a third of the time of a loop. */
static void emit_test(int op)
{
    if (op == O_UNLESS && last_is(O_COMPARE)) {
        code[last] = O_UNLESSCOMPARE;
    } else {
        emit_op(op);
    }
}

int emit_jump(int op)
{
    emit_test(op);
    emit(0);
    last = -1;
    return here - 1;
}

void land(int place)
{
    code[place] = (int)&code[here];
    last = -1;
}

/* Jumps to one place that is still open form a chain: each holds the position of the one before. */
void chain(int op, int *list)
{
    emit_test(op);
    emit(*list);
    *list = here - 1;
    last = -1;
}

void land_all(int list)
{
    while (list) {
        int before = code[list];
        code[list] = (int)&code[here];
        list = before;
    }
    last = -1;
}

/* Constants are converted here and not each time the program comes by. */
void convert(int from, int to)
{
    if (from == to) {
        return;
    }
    if (checking && from != NOTHING) {
        return;
    }
    if (from == TEXT || to == TEXT || from == NOTHING) {
        fail(to == TEXT ? "I expected a text here, not a number" : "I expected a number here, not a text");
    }
    if (to == REAL) {
        if (last_is(O_PUSH)) {
            union cell value;
            real_from(&value.real, code[last + 1]);
            here = last;
            last = -1;
            emit_op(O_PUSHREAL);
            emit(value.whole);
            emit(((int *)&value)[1]);
        } else {
            emit_op(O_TOREAL);
        }
    } else if (last_is(O_PUSHREAL)) {
        int whole = real_whole((struct real *)&code[last + 1]);
        here = last;
        last = -1;
        emit1(O_PUSH, whole);
    } else {
        emit_op(O_TOWHOLE);
    }
}

/* The sign of the value on top is turned around. */
void negate(int type)
{
    if (type == TEXT) {
        if (checking) {
            return;
        }
        fail("A text has no sign");
    }
    if (last_is(O_PUSH)) {
        code[last + 1] = -code[last + 1];
    } else if (last_is(O_PUSHREAL)) {
        real_neg((struct real *)&code[last + 1]);
    } else {
        emit_op(type == REAL ? O_NEGREAL : O_NEG);
    }
}

/* 2 * 3 is worked out here, once. Two whole constants may have a result that is too large for a word; it is a real
   then. Returns the type of the result, or NOTHING when the values are not constants. */
int fold(int op)
{
    int a;
    int b;
    int result;
    int wrong;
    struct real sum;
    struct real other;
    if (!last_is(O_PUSH) || previous < 0 || code[previous] != O_PUSH) {
        return NOTHING;
    }
    a = code[previous + 1];
    b = code[last + 1];
    if (op == O_MUL) {
        result = a * b;
        wrong = __mulh(a, b) != 0;
    } else {
        result = op == O_ADD ? a + b : a - b;
        wrong = (op == O_ADD ? result <=> a : a <=> result) != (b <=> 0);
    }
    here = previous;
    last = -1;
    if (!wrong) {
        emit1(O_PUSH, result);
        return WHOLE;
    }
    real_from(&sum, a);
    real_from(&other, b);
    if (op == O_MUL) {
        real_mul(&sum, &other);
    } else if (op == O_ADD) {
        real_add(&sum, &other);
    } else {
        real_sub(&sum, &other);
    }
    emit_op(O_PUSHREAL);
    emit(((int *)&sum)[0]);
    emit(((int *)&sum)[1]);
    return REAL;
}
