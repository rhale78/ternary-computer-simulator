/* run.c - the machine that carries the code out.

   It has a program counter (pc), a stack of values (sp points at the top one) and, inside a SUB, a frame (bp): the
   parameters and local variables, which are simply the lower part of the stack. The types of all values are known
   since the translation, so that no instruction has to look what it got. */
#include "basic.h"

#define MOST_FRAMES 1000
#define MOST_GOSUBS 1000
#define MARGIN      810                /* cells an expression may need: 30 brackets with 18 values and 9 operators each */
#define PATIENCE    9                  /* jumps back between two looks at the clock */

struct frame {
    int *pc;
    union cell *bp;
    int gosubs;                        /* a RETURN cannot leave the SUB */
    int channel;                       /* a FUNCTION in a PRINT # writes to the screen, and the PRINT # goes on after it */
    int *handler;                      /* ON LOCAL ERROR GOTO in this SUB: as in struct machine */
    int *failed;
    int gosubs_then;
};

struct machine machine;
int *now;
int can_continue;
int trace_on;
int error_code;
int error_line;
int watching;
int (*at_statement)(int where);
int *statement_now;

static union cell stack[STACK_CELLS];
static struct frame frames[MOST_FRAMES];
static int *gosubs[MOST_GOSUBS];

/* A variable is given by its address, or by minus its place in the frame. */
#define CELL(ref) ((ref) > 0 ? (union cell *)(ref) : bp - (ref))
#define JUMP(at)  (pc = (int *)(at))

void machine_reset(void)
{
    machine.sp = stack;
    machine.bp = stack;
    machine.frames = 0;
    machine.gosubs = 0;
    machine.handler = NULL;
    machine.failed = NULL;
    can_continue = 0;
    events_reset();
}

int line_of(int *pc)
{
    int at = pc - code;
    int low = 0;
    int high = line_count - 1;
    if (!compiled || at >= program_end || line_count == 0) {
        return -1;
    }
    while (low < high) {               /* the last line that begins at or before this place */
        int middle = (low + high + 1) / 2;
        if (lines[middle].code <= at) {
            low = middle;
        } else {
            high = middle - 1;
        }
    }
    return low;
}

static void overflow(void)
{
    fail("The result is too large for whole numbers (193710244 is the limit)");
}

static struct array *array_of(union cell *variable, int type, int dims)
{
    static const int usual[8] = { 0, 10, 0, 10, 0, 10, 0, 10 };
    if (variable->array == NULL) {     /* used without DIM: 0 to 10 */
        variable->array = array_new(type, dims, usual);
    }
    return variable->array;
}

static struct routine *routine_of(struct frame *f)
{
    return (struct routine *)f->pc[-1];
}

int running_routine(int depth)
{
    int i = machine.frames - 1 - depth;
    return i < 0 ? 0 : routine_of(&frames[i]) - routines;
}

int calling_line(int depth)
{
    int i = machine.frames - 1 - depth;
    return i < 0 ? -1 : line_of(frames[i].pc - 1);
}

/* The height that the stack has between two statements of the running SUB. */
void machine_settle(void)
{
    machine.sp = stack;
    if (machine.frames) {              /* behind O_ENTER stand the parameters and the size of the frame */
        machine.sp = machine.bp + code[routine_of(&frames[machine.frames - 1])->code + 2] - 1;
    }
}

/* Does a FUNCTION run? Then an expression waits for its value, and there may be addresses in it. */
static int inside_function(void)
{
    for (int i = 0; i < machine.frames; i++) {
        if (routine_of(&frames[i])->type != NOTHING) {
            return 1;
        }
    }
    return 0;
}

/* The cell behind the end of a FOR holds its step. A step of 0 is allowed, but not a loop that has never begun: FOR
   leaves a mark, the second word of a 0, for NEXT to look at. */
static void check_begun(int mark)
{
    if (mark == 0) {
        fail("This NEXT was reached without its FOR");
    }
}

/* --- ON ERROR and RESUME --- */

static int error_code_given;           /* by ERROR n */

/* The SUB that a place in the code belongs to, 0: the main program */
static int line_owner(int at)
{
    return routine_at(line_of((int *)at));
}

static char error_text[243];           /* for ON ERROR GOTO 0 in the lines that look after an error */

/* The running SUB ends without its END SUB. Its texts and arrays are given back as that would do it. */
static void leave_routine(void)
{
    struct frame *f = &frames[--machine.frames];
    int owner = routine_of(f) - routines;
    for (int i = 0; i < name_count; i++) {
        struct name *n = &names[i];
        union cell *cell = machine.bp - n->ref;
        if (n->owner == owner && !n->borrowed && n->ref <= 0 && n->kind != N_TYPE) {
            if (n->kind == N_ARRAY) {
                array_free(cell->array);
            } else if (n->type == TEXT) {
                text_drop(cell->text);
            }
        }
    }
    machine.bp = f->bp;
    machine.gosubs = f->gosubs;
}

/* The nearest running SUB with an ON LOCAL ERROR takes the error. The SUBs that it has called are left, and for RESUME it is
   the call that has failed. Returns 0 when there is none. */
static int trap_local(void)
{
    struct frame *f;
    int depth = machine.frames;
    while (depth && (!frames[depth - 1].handler || frames[depth - 1].failed)) {
        depth--;
    }
    if (depth == 0) {
        return 0;
    }
    while (machine.frames > depth) {
        now = frames[machine.frames - 1].pc - 2;
        leave_routine();
    }
    events_returned();
    f = &frames[depth - 1];
    f->gosubs_then = machine.gosubs;
    channel = 0;
    machine_settle();
    if (f->handler == (int *)GO_ON) {
        machine.pc = &code[mark_around(now - code, 1)];
    } else {
        f->failed = now;
        machine.pc = f->handler;
    }
    return 1;
}

/* An error has ended run() with a longjmp. When the program looks after errors itself, the machine is put in order: what
   the statement had on the stack is gone, the variables of the running SUB are not. */
static int trap(void)
{
    int line = line_of(now);
    int local;                         /* a SUB looks after its errors itself */
    if (line < 0) {
        return 0;
    }
    local = 0;
    for (int i = 0; i < machine.frames; i++) {
        local |= frames[i].handler && !frames[i].failed;
    }
    if (!local && (machine.handler == NULL || machine.failed)) {
        return 0;
    }
    for (int i = 0; i < machine.frames; i++) {
        if (frames[i].pc >= &code[program_end]) {
            return 0;                  /* the SUB was called at the prompt and not by the program */
        }
    }
    if (*now == O_ENTER) {             /* no room for the variables of a SUB: it is the call that has failed */
        machine.frames--;
        now = frames[machine.frames].pc - 2;
    }
    strlcpy(error_text, last_message(), sizeof(error_text));
    error_code = error_code_given ? error_code_given : error_number(error_text);
    error_line = lines[line].number ? lines[line].number : line + 1;
    if (local) {
        return trap_local();
    }
    machine.gosubs_then = machine.gosubs;
    channel = 0;
    if (machine.handler == (int *)GO_ON) {
        machine_settle();
        machine.pc = &code[mark_around(now - code, 1)];
        return 1;
    }
    machine.failed = now;
    machine_settle();
    machine.pc = machine.handler;
    return 1;
}

/* RESUME 100 leaves all SUBs. */
static void leave_routines(void)
{
    while (machine.frames) {
        leave_routine();
        machine.gosubs_then = machine.gosubs;
    }
    machine.sp = stack;
}

/* Returns where to go on. target: 0 for the statement with the error, or the one behind it */
static int *resume(int behind, int target)
{
    int *failed = machine.failed;
    if (behind >= IN_ROUTINE) {        /* in a SUB, behind an ON LOCAL ERROR GOTO */
        struct frame *f = &frames[machine.frames - 1];
        if (machine.frames == 0 || f->failed == NULL) {
            fail("RESUME without an error");
        }
        failed = f->failed;
        f->failed = NULL;
        machine.gosubs = f->gosubs_then;
        return target ? (int *)target : &code[mark_around(failed - code, behind - IN_ROUTINE)];
    }
    if (failed == NULL) {
        fail("RESUME without an error");
    }
    if (target) {
        leave_routines();
    } else {
        target = (int)&code[mark_around(failed - code, behind)];
    }
    machine.failed = NULL;
    machine.gosubs = machine.gosubs_then;
    events_returned();
    return (int *)target;
}

/* ERROR 11 does as if this error had happened. */
union cell *do_error(union cell *sp)
{
    int number = sp->whole;
    const char *text = error_message(number);
    if (number < 1 || number > 255) {
        fail("Errors have the numbers 1 to 255");
    }
    error_code_given = number;
    if (text) {
        fail(text);
    }
    failf("Error %d", number);
    return sp;
}

union cell *do_clear(union cell *sp)
{
    union cell first_item;
    if (machine.frames) {
        fail("CLEAR works only while no SUB is running");
    }
    do_close_all(sp);
    clear_variables();
    first_item.whole = 0;
    do_restore(&first_item);
    machine.gosubs = 0;
    return sp;
}

static void trace(int line)
{
    char text[14];
    if (trace_on) {
        out("[", 1);
        whole_text(lines[line].number ? lines[line].number : line + 1, text);
        outs(text);
        out("]", 1);
    }
}

static void carry_out(void)
{
    int *pc = machine.pc;
    union cell *sp = machine.sp;
    union cell *bp = machine.bp;
    int patience = 0;
    int a;
    int b;
    error_code_given = 0;
    for (;;) {
        now = pc;
        switch (*pc++) {
        case O_END:
            leave(ENDED);
        case O_LEAVEBASIC:
            leave(LEAVING);
        case O_STOP:
            machine.pc = pc;
            machine.sp = sp;
            machine.bp = bp;
            leave(STOPPED);

        /* --- values --- */
        case O_PUSH:
            (++sp)->whole = *pc++;
            break;
        case O_PUSHREAL:
            *++sp = *(union cell *)pc;
            pc += 2;
            break;
        case O_PUSHTEXT:
            (++sp)->whole = *pc++;
            if (sp->text) {
                sp->text->uses++;
            }
            break;
        case O_GET:
            a = *pc++;
            *++sp = *CELL(a);
            break;
        case O_GETTEXT:
            a = *pc++;
            (++sp)->text = CELL(a)->text;
            if (sp->text) {
                sp->text->uses++;
            }
            break;
        case O_PUT:
            a = *pc++;
            *CELL(a) = *sp--;
            break;
        case O_PUTTEXT: {
            union cell *to;
            a = *pc++;
            to = CELL(a);
            text_drop(to->text);
            to->text = (sp--)->text;
            break;
        }
        case O_TOREAL:
            real_from(&sp->real, sp->whole);
            break;
        case O_TOREAL2:
            real_from(&sp[-1].real, sp[-1].whole);
            break;
        case O_TOWHOLE:
            sp->whole = real_whole(&sp->real);
            break;
        case O_SIGN:
            sp->whole = sp->real.high <=> 0;
            break;

        /* --- arithmetic. A sum that does not fit a word has come out on the wrong side. --- */
        case O_ADD:
            a = sp[-1].whole;
            b = (sp--)->whole;
            sp->whole = a + b;
            if ((sp->whole <=> a) != (b <=> 0)) {
                overflow();
            }
            break;
        case O_SUB:
            a = sp[-1].whole;
            b = (sp--)->whole;
            sp->whole = a - b;
            if ((a <=> sp->whole) != (b <=> 0)) {
                overflow();
            }
            break;
        case O_MUL:
            a = sp[-1].whole;
            b = (sp--)->whole;
            sp->whole = a * b;
            if (__mulh(a, b)) {
                overflow();
            }
            break;
        case O_DIV:
        case O_MOD:
            a = sp[-1].whole;
            b = (sp--)->whole;
            if (b == 0) {
                fail("I cannot divide by zero");
            }
            sp->whole = *now == O_DIV ? a / b : a % b;
            break;
        case O_NEG:
            sp->whole = -sp->whole;
            break;
        case O_AND:
            sp--;
            sp->whole = sp->whole & sp[1].whole;
            break;
        case O_OR:
            sp--;
            sp->whole = sp->whole | sp[1].whole;
            break;
        case O_XOR:
            sp--;
            sp->whole = sp->whole ^ sp[1].whole;
            break;
        case O_ADDREAL:
            sp--;
            real_add(&sp->real, &sp[1].real);
            break;
        case O_SUBREAL:
            sp--;
            real_sub(&sp->real, &sp[1].real);
            break;
        case O_MULREAL:
            sp--;
            real_mul(&sp->real, &sp[1].real);
            break;
        case O_DIVREAL:
            sp--;
            real_div(&sp->real, &sp[1].real);
            break;
        case O_POWER:
            sp--;
            real_power(&sp->real, &sp[1].real);
            break;
        case O_NEGREAL:
            real_neg(&sp->real);
            break;
        case O_JOIN:
            sp--;
            sp->text = text_join(sp->text, sp[1].text);
            break;

        /* --- comparisons. The operand holds the three answers for less, equal and greater. --- */
        case O_COMPARE:
            sp--;
            sp->whole = __trit(*pc++, (sp->whole <=> sp[1].whole) + 1);
            break;
        case O_COMPAREREAL:
            sp--;
            sp->whole = __trit(*pc++, real_compare(&sp->real, &sp[1].real) + 1);
            break;
        case O_COMPARETEXT: {
            struct text *left = sp[-1].text;
            struct text *right = sp->text;
            sp--;
            sp->whole = __trit(*pc++, text_compare(left, right) + 1);
            text_drop(left);
            text_drop(right);
            break;
        }

        /* --- jumps --- */
        case O_JUMP:
            JUMP(*pc);
            break;
        case O_JUMPBACK:
            JUMP(*pc);
            if (--patience < 0) {
                patience = PATIENCE;
                machine.pc = pc;
                machine.sp = sp;
                machine.bp = bp;
                poll();
            }
            break;
        case O_UNLESS:
            if ((sp--)->whole > 0) {
                pc++;
            } else {
                JUMP(*pc);
            }
            break;
        case O_WHEN:
            if ((sp--)->whole > 0) {
                JUMP(*pc);
            } else {
                pc++;
            }
            break;
        case O_UNLESSCOMPARE:
            sp -= 2;
            if (__trit(*pc, (sp[1].whole <=> sp[2].whole) + 1) > 0) {
                pc += 2;
            } else {
                JUMP(pc[1]);
            }
            break;
        case O_BRANCH:
            branch ((sp--)->whole) {
                neg:  JUMP(pc[0]);
                zero: JUMP(pc[1]);
                pos:  JUMP(pc[2]);
            }
            break;

        /* --- FOR --- operands: the variable, the cell with the end (the step is in the next one), a jump */
        case O_FOR: {
            union cell *end;
            a = pc[1];
            end = CELL(a);
            b = end[1].whole;
            ((int *)&end[1])[1] = 1;
            if ((end->whole + b <=> end->whole) != (b <=> 0)) {
                fail("The end of this FOR and its STEP are too large together for whole numbers (193710244 is the limit)");
            }
            a = pc[0];
            a = CELL(a)->whole;
            if (b >= 0 ? a > end->whole : a < end->whole) {
                JUMP(pc[2]);
            } else {
                pc += 3;
            }
            break;
        }
        case O_NEXT: {
            union cell *variable;
            union cell *end;
            a = pc[0];
            variable = CELL(a);
            a = pc[1];
            end = CELL(a);
            b = end[1].whole;
            a = variable->whole += b;
            if (b == 0) {
                check_begun(((int *)&end[1])[1]);
            }
            if (b >= 0 ? a <= end->whole : a >= end->whole) {
                JUMP(pc[2]);
                if (--patience < 0) {
                    patience = PATIENCE;
                    machine.pc = pc;
                    machine.sp = sp;
                    machine.bp = bp;
                    poll();
                }
            } else {
                pc += 3;
            }
            break;
        }
        case O_FORREAL:
        case O_NEXTREAL: {
            union cell *variable;
            union cell *end;
            int go_on;
            a = pc[0];
            variable = CELL(a);
            a = pc[1];
            end = CELL(a);
            if (*now == O_NEXTREAL) {
                if (end[1].real.high == 0) {
                    check_begun(end[1].real.exp);
                }
                real_add(&variable->real, &end[1].real);
            } else if (end[1].real.high == 0) {
                end[1].real.exp = 1;
            }
            a = real_compare(&variable->real, &end->real);
            go_on = end[1].real.high >= 0 ? a <= 0 : a >= 0;
            if (go_on == (*now == O_NEXTREAL)) {
                JUMP(pc[2]);
                if (go_on && --patience < 0) {
                    patience = PATIENCE;
                    machine.pc = pc;
                    machine.sp = sp;
                    machine.bp = bp;
                    poll();
                }
            } else {
                pc += 3;
            }
            break;
        }

        /* --- subprograms --- */
        case O_GOSUB:
            if (machine.gosubs == MOST_GOSUBS) {
                fail("There are too many GOSUBs without a RETURN");
            }
            gosubs[machine.gosubs++] = pc + 1;
            JUMP(*pc);
            break;
        case O_RETURN:
            if (machine.gosubs == (machine.frames ? frames[machine.frames - 1].gosubs : 0)) {
                fail("RETURN without GOSUB");
            }
            a = *pc;
            pc = gosubs[--machine.gosubs];
            if (a) {                   /* RETURN 100. An event may have come while a SUB was running: that is left */
                if (line_owner(a) == 0 && machine.frames) {
                    machine.bp = bp;
                    leave_routines();
                    bp = machine.bp;
                    sp = machine.sp;
                }
                JUMP(a);
            }
            if (events_on) {
                events_returned();
            }
            break;
        case O_ONGOTO:
        case O_ONGOSUB:
            a = (sp--)->whole;
            b = *pc++;
            if (a < 1 || a > b) {
                pc += b;               /* nothing fits: go on behind the list */
                break;
            }
            if (*now == O_ONGOSUB) {
                if (machine.gosubs == MOST_GOSUBS) {
                    fail("There are too many GOSUBs without a RETURN");
                }
                gosubs[machine.gosubs++] = pc + b;
            }
            JUMP(pc[a - 1]);
            break;
        case O_CALL: {
            struct frame *f = &frames[machine.frames];
            if (machine.frames == MOST_FRAMES) {
                fail("SUBs and FUNCTIONs call each other too often (1000 calls are the limit)");
            }
            f->pc = pc + 1;
            f->bp = bp;
            f->gosubs = machine.gosubs;
            f->channel = channel;
            f->handler = NULL;
            f->failed = NULL;
            channel = 0;
            machine.frames++;
            JUMP(&code[((struct routine *)*pc)->code]);
            if (--patience < 0) {
                patience = PATIENCE;
                machine.pc = pc;
                machine.sp = sp;
                machine.bp = bp;
                poll();
            }
            break;
        }
        case O_ENTER:                  /* the values that were given stay; the other cells start empty */
            a = *pc++;
            bp = sp - a + 1;
            b = *pc++ - a;
            if (sp + b > &stack[STACK_CELLS - MARGIN]) {
                fail("The calls inside each other need too much memory");
            }
            machine.bp = bp;
            while (b-- > 0) {
                sp++;
                ((int *)sp)[0] = 0;
                ((int *)sp)[1] = 0;
            }
            break;
        case O_LEAVE:
        case O_RESULT:
            if (*now == O_RESULT) {
                a = *pc;
                sp = bp;
                *sp = *CELL(a);
            } else {
                sp = bp - 1;
            }
            machine.frames--;
            pc = frames[machine.frames].pc;
            bp = frames[machine.frames].bp;
            machine.bp = bp;
            machine.gosubs = frames[machine.frames].gosubs;
            channel = frames[machine.frames].channel;
            break;
        case O_DROPTEXT:
            a = *pc++;
            text_drop(CELL(a)->text);
            CELL(a)->text = NULL;
            break;

        /* --- arrays --- */
        case O_DROPARRAY:
            a = *pc++;
            array_free(CELL(a)->array);
            CELL(a)->array = NULL;
            break;
        case O_DIM: {                  /* operands: variable, type, number of indices, for REDIM: 1 its own, 2 shared */
            int bounds[2 * MOST_DIMS];
            union cell *variable;
            a = pc[0];
            variable = CELL(a);
            b = 2 * pc[2];
            sp -= b;
            for (a = 0; a < b; a++) {
                bounds[a] = sp[a + 1].whole;
            }
            if (variable->array && pc[3] == 3) {       /* STATIC: it has kept its size */
                pc += 4;
                break;
            }
            if (variable->array && !pc[3]) {
                fail("This array has its size already. REDIM gives it a new one");
            }
            if (variable->array) {
                array_resize(variable->array, pc[2], bounds, pc[3] > 1 && inside_function());
            } else {
                variable->array = array_new(pc[1], pc[2], bounds);
            }
            pc += 4;
            break;
        }
        case O_ELEMENT: {              /* operands: variable, type, number of indices */
            struct array *array;
            a = pc[0];
            array = array_of(CELL(a), pc[1], pc[2]);
            a = sp->whole - array->low[0];
            if (pc[2] == 1 && array->dims == 1 && a >= 0 && a < array->count[0]) {
                sp->place = array->data + (pc[1] > 0 ? 4 * a : 2 * a);
            } else {
                sp -= pc[2] - 1;
                sp->place = array_place(array, pc[2], sp);
            }
            pc += 3;
            break;
        }
        case O_PUSHARRAY:
            a = pc[0];
            (++sp)->array = array_of(CELL(a), pc[1], 1);
            pc += 2;
            break;
        case O_ADDRESS:
            a = *pc++;
            (++sp)->place = (char *)CELL(a);
            break;
        case O_FETCH:
            sp->whole = *(int *)sp->place;
            break;
        case O_FETCHREAL:
            *sp = *(union cell *)sp->place;
            break;
        case O_FETCHTEXT:
            sp->whole = *(int *)sp->place;
            if (sp->text) {
                sp->text->uses++;
            }
            break;
        case O_STORE:
            sp -= 2;
            *(int *)sp[1].place = sp[2].whole;
            break;
        case O_STOREREAL:
            sp -= 2;
            *(union cell *)sp[1].place = sp[2];
            break;
        case O_STORETEXT:
            sp -= 2;
            store(sp[1].place, TEXT, &sp[2]);
            break;

        /* --- everything else --- */
        case O_DO:
            machine.pc = now;          /* CONT after Ctrl+C in an INPUT or SLEEP begins it again */
            machine.sp = sp;
            machine.bp = bp;
            sp = ((action)*pc++)(sp);
            if (__in(PORT_MODS)) {     /* these take long, and a short touch of Ctrl+C must not pass unheard */
                hear();
                patience = 0;
            }
            break;
        case O_TRACE:
            trace(*pc++);
            break;
        case O_HERE:
            statement_now = pc;
            if (watching) {
                machine.pc = now;
                machine.sp = sp;
                machine.bp = bp;
                if (at_statement(*pc)) {
                    leave(PAUSED);
                }
            }
            pc++;
            break;
        case O_ONERROR:
            machine.handler = (int *)*pc++;
            if (machine.handler == NULL && machine.failed) {       /* the program gives up: show the error */
                now = machine.failed;
                fail(error_text);
            }
            break;
        case O_ONLOCAL: {
            struct frame *f = &frames[machine.frames - 1];
            f->handler = (int *)*pc++;
            if (f->handler == NULL && f->failed) {
                now = f->failed;
                f->failed = NULL;
                error_code_given = error_code;
                fail(error_text);
            }
            break;
        }
        case O_EVENT:
            if (events_on) {
                int *lines_of_event;
                machine.sp = sp;       /* Ctrl+C is heard there */
                lines_of_event = event_due();
                if (lines_of_event) {
                    if (machine.gosubs == MOST_GOSUBS) {
                        fail("There are too many GOSUBs without a RETURN");
                    }
                    gosubs[machine.gosubs++] = pc;
                    pc = lines_of_event;
                }
            }
            break;
        case O_RESUME:
            pc = resume(pc[0], pc[1]);
            sp = machine.sp;
            bp = machine.bp;
            break;
        default:
            fail("The code of this program is damaged");
        }
    }
}

/* Goes on after an error that the program looks after itself. */
void run(void)
{
    int how;
    do {
        how = attempt(carry_out);
    } while (how == 1 && trap());
    leave(how);
}
