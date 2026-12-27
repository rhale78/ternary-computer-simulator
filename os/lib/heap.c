/* heap.c - malloc with checks, see heap.h.

   A program gets these functions in place of those in malloc.c by five lines of .equ: heap.h has them, and CC /B writes them.
   So a program without checks has not one tryte of this.

   A checked block has a head in front of it. The kind stands last, right before the first tryte of the program, where
   malloc.c keeps its own number: all kinds of blocks can be told apart there.

     marked:   head | the block | two words that nobody should change
     strict:   ... head | the block || a page that belongs to nobody

   A strict block ends exactly where the page of the guard begins, because words may stand at any address. */
#include <sys.h>                       /* before the names change: it has a member called free */
#define malloc  __plain_malloc
#define calloc  __plain_calloc
#define realloc __plain_realloc
#define free    __plain_free
#include "malloc.c"
#undef malloc
#undef calloc
#undef realloc
#undef free
#define __HEAP_ITSELF
#include "heap.h"

#define PAGE    729
#define LABEL   8                      /* what the kernel keeps in front of each of its blocks */
#define TAIL    4

/* The numbers mean nothing. They are too large for a class and not negative, so malloc.c has none like them. */
#define MARKED  141414141
#define STRICT  151515151
#define FREED   161616161
#define FRONT   131313131
#define BEHIND  (-121212121)

struct head {
    struct head *next;
    struct head *prev;
    int size;
    int who;                           /* the address malloc went back to */
    int front;                         /* FRONT minus the seal of everything else in the head */
    int kind;
};

#define HEAD    sizeof(struct head)

/* The word before the first argument is the address the call goes back to. */
#define CALLER(first) (((int *)&(first))[-1])

static struct head *blocks;            /* the newest first */
static int block_count;
static int mode = -1;                  /* -1: nobody has asked yet */
static int plain_ones;                 /* there may be blocks without a head */
/* Heads and marks are only looked at and changed by the thread that has this lock: its neighbours in the list belong to
   other threads, and their links are part of the seal. 2026-12-26: free() and realloc() looked before they had it, and
   good blocks were called damaged. */
static int lock;

/* Strict blocks take much memory and one entry each in the table of the kernel, which all programs share. When both were
   used up, nobody would get any memory at all, so strict blocks leave some. */
#define MOST_STRICT 999
static int strict_blocks;
static int strict_pages;
static int most_pages;                 /* half of what was free at the first one; 0: not asked yet */

/* --- the end --- */

static void (*message)(void);          /* what to say when the screen is as it was before the program */

/* Ends the program with exit code 1. Its atexit functions run first: a program with windows gives the screen back there.
   When one of them fails as well, the first message counts and the rest of them still runs; "failures" is for a fault that
   comes again and again. Another thread waits in exit() until all are ended. */
void __stop_with(void (*tell)(void))
{
    static int failures;
    if (message == NULL) {
        message = tell;
    }
    if (failures++ < 12) {
        exit(EXIT_FAILURE);
    }
    __heap_exit(EXIT_FAILURE);
}

void __heap_exit(int code)
{
    if (message) {
        (*message)();
    } else if (heap_check() > 0) {
        code = EXIT_FAILURE;
    }
    __syscall(SYS_EXIT, code, 0, 0, 0);
}

/* --- damage --- */

/* One number for all words of a head. If one of them changes, it does as well, because 2 has an inverse here.
   2026-12-26: only the address was in it, so a damaged size or link passed for a good one. */
static int seal(struct head *b, int kind)
{
    int n = (int)b->next;
    n = n + n + (int)b->prev;
    n = n + n + b->size;
    n = n + n + b->who;
    n = n + n + kind;
    if (kind == MARKED) {
        n = n + n + ((int *)b)[-1];    /* what malloc.c needs to free it */
    }
    return FRONT - n - (int)b;
}

#define SEAL(b)      ((b)->front = seal(b, (b)->kind))
#define IS_SEALED(b) ((b)->front == seal(b, (b)->kind) && ((b)->kind == MARKED || (b)->kind == STRICT))

/* Can the size and the links be believed? Also when only the kind is damaged, the word that is hit first. */
static int is_known(struct head *b)
{
    return b->front == seal(b, MARKED) || b->front == seal(b, STRICT);
}

static struct head *bad_block;
static char *bad_what;
static char *bad_function;
static int bad_who;

/* Where the kernel has put the program. 2026-12-26: was _start, but CC puts the program in front of that. */
static int program_base(void)
{
    struct procinfo info;
    int pid = __syscall(SYS_GETPID, 0, 0, 0, 0);
    for (int i = 0; __syscall(SYS_PROCINFO, i, (int)&info, 0, 0) == 1; i++) {
        if (info.pid == pid) {
            return info.base;
        }
    }
    return (int)_start;
}

/* An address as the kernel and the .SYM file count: from the start of the program. */
static void tell_offset(int address)
{
    __tell(" at offset ");
    __tell_number(address - program_base());
}

static void tell_block(struct head *b, const char *what)
{
    if (!is_known(b)) {
        __tell("heap: a block");
        __tell(what);
        __tell("\n");
        return;
    }
    __tell("heap: the block of ");
    __tell_number(b->size);
    __tell(b->size == 1 ? " tryte, made" : " trytes, made");
    tell_offset(b->who);
    __tell(what);
    __tell("\n");
}

static void tell_damage(void)
{
    if (bad_block) {
        tell_block(bad_block, bad_what);
    } else {
        __tell("heap: ");
        __tell(bad_what);
        __tell("\n");
    }
    __tell("heap: ");
    __tell(bad_function);
    tell_offset(bad_who);
    __tell(" has found it\n");
}

/* Whoever calls this has the lock. It goes back first, because the end of the program needs it as well. */
static void stop(struct head *b, char *what, char *function, int who)
{
    if (message == NULL) {
        message = tell_damage;
        bad_block = b;
        bad_what = what;
        bad_function = function;
        bad_who = who;
    }
    __leave(&lock);
    __stop_with(tell_damage);
}

static char before[] = " was written before its start";
static char behind[] = " was written behind its end";

static int *tail_of(struct head *b)
{
    return (int *)((char *)b + HEAD + b->size);
}

/* What is wrong with a block, or NULL. Whoever writes before a block meets the kind first, and the size last. */
static char *damage(struct head *b)
{
    if (!IS_SEALED(b)) {
        return before;
    }
    if (b->kind == MARKED && (tail_of(b)[0] != BEHIND || tail_of(b)[1] != BEHIND)) {
        return behind;
    }
    return NULL;
}

int heap_check(void)
{
    int count = 0;
    int left;
    struct head *b;
    __enter(&lock);
    left = block_count;
    for (b = blocks; b && left > 0; b = b->next) {
        char *what = damage(b);
        left--;
        if (what) {
            tell_block(b, what);
            count++;
            if (!is_known(b)) {
                if (left) {
                    __tell("heap: the blocks that are older cannot be checked\n");
                }
                left = 0;
                b = NULL;              /* its pointers may be wrong, too */
                break;
            }
        }
    }
    if (b || left) {
        __tell("heap: the list of blocks is damaged\n");
        count++;
    }
    __leave(&lock);
    return count;
}

/* --- making and freeing --- */

int heap_mode(int wanted)
{
    int old = mode < 0 ? HEAP_MARKED : mode;
    mode = wanted;
    return old;
}

/* SET HEAP=STRICT makes a program strict that says nothing about it itself. */
static void first_mode(void)
{
    int first = HEAP_MARKED;
    for (char **e = __environ; e && *e; e++) {
        if (strcmp(*e, "HEAP=STRICT") == 0) {
            first = HEAP_STRICT;
        }
    }
    mode = first;
}

/* How far a strict block with its head reaches into its pages, and how many pages that are. */
static int pages_of(int size)
{
    return (LABEL + HEAD + size + PAGE - 1) / PAGE;
}

/* Takes note of a new strict block; 0 when there are too many already, or it is too large. */
static int count_strict(int pages)
{
    int fits;
    __enter(&lock);
    if (most_pages == 0) {
        struct meminfo info;
        __syscall(SYS_MEMINFO, (int)&info, sizeof(info), 0, 0);
        most_pages = info.free / 2 / PAGE;
    }
    fits = strict_blocks < MOST_STRICT && strict_pages + pages < most_pages;
    if (fits) {
        strict_blocks++;
        strict_pages += pages;
    }
    __leave(&lock);
    return fits;
}

static void forget_strict(int pages)
{
    __enter(&lock);
    strict_blocks--;
    strict_pages -= pages;
    __leave(&lock);
}

static struct head *make_strict(int size)
{
    int pages = pages_of(size);
    int at;
    if (!count_strict(pages + 1)) {
        return NULL;
    }
    at = __syscall(SYS_ALLOC, (pages + 1) * PAGE - LABEL, 0, 0, 0);
    if (at && __syscall(SYS_FENCE, at, 0, 0, 0) < 0) {
        __syscall(SYS_FREE, at, 0, 0, 0);
        at = 0;
    }
    if (at == 0) {
        forget_strict(pages + 1);
        return NULL;
    }
    return (struct head *)(at - LABEL + pages * PAGE - size - HEAD);
}

/* The head of a neighbour gets another link and a new seal. A damaged one must not become a good one that way. */
static void check_neighbour(struct head *b, char *function, int who)
{
    if (b && !IS_SEALED(b)) {
        stop(b, before, function, who);
    }
}

static void *make(int size, char *function, int who)
{
    struct head *b = NULL;
    int kind = STRICT;
    if (mode < 0) {
        first_mode();
    }
    if (mode == HEAP_PLAIN) {
        plain_ones = 1;
        return __plain_malloc(size);
    }
    if (size < 1) {
        size = 1;
    }
    if (size > INT_MAX / 3) {
        errno = E_NOMEM;
        return NULL;
    }
    if (mode == HEAP_STRICT) {
        b = make_strict(size);
    }
    if (b == NULL) {
        kind = MARKED;
        b = __plain_malloc(size + HEAD + TAIL);
        if (b == NULL) {
            return NULL;
        }
    }
    b->size = size;
    b->who = who;
    b->kind = kind;
    if (kind == MARKED) {
        tail_of(b)[0] = BEHIND;
        tail_of(b)[1] = BEHIND;
    }
    __enter(&lock);
    check_neighbour(blocks, function, who);
    b->next = blocks;
    b->prev = NULL;
    SEAL(b);
    if (blocks) {
        blocks->prev = b;
        SEAL(blocks);
    }
    blocks = b;
    block_count++;
    __leave(&lock);
    return b + 1;
}

/* A damaged head can look like the one of a plain block, and in front of a plain one there may be memory of somebody else.
   So a block without a mark is looked up in the list. */
static int is_listed(struct head *b, char *function, int who)
{
    struct head *known;
    int left = block_count;
    for (known = blocks; known && known != b && left > 0; known = known->next) {
        check_neighbour(known, function, who);
        left--;
    }
    return known == b && left > 0;
}

/* The head of a block, or NULL when it is a plain one. Ends the program when the block is damaged. With the lock. */
static struct head *head_of(void *block, char *function, int who)
{
    struct head *b = (struct head *)block - 1;
    int kind = b->kind;
    char *what;
    if (kind == FREED) {
        stop(NULL, "a block was freed twice", function, who);
    }
    if (kind != MARKED && kind != STRICT && !is_listed(b, function, who)) {
        if (plain_ones && kind != 0 && kind <= CLASSES) {
            return NULL;
        }
        stop(NULL, "this address is not a block of malloc", function, who);
    }
    what = damage(b);
    if (what) {
        stop(b, what, function, who);
    }
    return b;
}

/* Takes a block out of the list. With the lock. */
static void take_out(struct head *b, char *function, int who)
{
    check_neighbour(b->prev, function, who);
    check_neighbour(b->next, function, who);
    if (b->prev) {
        b->prev->next = b->next;
        SEAL(b->prev);
    } else {
        blocks = b->next;
    }
    if (b->next) {
        b->next->prev = b->prev;
        SEAL(b->next);
    }
    block_count--;
    b->front = 0;
    if (b->kind == MARKED) {
        b->kind = FREED;
    }
}

static void release(void *block, char *function, int who)
{
    struct head *b;
    __enter(&lock);
    b = head_of(block, function, who);
    if (b) {
        take_out(b, function, who);
    }
    __leave(&lock);
    if (b == NULL) {
        __plain_free(block);
    } else if (b->kind == STRICT) {
        int pages = pages_of(b->size);
        int end = (int)block + b->size;
        forget_strict(pages + 1);
        __syscall(SYS_FREE, end - pages * PAGE + LABEL, 0, 0, 0);
    } else {
        __plain_free(b);
    }
}

void *__heap_malloc(int size)
{
    return make(size, "malloc", CALLER(size));
}

void __heap_free(void *block)
{
    if (block) {
        release(block, "free", CALLER(block));
    }
}

void *__heap_calloc(int count, int size)
{
    void *p;
    if (size > 0 && count > INT_MAX / size) {
        errno = E_NOMEM;
        return NULL;
    }
    p = make(count * size, "calloc", CALLER(count));
    if (p) {
        memset(p, 0, count * size);
    }
    return p;
}

/* Changes the size of a block where it is, if there is room. Returns 0 when it has to move; *old is its size. */
static int resize(void *block, int size, int *old, int who)
{
    struct head *b;
    int kind;
    int room;
    int done;
    __enter(&lock);
    b = head_of(block, "realloc", who);
    kind = b ? ((int *)b)[-1] : ((int *)block)[-1];
    room = kind < 0 ? -kind : 9 * kind;                /* what malloc.c has given for it */
    if (b == NULL) {
        *old = room;
        done = size <= room;
    } else {
        *old = b->size;
        done = size == b->size;
        if (!done && b->kind == MARKED && size <= room - HEAD - TAIL) {
            b->size = size;                            /* only the marks move */
            tail_of(b)[0] = BEHIND;
            tail_of(b)[1] = BEHIND;
            SEAL(b);
            done = 1;
        }
    }
    __leave(&lock);
    return done;
}

void *__heap_realloc(void *block, int size)
{
    void *moved;
    int old;
    if (block == NULL) {
        return make(size, "realloc", CALLER(block));
    }
    if (size < 1) {
        size = 1;
    }
    if (resize(block, size, &old, CALLER(block))) {
        return block;
    }
    moved = make(size, "realloc", CALLER(block));
    if (moved) {
        memcpy(moved, block, size < old ? size : old);
        release(block, "realloc", CALLER(block));
    }
    return moved;
}
