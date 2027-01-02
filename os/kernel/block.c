/* block.c - the block mover U19 for programs: copies and fills of rectangles in memory, searches and comparisons.
 *
 * kcopy() and kfill() in trap.asm use the same chip for single blocks. The chip checks no address, so whoever gives
 * it an order for a program has looked at every row before: may_move() and may_look() in syscall.c.
 *
 * Since 2026-12-31 the processor runs on from its caches while the chip has the bus. So whoever moves a large block
 * sleeps until the chip is ready, if somebody else has something to do. Then `moving` is 1, and:
 *  - the next order waits for its end. kcopy() and kfill() find the chip busy and do it with the processor.
 *  - memory that is given back while the chip may still write there waits for it, too: block_settle().
 *  - whoever has slept looks again at everything: others have run, and a page may have gone to somebody else.
 * A search never sleeps, because its answer stays in the registers of the chip only until the next order. Until it is
 * read `answer_waits` is 1, and interrupt handlers copy with the processor.
 */
#include "kernel.h"

#define PIECE 19683             /* trytes in one order, about 9 ms at 5 MHz: then the others get their turn */
#define MORE  3                 /* so many of them when the others run anyway. Each change of the process costs 10,000 cycles then,
                                   because the chip has the bus and the kernel is not in the cache */

#define UP    1
#define DOWN  -1
#define FILL  3                 /* added to one of them */
#define SEARCH      13          /* up to the first tryte that is VALUE */
#define SEARCH_ELSE -5          /* ... that is not */
#define COMPARE     -8          /* up to the first difference */

#define TELLS 27                /* added: interrupt line 10 at the end */
#define LARGE 4374              /* trytes, about 9000 cycles: for less it is not worth it to change the process twice */

char moving;                    /* somebody sleeps until the chip is ready */
char answer_waits;              /* FOUND and SOURCE of the chip are still to be read: kcopy() and kfill() leave it alone */

void block_interrupt(void)
{
    wakeup(&moving);
}

/* The chip knows nothing of owners. Before memory goes to somebody else it has to be done with it. */
void block_settle(void)
{
    while (__in(PORT_MOVER) > 0) { }
}

/* Before every piece: the chip is free and the piece may be moved. may_move() has looked at the whole rectangle at the
   beginning, but when others have run since, a page may belong to somebody else, for example that of a closed window. */
static int may_go_on(struct blockmove *m, int to, int from, int count, int rows, int others)
{
    while (moving) {
        sleep_on(&moving, 0);
        others = 1;
    }
    if (!others) return 1;
    struct blockmove piece = *m;
    piece.to = to;
    piece.from = from;
    piece.count = count;
    piece.rows = rows;
    return !current->killed && may_move(&piece);
}

/* One order. Returns 1 when others have run meanwhile. Upwards the addresses are those of the first row, downwards they
   are behind the last tryte of the last one. The value is part of every order: a copy that somebody else gave in between has used the same register. */
static int order(int to, int from, int count, int rows, int to_add, int from_add, int control, int value)
{
    int slept = 0;
    int f = irq_off();
    if (control >= DOWN && control <= UP + FILL && count * rows >= LARGE && others_ready()) moving = slept = 1;
    answer_waits = control > UP + FILL || control < DOWN;
    __out(PORT_MOVEVALUE, value);
    __out(PORT_MOVEFROM, from);
    __out(PORT_MOVETO, to);
    __out(PORT_MOVECOUNT, count);
    __out(PORT_MOVEROWS, rows);
    __out(PORT_FROMADD, from_add);
    __out(PORT_TOADD, to_add);
    __out(PORT_MOVER, moving ? control + TELLS : control);
    if (moving) {
        /* 2027-01-01: a trusted program, such as DIAG, can take the interrupt away. So the chip is asked again after two ticks. */
        while (__in(PORT_MOVER) > 0) {
            current->wake_at = ticks + 2;
            sleep_on(&moving, 0);
        }
        current->wake_at = 0;
        moving = 0;
        wakeup(&moving);                        /* the next order */
    }
    irq_restore(f);
    while (__in(PORT_MOVER) > 0) { }
    return slept;
}

/* A turn for the others, if they want one. */
static int let_others(void)
{
    if (!need_resched) return 0;
    yield();
    return 1;
}

static int piece(void) { return others_ready() ? MORE * PIECE : PIECE; }

/* A row that is too long for one order */
static int long_row(struct blockmove *m, int to, int from, int down, int control, int others)
{
    for (int done = 0; done < m->count; ) {
        int n = piece();
        if (n > m->count - done) n = m->count - done;
        int low = down ? m->count - done - n : done;
        int at = down ? low + n : low;
        if (!may_go_on(m, to + low, from + low, n, 1, others)) return 0;
        others = order(to + at, from + at, n, 1, 0, 0, control, m->value);
        others |= let_others();
        done += n;
    }
    return 1;
}

/* m has passed may_move(). Overlapping rectangles come out right when both steps are the same: the row and the tryte
   that would be overwritten first go first. */
int block_move(struct blockmove *m)
{
    int down;
    int others = 0;                                 /* they have run since the last look */
    int left = m->rows;
    if (m->fill) {
        m->from = m->to;
        m->from_step = m->to_step;
    }
    if (m->rows == 1) {
        m->to_step = m->from_step = 0;
    } else if (m->to_step < 0) {                    /* the same rows, the lowest one first */
        m->to += (m->rows - 1) * m->to_step;
        m->from += (m->rows - 1) * m->from_step;
        m->to_step = -m->to_step;
        m->from_step = -m->from_step;
    }
    down = !m->fill && m->to > m->from;
    while (left > 0) {
        int rows = m->count > PIECE ? 1 : piece() / m->count;
        if (rows > left) rows = left;
        int first = down ? left - rows : m->rows - left;
        int to = m->to + first * m->to_step;
        int from = m->from + first * m->from_step;
        if (m->count > PIECE) {
            if (!long_row(m, to, from, down, (down ? DOWN : UP) + (m->fill ? FILL : 0), others)) return E_INTR;
            others = 1;
        } else {
            if (!may_go_on(m, to, from, m->count, rows, others)) return E_INTR;
            if (down) {
                others = order(to + (rows - 1) * m->to_step + m->count, from + (rows - 1) * m->from_step + m->count,
                               m->count, rows, m->count - m->to_step, m->count - m->from_step, DOWN, 0);
            } else {
                others = order(to, from, m->count, rows, m->to_step - m->count, m->from_step - m->count,
                               m->fill ? UP + FILL : UP, m->value);
            }
            others |= let_others();
        }
        left -= rows;
    }
    return 0;
}

/* what and how: FIND_... in sys.h. may_look() has said yes. Writes nothing, so the caches stay as they are. */
int block_find(int at, int count, int what, int how)
{
    int done = 0;
    while (done < count) {
        int n = count - done < PIECE ? count - done : PIECE;
        while (moving) {
            sleep_on(&moving, 0);
            if (current->killed || !may_look(at, count, what, how)) return E_INTR;
        }
        if (how) order(0, at + done, n, 1, 0, 0, how > 0 ? SEARCH : SEARCH_ELSE, what);
        else order(what + done, at + done, n, 1, 0, 0, COMPARE, 0);
        int back = __in(PORT_FOUND);
        int place = __in(PORT_MOVEFROM) - back - at;
        answer_waits = 0;
        if (back) return place;
        done += n;
        if (done < count && need_resched) {
            yield();
            if (current->killed || !may_look(at, count, what, how)) return E_INTR;
        }
    }
    return count;
}
