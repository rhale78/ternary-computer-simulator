/* tercet_pointer.c - pointers of Tercet.

   A pointer is a block with the thing it shows into and a place in it. The collector sees the thing there, so it stays as long as
   somebody has a pointer to it; it also takes an address in the middle of a block, and nothing ever moves. Only the items of a
   list get another block when it grows, so a pointer into a list has the list and not the address of the item. */
#include <tercet.h>
#include <string.h>

int t_place(int list, int place, int line);

struct t_pointer {
    int base;                          /* address of the first place, or the list */
    int place;
    int count;                         /* places in it; of a list the list knows */
    int step;                          /* trytes for each place: 2 a word, 1 a tryte; 0: base is a list; -1: base is an object,
                                          and count tells where in it the field is */
};

#define P(p)      ((struct t_pointer *)(p))
#define COUNT(p)  (P(p)->step > 0 ? P(p)->count : P(p)->step ? 1 : ((struct t_list *)P(p)->base)->count)

int t_shows(int base, int count, int step)
{
    int p = t_new(sizeof(struct t_pointer), 1, 0);
    P(p)->base = base;
    P(p)->place = 0;
    P(p)->count = count;
    P(p)->step = step;
    return p;
}

int t_shows_field(int object, int offset)
{
    return t_shows(object, offset, -1);
}

/* The object when p shows to its field, or 0. *offset: where in it */
int __t_shows_object(int p, int *offset)
{
    *offset = P(p)->count;
    return P(p)->step < 0 ? P(p)->base : 0;
}

int t_shows_item(int list, int place, int line)
{
    int p;
    int i = place < 0 ? place + ((struct t_list *)list)->count : place;
    t_place(list, place, line);            /* it says when there is none */
    p = t_shows(list, 0, 0);
    P(p)->place = i;
    return p;
}

int t_shows_address(int p)
{
    if (P(p)->step == 0) {
        return (int)&((struct t_list *)P(p)->base)->at[P(p)->place];
    }
    if (P(p)->step < 0) {
        return P(p)->base + P(p)->count + 2 * P(p)->place;
    }
    return P(p)->base + P(p)->place * P(p)->step;
}

static int outside(int p, int place, int line)
{
    int count = COUNT(p);
    t_kind = T_PLACE;
    if (count == 1 && (P(p)->step == 2 || P(p)->step < 0)) {
        return t_failc("the pointer has left its variable", line);
    }
    if (count == 0) {
        return t_failn(P(p)->step ? "the pointer shows to place %d of nothing" : "the pointer shows to place %d, and the list is empty", place, 0, line);
    }
    return t_failn("the pointer shows to place %d, outside of 0..%d", place, count - 1, line);
}

/* The address of the place i behind it, which has to be there. */
static int shown(int p, int i, int line)
{
    int place = P(p)->place + i;
    if (place < 0 || place >= COUNT(p)) {
        outside(p, place, line);
    }
    if (P(p)->step == 0) {
        return (int)&((struct t_list *)P(p)->base)->at[place];
    }
    return P(p)->step < 0 ? P(p)->base + P(p)->count : P(p)->base + place * P(p)->step;
}

int __t_shown(int p, int i, int line) { return shown(p, i, line); }
/* Where the thing begins into which it shows; 0: a list without items */
int t_shows_base(int p)
{
    return P(p)->step ? t_shows_address(p) : P(p)->base && ((struct t_list *)P(p)->base)->at ? t_shows_address(p) : 0;
}

int __t_step(int p)                    { return P(p)->step == 1 ? 1 : 2; }

/* t_follow() in tercet_fast.asm does the usual cases and comes here with the others. */
int __t_follow_far(int p, int i, int line)
{
    int at = shown(p, i, line);
    return P(p)->step == 1 ? *(char *)at : *(int *)at;
}

int t_put_at(int p, int i, int value, int line)
{
    int at = shown(p, i, line);
    if (P(p)->step == 1) {
        *(char *)at = value;
    } else {
        *(int *)at = value;
    }
    return value;
}

int t_put_value(int p, int value, int line)
{
    return t_put_at(p, 0, value, line);
}

int t_shows_on(int p, int by, int line)
{
    int q = t_new(sizeof(struct t_pointer), 1, line);
    *P(q) = *P(p);
    P(q)->place += by;
    return q;
}

int t_shows_back(int p, int by, int line)
{
    return t_shows_on(p, -by, line);
}

int t_shows_between(int p, int q, int line)
{
    if (P(p)->base != P(q)->base || P(p)->step != P(q)->step || P(p)->step < 0 && P(p)->count != P(q)->count) {
        t_kind = T_PLACE;
        t_failc("these two pointers do not show into the same thing", line);
    }
    return P(p)->place - P(q)->place;
}

int t_shows_count(int p)
{
    int left = COUNT(p) - P(p)->place;
    return left < 0 ? 0 : left;
}

int t_compare_pointer(int a, int b, struct t_type *unused)
{
    return t_shows_address(a) <=> t_shows_address(b);
}

int t_show_pointer(int p, struct t_type *unused)
{
    t_putc('@');
    return t_put_int(t_shows_address(p));
}

/* So many places from here on: somebody who knows it says so. */
int t_span(int p, int count, int line)
{
    if (count < 0 || count > T_MOST) {
        t_failn("a pointer cannot show to %d places", count, 0, line);
    }
    if (P(p)->step == 0) {
        t_failc("a pointer into a list knows where the list ends, and span() is for memory of C", line);
    }
    return t_shows(t_shows_address(p), count, __t_step(p));
}

/* --- trytes --- */

int t_buffer(int count, int line)
{
    int at;
    if (count < 0 || count > T_MOST) {
        t_failn("a buffer cannot have %d trytes", count, 0, line);
    }
    at = t_new(count ? count : 1, 0, line);
    memset((char *)at, 0, count);
    return t_shows(at, count, 1);
}

int t_buffer_text(int text, int line)
{
    int length = ((struct t_text *)text)->length + 1;
    int p = t_buffer(length, line);
    memcpy((char *)P(p)->base, ((struct t_text *)text)->at, length);
    return p;
}

int t_pointer(int address, int count, int line)
{
    if (count < 0 || count > T_MOST) {
        t_failn("a pointer cannot show to %d trytes", count, 0, line);
    }
    return t_shows(address, count, 1);
}

/* Letters up to a 0, `most` or the end. */
int t_letters(int p, int most, int line)
{
    int mark = t_open(line);
    int count = t_shows_count(p);
    count = count < most ? count : most;
    for (int i = 0; i < count; i++) {
        int c = __t_follow_far(p, i, line);
        if (c == 0) {
            break;
        }
        t_putc(c);
    }
    return t_close(mark);
}

int t_set_letters(int p, int text, int line)
{
    int length = ((struct t_text *)text)->length;
    if (length >= t_shows_count(p)) {
        t_kind = T_PLACE;
        t_failn("%d letters and the 0 behind them do not fit into %d trytes", length, t_shows_count(p), line);
    }
    for (int i = 0; i <= length; i++) {
        t_put_at(p, i, ((struct t_text *)text)->at[i], line);
    }
    return 0;
}

/* --- for functions in C --- */

int (*__t_c_gives)(int pointer);

int t_words_for_c(int p, int line)
{
    if (p && __t_c_gives) {
        shown(p, 0, line);
        (*__t_c_gives)(p);
    }
    return p ? shown(p, 0, line) : 0;
}

int t_trytes_for_c(int p, int line)
{
    if (p && P(p)->step != 1) {
        t_kind = T_UNFIT;
        t_failc("this pointer shows to a word, and the function in C wants trytes that stand side by side: buffer(n) has them", line);
    }
    return p ? shown(p, 0, line) : 0;
}

