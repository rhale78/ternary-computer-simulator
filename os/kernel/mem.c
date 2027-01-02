/* mem.c - the memory allocator, and a few string helpers.
 *
 * Three arenas: the kernel heap below address 0, the program heap above it, and the upper RAM, which is program
 * memory too. Each is one chain of blocks without gaps. The small caches of the processor do not keep the upper RAM, so
 * programs are slower there (with the large ones they are not): it only gets what does not fit into the program heap. Every block has an owner, so the memory of an ended process can be found and
 * released. Neighbouring free blocks are joined at once.
 *
 * The chain itself lives in a table of the kernel. The classic place for it is a header in front of each
 * block, but a program that writes one tryte too far destroys the header behind its block, and with it the
 * memory of the whole system. There is a header here too, the `label`, but only for people and debuggers
 * who look at memory: the kernel writes it and never believes it.
 *
 * Program memory is given away in whole pages of 729 trytes, because that is what the processor can protect.
 * page_owner[] says who may use each of them; page_missing in trap.asm reads it.
 *
 * Nothing here sleeps, so no lock is needed.
 */
#include "kernel.h"

struct block {
    int address;            /* of its label; what the owner gets begins behind that */
    int size;               /* with the label */
    int owner;              /* pid; 0 means free */
    struct block *next;
    struct block *prev;
};

/* The first four words of a block in memory. docs/spec/04-os.md promises them to the debugger. */
struct label { int size; int owner; int next; int prev; };

#define HEADER sizeof(struct label)
#define NBLOCK 2916
#define FOR_KERNEL 1458      /* entries that programs cannot use up. With the upper RAM there are more pages than entries */

/* The first word must stay first: debuggers start their walk there. */
struct arena {
    int low;                    /* address of the first label */
    struct block *first;
    struct block *free_from;    /* no free block lies before this one; NULL when none is free */
    struct block *near;         /* where the last block was freed: the next one is often beside it */
    int grain;                  /* all sizes are multiples of this */
    struct arena *more;         /* where to look when nothing here is large enough */
};

char page_owner[LOW_PAGES + UPPER_PAGES];

struct arena kernel_heap, user_heap, upper_heap;

static struct block table[NBLOCK];
static int table_used;          /* entries beyond this were never needed */
static struct block *unused;    /* entries that were given back */
static int entries_left = NBLOCK;

static struct block *new_entry(void)
{
    struct block *b = unused;
    if (b) unused = b->next;
    else if (table_used < NBLOCK) b = &table[table_used++];
    if (b) entries_left--;
    return b;
}

static void write_label(struct block *b)
{
    struct label *l = (struct label *)b->address;
    l->size = b->size;
    l->owner = b->owner;
    l->next = b->next ? b->next->address : 0;
    l->prev = b->prev ? b->prev->address : 0;
}

static int label_is_right(struct block *b)
{
    struct label *l = (struct label *)b->address;
    return l->size == b->size && l->owner == b->owner
        && l->next == (b->next ? b->next->address : 0) && l->prev == (b->prev ? b->prev->address : 0);
}

static void arena_init(struct arena *a, int low, int high, int grain)
{
    struct block *b = new_entry();
    b->address = low;
    b->size = high - low + 1;
    b->owner = 0;
    b->next = NULL;
    b->prev = NULL;
    a->low = low;
    a->grain = grain;
    a->first = a->free_from = a->near = b;
    write_label(b);
}

void mem_init(void)
{
    arena_init(&kernel_heap, (int)kernel_end + 1, -2, 1);
    arena_init(&user_heap, USER_LOW, USER_HIGH, PAGE);
    if (is_memory(UPPER_LOW) && is_memory(UPPER_HIGH - 1)) {
        arena_init(&upper_heap, UPPER_LOW, UPPER_HIGH, PAGE);
        user_heap.more = &upper_heap;
    }
}

/* Cuts b in two; b keeps the first `size` trytes. Returns the second part, NULL when the table is full. For programs it is full
   earlier: kalloc() has nobody to tell that there is no memory. */
static struct block *split(struct arena *a, struct block *b, int size)
{
    struct block *rest = a->grain == PAGE && entries_left <= FOR_KERNEL ? NULL : new_entry();
    if (rest == NULL) return NULL;
    rest->address = b->address + size;
    rest->size = b->size - size;
    rest->owner = 0;
    rest->next = b->next;
    rest->prev = b;
    b->next = rest;
    b->size = size;
    if (rest->next) {
        rest->next->prev = rest;
        write_label(rest->next);
    }
    write_label(rest);
    return rest;
}

static void set_pages(struct arena *a, struct block *b)
{
    if (a->grain != PAGE) return;
    char *page = &page_owner[OWNER_AT(PAGE_OF(b->address))];
    for (int n = b->size / PAGE; n > 0; n--) *page++ = b->owner;
}

static void set_owner(struct arena *a, struct block *b, int owner)
{
    b->owner = owner;
    set_pages(a, b);
    write_label(b);
    if (a->free_from == b) {
        while (b && b->owner) b = b->next;
        a->free_from = b;
    }
}

static int possible(int size)
{
    return size > 0 && size <= UPPER_SIZE;          /* more would overflow the sums below */
}

/* What a block must have, with its label, so that `size` trytes fit. */
static int whole(struct arena *a, int size)
{
    return (size + HEADER + a->grain - 1) / a->grain * a->grain;
}

/* First fit: the first free block that is large enough is cut in two. The upper RAM is the last resort. */
static int alloc_low(struct arena *a, int size, int owner)
{
    if (!possible(size)) return 0;
    size = whole(a, size);
    for (; a != NULL; a = a->more) {
        for (struct block *b = a->free_from; b != NULL; b = b->next) {
            if (b->owner != 0 || b->size < size) continue;
            if (b->size - size > 27 && split(a, b, size) == NULL) return 0;
            set_owner(a, b, owner);
            return b->address + HEADER;
        }
    }
    return 0;
}

/* As mem_alloc(), but from the high end. Programs are loaded this way: a stack that overflows then runs
   down into free memory, and the timer interrupt has time to notice before it reaches anything of value. */
static int alloc_high(struct arena *a, int size, int owner)
{
    struct block *best = NULL;
    if (!possible(size)) return 0;
    size = whole(a, size);
    for (;;) {
        for (struct block *b = a->free_from; b != NULL; b = b->next) {
            if (b->owner == 0 && b->size >= size) best = b;
        }
        if (best) break;
        a = a->more;
        if (a == NULL) return 0;
    }
    if (best->size - size > 27) {
        struct block *top = split(a, best, best->size - size);
        if (top == NULL) return 0;
        write_label(best);
        best = top;
    }
    set_owner(a, best, owner);
    return best->address + HEADER;
}

/* Shared libraries that nobody uses stay in memory as long as nobody misses it. */
int mem_alloc(struct arena *a, int size, int owner)
{
    int address = alloc_low(a, size, owner);
    return address == 0 && a == &user_heap && possible(size) && library_forget() ? alloc_low(a, size, owner) : address;
}

int mem_alloc_high(struct arena *a, int size, int owner)
{
    int address = alloc_high(a, size, owner);
    return address == 0 && a == &user_heap && possible(size) && library_forget() ? alloc_high(a, size, owner) : address;
}

/* The stack of a thread. The first page of its block, the one with the label, belongs to nobody: a stack that overflows
   meets the page guard there and not the memory of others. Returns the lowest address of the stack. */
int mem_stack(int size, int owner, int *top)
{
    size = (size + PAGE - 1) / PAGE * PAGE;
    int address = mem_alloc_high(&user_heap, PAGE + size - HEADER, owner);
    if (address == 0) return 0;
    page_owner[OWNER_AT(PAGE_OF(address))] = 0;
    address += PAGE - HEADER;
    *top = address + size;
    return address;
}

/* b swallows the block after it. */
static void join_next(struct arena *a, struct block *b)
{
    struct block *gone = b->next;
    b->size += gone->size;
    b->next = gone->next;
    if (b->next) {
        b->next->prev = b;
        write_label(b->next);
    }
    if (a->near == gone) a->near = b;
    if (a->free_from == gone) a->free_from = b;
    gone->next = unused;
    unused = gone;
    entries_left++;
}

static struct block *release(struct arena *a, struct block *b)
{
    if (moving) block_settle();
    b->owner = 0;
    set_pages(a, b);
    if (a->grain == PAGE) guard_clear();
    if (b->next && b->next->owner == 0) join_next(a, b);
    if (b->prev && b->prev->owner == 0) {
        b = b->prev;
        join_next(a, b);
    }
    write_label(b);
    if (a->free_from == NULL || b->address < a->free_from->address) a->free_from = b;
    a->near = b->prev ? b->prev : b;
    return b;
}

static struct arena *arena_of(struct arena *a, int address)
{
    return address > USER_HIGH ? &upper_heap : a;
}

/* Goes once round the chain, starting where the last block was freed. */
static struct block *find_block(struct arena *a, int address)
{
    struct block *b = a->near;
    if (b == NULL) return NULL;                     /* a machine without upper RAM */
    do {
        if (b->address + HEADER == address) return b;
        b = b->next ? b->next : a->first;
    } while (b != a->near);
    return NULL;
}

/* How much the owner of a block can use of it, 0 when there is none at this address */
int mem_size(int address)
{
    struct block *b = find_block(arena_of(&user_heap, address), address);
    return b ? b->size - HEADER : 0;
}

int mem_free(struct arena *a, int address, int owner)
{
    a = arena_of(a, address);
    struct block *b = find_block(a, address);
    if (b == NULL || b->owner != owner) return E_INVALID;
    watch_freed(address, b->size - HEADER, owner);
    release(a, b);
    return 0;
}

/* The last page of a block belongs to nobody until the block is freed, as the first one of a stack does. What a program
   writes behind the rest of the block then meets the page guard at that very instruction. */
int mem_fence(int address, int owner)
{
    struct block *b = find_block(arena_of(&user_heap, address), address);
    if (b == NULL || b->owner != owner || b->size < 2 * PAGE) return E_INVALID;
    page_owner[OWNER_AT(PAGE_OF(b->address + b->size - PAGE))] = 0;
    guard_clear();
    return 0;
}

/* The memory that a program may write lies in stretches of whole pages. This is the first one whose beginning lies behind an address:
   where it begins, or 0. The collector of Tercet looks through them for what a function in C has kept. */
int mem_own(int behind, int *length, int owner)
{
    int page = behind < USER_LOW ? 1 : PAGE_OF(behind) + 1;
    int from;
    for (;; page++) {
        if (page >= LOW_PAGES && page < UPPER_PAGE) page = UPPER_PAGE;          /* nothing lies between the two */
        if (page >= UPPER_PAGE + UPPER_PAGES) return 0;
        if (page_owner[OWNER_AT(page)] == owner) break;
    }
    from = page;
    while (page != LOW_PAGES && page != UPPER_PAGE + UPPER_PAGES && page_owner[OWNER_AT(page)] == owner) page++;
    *length = (page - from) * PAGE;
    return from * PAGE - PAGE / 2;
}

int mem_free_stack(int floor, int owner)
{
    return mem_free(&user_heap, floor - PAGE + HEADER, owner);
}

void mem_free_owner(struct arena *a, int owner)
{
    for (; a != NULL; a = a->more) {
        for (struct block *b = a->first; b != NULL; b = b->next) {
            if (b->owner == owner) b = release(a, b);
        }
    }
}

/* The loader allocates before the new process has a number; this hands the block over. */
void mem_give(int address, int owner)
{
    struct arena *a = arena_of(&user_heap, address);
    struct block *b = find_block(a, address);
    if (b) set_owner(a, b, owner);
    guard_clear();                          /* whoever has loaded it goes on, and must not keep what it could do before */
}

/* Writes damaged labels again. Returns 1 when `owner` looks guilty: the damaged label is its own, or it
   comes right behind memory of that process. */
int mem_repair(struct arena *a, int owner)
{
    int guilty = 0;
    for (; a != NULL; a = a->more) {
        for (struct block *b = a->first; b != NULL; b = b->next) {
            if (label_is_right(b)) continue;
            write_label(b);
            if (b->owner == owner || b->prev && b->prev->owner == owner) guilty = 1;
        }
    }
    return guilty;
}

void mem_info(struct meminfo *info)
{
    info->total = USER_HIGH - USER_LOW + 1;
    info->free = 0;
    info->largest = 0;
    info->upper = user_heap.more ? UPPER_SIZE : 0;
    for (struct arena *a = &user_heap; a != NULL; a = a->more) {
        info->upper_free = info->free;              /* what the RAM has; the upper RAM comes last */
        for (struct block *b = a->first; b != NULL; b = b->next) {
            if (b->owner == 0) {
                info->free += b->size;
                if (b->size > info->largest) info->largest = b->size;
            }
        }
    }
    info->upper_free = info->upper ? info->free - info->upper_free : 0;
    info->total += info->upper;
    if (info->largest) info->largest -= HEADER;     /* what one alloc() can really get */
    info->kernel = (int)kernel_end - KERNEL_LOAD;
    for (struct block *k = kernel_heap.first; k != NULL; k = k->next) {
        if (k->owner != 0) info->kernel += k->size;
    }
}

int kalloc(int size)
{
    int address = mem_alloc(&kernel_heap, size + 1, 1);
    if (address == 0) panic("Kernel heap is empty, wanted", size);
    kfill((void *)address, 0, (size + 1) / 2);
    return address;
}

/* ---------------------------------------------------------------- strings */

int slen(char *s)
{
    char *p = s;
    while (*p) p++;
    return p - s;
}

/* Copies a string into max trytes, always leaving a 0 at the end. */
void scopy(char *to, char *from, int max)
{
    while (*from && max > 1) {
        *to++ = *from++;
        max--;
    }
    *to = 0;
}

int upper(int c)
{
    return c >= 'a' && c <= 'z' ? c - 32 : c;
}

/* 2027-01-01: same_name is in trap.asm. */
