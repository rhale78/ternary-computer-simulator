/* tercet_heap.c - memory for Tercet programs, and the collector that takes back what nobody can reach any more.

   Memory is cut into pages of 243 trytes whose middle is a multiple of 243, so p >> 5 is the page of p: a shift goes to
   the nearest. A page holds cells of one size, or it belongs to one large block. Each cell begins with its mark:

        0       free; the word behind it is the next free cell
    -1 -2 -3    in use. 2: words in it can be addresses. 3: the same for a struct of C, where a word can stand at any tryte
     1  2  3    the same while the collector works, and somebody has it

   The collector is conservative: it takes every word on the stack and in a block that it has to scan for an address, if it
   points into a cell. So a program needs no lists of its variables, and nothing ever moves. */
#include <tercet.h>
#include <dos.h>
#include <stdlib.h>

#define PAGE     243
#define HALF     121
#define PAGES    3290                      /* 243 times that is more than any program can address */
#define KINDS    14
#define LARGE    15                        /* first page of a large block; the pages behind it hold their distance, negative */
#define FREE     16
#define CHUNK    19675                     /* 27 pages of the kernel without the label of the block */
#define LEAST    162                       /* so many pages are used before the collector thinks about it */
#define WAITING  243
#define MOST_ROOTS 27
#define MARK(scan) ((scan) == 2 ? -3 : (scan) ? -2 : -1)

static char pages[PAGES];
static char sizes[KINDS + 1] = { 0, 3, 5, 9, 13, 17, 22, 27, 34, 40, 48, 60, 81, 121, 243 };
static char kind_of[PAGE + 1];
static int free_cells[KINDS + 1];
static int lowest;                         /* pages that were ever ours: from here ... */
static int highest;                        /* ... to here */
static int cursor;                         /* where to look for a free one */
static int fresh;                          /* pages taken since the last collection */
static int limit = LEAST;                  /* and when the next one is due */
static int *stack_bottom;
static int **global_roots;
static int *roots[MOST_ROOTS];
static int root_count;
static int waiting[WAITING];               /* marked blocks whose words nobody has looked at yet */
static int waiting_count;
int (*__t_before_sweep)(void);
int (*__t_c_roots)(int stack);             /* tercet_c.c, in programs with functions in C */
static int lost;                           /* there were more than fit */

void __t_heap_start(int *bottom, int **globals)
{
    int kind = 1;
    stack_bottom = bottom;
    global_roots = globals;
    for (int size = 0; size <= PAGE; size++) {
        if (size > sizes[kind]) {
            kind++;
        }
        kind_of[size] = kind;
    }
}

void t_root(int *word)
{
    if (root_count == MOST_ROOTS) {        /* the library itself has at most 17; without one of them something would be lost in silence */
        static const char text[] = "error: the collector has no room for another root\n";
        dos_write(2, text, sizeof(text) - 1);
        dos_exit(EXIT_FAILURE);
    }
    roots[root_count++] = word;
}

/* --- the collector --- */

/* Marks what the words between two addresses point to. */
static void scan(int from, int to, int step)
{
    int low = lowest * PAGE - HALF;
    int high = highest * PAGE + HALF;
    while (from < to) {
        int p = *(int *)from;
        from += step;
        if (p > low && p <= high) {
            int page = p >> 5;
            int kind = pages[page];
            char *cell;
            if (kind <= 0) {
                if (kind == 0) {
                    continue;
                }
                page += kind;
                kind = LARGE;
            }
            cell = (char *)(page * PAGE - HALF);
            if (kind < LARGE) {
                int size = sizes[kind];
                cell += (p - (int)cell) / size * size;
            } else if (kind == LARGE) {
                cell += 2;
            } else {
                continue;
            }
            if (*cell < 0) {
                *cell = -*cell;
                if (*cell >= 2) {
                    if (waiting_count < WAITING) {
                        waiting[waiting_count++] = (int)cell;
                    } else {
                        lost = 1;
                    }
                }
            }
        }
    }
}

static void scan_cell(int cell)
{
    int page = cell >> 5;
    int kind = pages[page];
    int step = *(char *)cell == 3 ? 1 : 2;
    if (kind == LARGE) {
        scan(cell + 1, cell - 2 + *(int *)(cell - 2) - 1, step);
    } else {
        scan(cell + 1, cell + sizes[kind] - 1, step);
    }
}

static void follow(void)
{
    for (;;) {
        while (waiting_count) {
            scan_cell(waiting[--waiting_count]);
        }
        if (!lost) {
            return;
        }
        /* Rare: some were dropped. All that are marked are looked at again, which finds them. */
        lost = 0;
        for (int page = lowest; page <= highest; page++) {
            int kind = pages[page];
            int start = page * PAGE - HALF;
            if (kind == LARGE) {
                if (*(char *)(start + 2) >= 2) {
                    scan_cell(start + 2);
                }
            } else if (kind > 0 && kind < LARGE) {
                int size = sizes[kind];
                for (int cell = start; cell + size <= start + PAGE; cell += size) {
                    if (*(char *)cell >= 2) {
                        scan_cell(cell);
                    }
                    while (waiting_count) {
                        scan_cell(waiting[--waiting_count]);
                    }
                }
            }
        }
    }
}

/* Puts every cell without a mark back on its list. Returns the pages in use. */
static int sweep(void)
{
    int used = 0;
    for (int kind = 1; kind <= KINDS; kind++) {
        free_cells[kind] = 0;
    }
    for (int page = lowest; page <= highest; page++) {
        int kind = pages[page];
        int start = page * PAGE - HALF;
        if (kind == LARGE) {
            int count = (*(int *)start + PAGE - 1) / PAGE;
            char *mark = (char *)(start + 2);
            if (*mark > 0) {
                *mark = -*mark;
                used += count;
            } else {
                for (int i = 0; i < count; i++) {
                    pages[page + i] = FREE;
                }
            }
            page += count - 1;
        } else if (kind > 0 && kind < LARGE) {
            int size = sizes[kind];
            int last = start + PAGE - size;
            int list = free_cells[kind];
            int alive = 0;
            for (int cell = start; cell <= last; cell += size) {
                int mark = *(char *)cell;
                if (mark > 0) {
                    *(char *)cell = -mark;
                    alive = 1;
                } else {
                    *(char *)cell = 0;
                    *(int *)(cell + 1) = list;
                    list = cell + 1;
                }
            }
            if (alive) {
                free_cells[kind] = list;
                used++;
            } else {
                pages[page] = FREE;
            }
        }
    }
    return used;
}

int __t_revive(int block)
{
    static int word;
    word = block;
    scan((int)&word, (int)&word + 2, 2);
    follow();
    return 0;
}

/* What does not belong to the collector in a stretch of memory: C may have an address anywhere there. */
void __t_scan_around(int from, int to)
{
    to--;                                  /* a word has two trytes, and what is behind the last one belongs to nobody */
    if (from > (PAGES - 1) * PAGE) {       /* the upper RAM, see more() */
        scan(from, to, 1);
        return;
    }
    while (from < to) {
        int page = from >> 5;
        int end = page * PAGE + HALF + 1;
        end = end < to ? end : to;
        if (pages[page] == 0) {
            scan(from, end, 1);
        }
        from = end;
    }
}

int __t_stack_bottom(void) { return (int)stack_bottom; }

int t_collect(void)
{
    jmp_buf here;                          /* the registers may hold the only address of something */
    int used;
    setjmp(here);
    scan((int)here, (int)stack_bottom, 1);     /* locals of one tryte can shift those behind them, so every address counts */
    for (int **p = global_roots; p && *p; p++) {
        scan((int)*p, (int)*p + 2, 2);
    }
    for (int i = 0; i < root_count; i++) {
        scan((int)roots[i], (int)roots[i] + 2, 2);
    }
    if (__t_c_roots) {
        (*__t_c_roots)((int)here);
    }
    follow();
    if (__t_c_roots) {                     /* the next time it looks here, too, and these are old */
        for (int i = 0; i < WAITING; i++) {
            waiting[i] = 0;
        }
    }
    if (__t_before_sweep) {
        (*__t_before_sweep)();
    }
    used = sweep();
    fresh = 0;
    limit = used > LEAST ? used : LEAST;
    cursor = lowest;
    return used * PAGE;
}

/* --- pages --- */

/* Memory from the kernel, or 0. When the RAM is full the kernel gives some of the upper RAM. pages[] does not reach that far: a
   table for it would be nine times as large, in every program. */
static int more(int size)
{
    int block = (int)dos_alloc(size);
    if (block > (PAGES - 1) * PAGE - size) {
        dos_free((void *)block);
        return 0;
    }
    return block;
}

static int grow(int count)
{
    int size = CHUNK;
    int block;
    int page;
    int last;
    if ((count + 1) * PAGE > size) {
        size = (count + 1) * PAGE;
    }
    block = more(size);
    if (block == 0) {
        size = (count + 1) * PAGE;
        block = more(size);
        if (block == 0) {
            return 0;
        }
    }
    page = (block + PAGE - 1 + HALF) / PAGE;                /* the first one that begins behind block */
    last = (block + size - 1 - HALF) / PAGE;
    if (lowest == 0 || page < lowest) {
        lowest = page;
    }
    if (last > highest) {
        highest = last;
    }
    cursor = page;
    while (page <= last) {
        pages[page++] = FREE;
    }
    return 1;
}

/* So many free pages side by side, or 0. */
static int find(int count)
{
    int run = 0;
    int page = cursor;
    if (lowest == 0) {
        return 0;
    }
    for (int left = highest - lowest + 1; left > 0; left--) {
        if (page > highest) {
            page = lowest;
            run = 0;
        }
        if (pages[page] == FREE) {
            if (++run == count) {
                cursor = page + 1;
                return page - count + 1;
            }
        } else {
            run = 0;
        }
        page++;
    }
    return 0;
}

/* The message is there already: to put one together would need memory. */
static char no_memory[] = "\u{17}\0" "there is no memory left";

static int take_pages(int count, int line)
{
    int page = find(count);
    if (page == 0) {
        cursor = lowest;                   /* a run that begins before the cursor */
        page = count > 1 ? find(count) : 0;
    }
    if (page == 0 && grow(count)) {
        page = find(count);
    }
    if (page == 0) {
        t_collect();
        page = find(count);
    }
    if (page == 0) {
        t_kind = T_MEMORY;
        t_fail((int)no_memory, line);
    }
    fresh += count;
    return page;
}

/* A page of cells of this kind; the first one is returned, and all are on the list. */
static int refill(int kind, int line)
{
    int size = sizes[kind];
    int page;
    int start;
    int list = 0;
    if (fresh >= limit) {
        t_collect();
        if (free_cells[kind]) {
            return free_cells[kind];
        }
    }
    page = take_pages(1, line);
    if (free_cells[kind]) {                /* it had to collect, and there is room now; the page is free again */
        return free_cells[kind];
    }
    pages[page] = kind;
    start = page * PAGE - HALF;
    for (int cell = start + PAGE / size * size; cell < start + PAGE; cell++) {
        *(char *)cell = 0;                 /* what is left over must not look like a cell */
    }
    for (int cell = start + (PAGE / size - 1) * size; cell >= start; cell -= size) {
        *(char *)cell = 0;
        *(int *)(cell + 1) = list;
        list = cell + 1;
    }
    free_cells[kind] = list;
    return list;
}

static int large(int size, int scan, int line)
{
    int count;
    int page;
    int start;
    if (size < 0 || size > T_MOST) {       /* those who ask have looked already; this is for a mistake in the library */
        t_fail((int)no_memory, line);
    }
    count = (size + 3 + PAGE - 1) / PAGE;
    if (fresh + count > limit) {
        t_collect();
    }
    page = take_pages(count, line);
    start = page * PAGE - HALF;
    pages[page] = LARGE;
    for (int i = 1; i < count; i++) {
        pages[page + i] = -i;
    }
    *(int *)start = size + 3;
    *(char *)(start + 2) = MARK(scan);
    return start + 3;
}

int t_words(int count, int line)
{
    if (count < 0 || count > T_MOST_ITEMS) {
        t_failn("a list cannot have %d items", count, 0, line);
    }
    return 2 * count;
}

int t_new(int size, int scan, int line)
{
    int kind;
    int p;
    if (size >= PAGE || size < 0) {
        return large(size, scan, line);
    }
    kind = kind_of[size + 1];
    p = free_cells[kind];
    if (p == 0) {
        p = refill(kind, line);
    }
    free_cells[kind] = *(int *)p;
    ((char *)p)[-1] = MARK(scan);
    return p;
}

int t_box(int value)
{
    int box = t_new(2, 1, 0);
    *(int *)box = value;
    return box;
}
