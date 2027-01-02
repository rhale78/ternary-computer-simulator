/* tercet_c.c - what a program needs that has functions in C: use "FAST.C".

   C may keep whatever it gets: in a static variable, on the stack, in a block of malloc. So the collector looks there, too: the
   kernel says which memory belongs to the program. A function value goes to C as the address of a stub, see tercet_call.asm. */
#include <tercet.h>
#include <string.h>
#include <stdlib.h>
#include <dos.h>

extern struct t_stub __t_stub_table[];
extern char __t_stubs[];

#define STUB(i) ((int)__t_stubs + 3 * (i))
#define STACK 19683                        /* every program of Tercet has so much */
#define PAGE_SURE 243                      /* the arguments lie above the bottom, so the stack ends a little lower than STACK says */

/* Goes through all memory of the program that is not the collector's. What the stack has used up to now was looked at already,
   and what lies below it is old. */
static void around(int stack, void (*look)(int from, int to))
{
    int bottom = __t_stack_bottom();
    int floor = bottom - STACK + PAGE_SURE;
    int length;
    int from = 0;
    while ((from = __syscall(SYS_OWNMEMORY, from, (int)&length, 0, 0)) > 0) {
        int to = from + length;
        if (from < floor && bottom < to) {
            (*look)(from, floor);
            (*look)(bottom, to);
        } else {
            (*look)(from, to);
        }
        from = to - 1;
    }
}

static int roots(int stack)
{
    around(stack, __t_scan_around);
    return 0;
}

int t_with_c(void)
{
    __t_c_roots = roots;
    return 0;
}

/* --- C calls Tercet --- */

int (*__t_c_did)(int tells);
int (*__t_c_back)(int seen);

/* The first thing in every function that C calls. Another thread has another stack, and there the collector sees nothing. */
int t_from_c(void)
{
    int here;
    int depth = __t_stack_bottom() - (int)&here;
    if (depth < 0 || depth > STACK) {
        static const char text[] = "error: a thread of C has called a function of Tercet; only the program itself may do that\n";
        dos_write(2, text, sizeof(text) - 1);
        dos_exit(EXIT_FAILURE);
    }
    if (__t_c_did) {
        return (*__t_c_did)(1);
    }
    return 0;
}

/* And the last one: from here on it is C again that changes something. What this function has done was told already. */
int t_to_c(int seen)
{
    if (__t_c_back) {
        (*__t_c_back)(seen);
    }
    return 0;
}

static char in_use[T_STUBS];

static void look_for_stubs(int from, int to)
{
    int first = STUB(0);
    int last = STUB(T_STUBS - 1);
    for (to--; from < to; from++) {
        int p = *(int *)from;
        if (p >= first && p <= last) {
            in_use[(p - first) / 3] = 1;
        }
    }
}

/* All are taken: those whose address is nowhere any more are free again. */
static int free_stubs(void)
{
    jmp_buf here;
    int found = 0;
    memset(in_use, 0, sizeof(in_use));
    setjmp(here);
    look_for_stubs((int)here, __t_stack_bottom());
    around((int)here, look_for_stubs);
    for (int i = T_STUBS - 1; i >= 0; i--) {
        if (!in_use[i]) {
            __t_stub_table[i].function = 0;
            found = 1;
        }
    }
    return found;
}

int t_fn_for_c(int adapter, int function, int count, int line)
{
    static int next;                       /* the one that was free longest */
    if (function == 0) {
        return 0;
    }
    for (int again = 0; again < 2; again++) {
        for (int i = 0; i < T_STUBS; i++) {
            if (__t_stub_table[i].function == function && __t_stub_table[i].adapter == adapter) {
                return STUB(i);
            }
        }
        for (int i = 0; i < T_STUBS; i++) {
            struct t_stub *s = &__t_stub_table[next];
            int number = next;
            next = next + 1 < T_STUBS ? next + 1 : 0;
            if (s->function == 0) {
                s->function = function;
                s->adapter = adapter;
                s->count = count;
                return STUB(number);
            }
        }
        if (!free_stubs()) {
            break;
        }
    }
    t_kind = T_MEMORY;
    return t_failn("C has kept %d functions of this program, and there is no room for another one", T_STUBS, 0, line);
}

/* --- values --- */

int t_text_for_c(int text)
{
    return text ? text + 2 : 0;
}

int t_text_from_c(const char *text)
{
    return text ? t_textz(text) : 0;
}

int t_sure(int address)
{
    if (address == 0) {
        t_kind = T_NOTHING;
        t_failc("C has called this function with NULL, and it wants a value there", 0);
    }
    return address;
}

int t_letters_from_c(const char *text)
{
    return t_textz((const char *)t_sure((int)text));
}

/* How much is there only C knows: one place, until p.span(n) says more. */
int t_pointer_from_c(int address, int step, int sure)
{
    if (sure) {
        t_sure(address);
    }
    return address ? t_shows(address, 1, step) : 0;
}

/* --- structs --- */

int t_struct(int size, int line)
{
    int p = t_new(size, 2, line);
    memset((char *)p, 0, size);
    return p;
}

/* FIELD_ of foreign.c. 7: an address, 8: something that Tercet has nothing for */
enum { ENDS, WORD, TRYTE, LETTERS, POINTER, INSIDE, ARRAY, ADDRESS, NOTHING };

static int plain(int address, int what)
{
    return what == TRYTE ? *(char *)address : *(int *)address;
}

int t_show_struct(int value, struct t_type *type)
{
    int count = 0;
    t_puts((char *)type->a, strlen((char *)type->a));
    t_putc('(');
    for (int *p = (int *)type->b; p[1]; p += 3) {
        int at = value + p[0];
        if (count++) {
            t_puts(", ", 2);
        }
        switch (p[1]) {
        case WORD:
        case TRYTE:
            (*((struct t_type *)p[2])->show)(plain(at, p[1]), (struct t_type *)p[2]);
            break;
        case INSIDE:
            t_show_struct(at, (struct t_type *)p[2]);
            break;
        case LETTERS:
        case ADDRESS:
            if (*(int *)at == 0) {
                t_puts("nothing", 7);
            } else if (p[1] == LETTERS) {
                t_put_quoted(t_textz(*(char **)at));
            } else {
                t_putc('@');
                t_put_int(*(int *)at);
            }
            break;
        case ARRAY:
            t_putc('@');
            t_put_int(at);
            break;
        default:
            t_putc('?');
        }
    }
    t_putc(')');
    return 0;
}

static int compare_memory(int a, int b, int size)
{
    for (int i = 0; i < size; i++) {
        if (((char *)a)[i] != ((char *)b)[i]) {
            return ((char *)a)[i] <=> ((char *)b)[i];
        }
    }
    return 0;
}

int t_compare_struct(int a, int b, struct t_type *type)
{
    if (((int *)type->b)[1] == ENDS) {     /* C keeps to itself what is in it */
        return a <=> b;
    }
    for (int *p = (int *)type->b; a != b && p[1]; p += 3) {
        int x = a + p[0];
        int y = b + p[0];
        int result = 0;
        switch (p[1]) {
        case WORD:
        case TRYTE:
            result = (*((struct t_type *)p[2])->compare)(plain(x, p[1]), plain(y, p[1]), (struct t_type *)p[2]);
            break;
        case INSIDE:
            result = t_compare_struct(x, y, (struct t_type *)p[2]);
            break;
        case LETTERS:
            x = *(int *)x;
            y = *(int *)y;
            result = x == y ? 0 : x && y ? strcmp((char *)x, (char *)y) <=> 0 : x <=> y;
            break;
        case ADDRESS:
            result = *(int *)x <=> *(int *)y;
            break;
        default:
            result = compare_memory(x, y, p[2] < 0 ? -p[2] : p[2]);
        }
        if (result) {
            return result;
        }
    }
    return 0;
}
