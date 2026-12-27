/* block.c - the block mover U19 for programs: copies and fills of rectangles in memory, searches and comparisons.
 *
 * kcopy() and kfill() in trap.asm use the same chip for single blocks. The chip checks no address, so whoever gives
 * it an order for a program has looked at every row before: may_move() and may_look() in syscall.c.
 *
 * Nobody ever finds the chip busy here. The kernel is not preempted, everyone waits for the end of the own order, and
 * an interrupt handler that comes in between copies with the processor or is done before it returns. No handler moves
 * a block that is large enough for the chip, so the answer to a search is still there when it is read.
 */
#include "kernel.h"

#define PIECE 19683             /* trytes in one order, about 9 ms at 5 MHz: then the others get their turn */

#define UP    1
#define DOWN  -1
#define FILL  3                 /* added to one of them */
#define SEARCH      13          /* up to the first tryte that is VALUE */
#define SEARCH_ELSE -5          /* ... that is not */
#define COMPARE     -8          /* up to the first difference */

/* One order. Upwards the addresses are those of the first row, downwards they are behind the last tryte of the last one.
   The value is part of every order: a copy that somebody else gave in between has used the same register. */
static void order(int to, int from, int count, int rows, int to_add, int from_add, int control, int value)
{
    int f = irq_off();
    __out(PORT_MOVEVALUE, value);
    __out(PORT_MOVEFROM, from);
    __out(PORT_MOVETO, to);
    __out(PORT_MOVECOUNT, count);
    __out(PORT_MOVEROWS, rows);
    __out(PORT_FROMADD, from_add);
    __out(PORT_TOADD, to_add);
    __out(PORT_MOVER, control);
    irq_restore(f);
    while (__in(PORT_MOVER) > 0) { }
}

/* After a turn for the others. A page may belong to somebody else by now, for example that of a closed window. */
static int go_on(struct blockmove *m)
{
    if (!need_resched) return 1;
    yield();
    return !current->killed && may_move(m);
}

/* A row that is too long for one order */
static int long_row(struct blockmove *m, int to, int from, int down, int control)
{
    for (int done = 0; done < m->count; ) {
        int n = m->count - done < PIECE ? m->count - done : PIECE;
        int at = down ? m->count - done : done;
        order(to + at, from + at, n, 1, 0, 0, control, m->value);
        done += n;
        if (done < m->count && !go_on(m)) return 0;
    }
    return 1;
}

/* m has passed may_move(). Overlapping rectangles come out right when both steps are the same: the row and the tryte
   that would be overwritten first go first. */
int block_move(struct blockmove *m)
{
    int down;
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
        int rows = m->count > PIECE ? 1 : PIECE / m->count;
        if (rows > left) rows = left;
        int first = down ? left - rows : m->rows - left;
        int to = m->to + first * m->to_step;
        int from = m->from + first * m->from_step;
        if (m->count > PIECE) {
            if (!long_row(m, to, from, down, (down ? DOWN : UP) + (m->fill ? FILL : 0))) return E_INTR;
        } else if (down) {
            order(to + (rows - 1) * m->to_step + m->count, from + (rows - 1) * m->from_step + m->count, m->count, rows,
                  m->count - m->to_step, m->count - m->from_step, DOWN, 0);
        } else {
            order(to, from, m->count, rows, m->to_step - m->count, m->from_step - m->count, m->fill ? UP + FILL : UP,
                  m->value);
        }
        left -= rows;
        if (left && !go_on(m)) return E_INTR;
    }
    return 0;
}

/* what and how: FIND_... in sys.h. may_look() has said yes. Writes nothing, so the caches stay as they are. */
int block_find(int at, int count, int what, int how)
{
    int done = 0;
    while (done < count) {
        int n = count - done < PIECE ? count - done : PIECE;
        if (how) order(0, at + done, n, 1, 0, 0, how > 0 ? SEARCH : SEARCH_ELSE, what);
        else order(what + done, at + done, n, 1, 0, 0, COMPARE, 0);
        int back = __in(PORT_FOUND);
        if (back) return __in(PORT_MOVEFROM) - back - at;
        done += n;
        if (done < count && need_resched) {
            yield();
            if (current->killed || !may_look(at, count, what, how)) return E_INTR;
        }
    }
    return count;
}
