/* malloc.c - memory in small pieces.
   The kernel's alloc() is a system call and keeps a list of blocks, which is slow for thousands of little ones.
   So small blocks are cut from larger chunks, and freed ones wait on a list for the next request of that size.

   Every block has one word in front of it. Its sign tells the two kinds apart:
     +n   a small block of class n, with room for 9 * n trytes
     -n   a large block of n trytes that came straight from the kernel */
#include <stdlib.h>
#include <string.h>
#include <limits.h>
#include <sys.h>
#include "internal.h"

#define HEADER    2
#define CLASSES   81                       /* small means up to 9 * 81 = 729 trytes */
#define CHUNK     (4 * 729 - 8)            /* the kernel gives whole pages of 729 trytes and needs 8 for its label */

struct free_block {
    struct free_block *next;
};

static struct free_block *free_lists[CLASSES + 1];
static char *chunk;
static int chunk_left;
static int in_use;                         /* the lock, for a program with several threads */

static void give_back(int *block);

/* Cuts a new small block. What is left of an old chunk is too small for this class and waits for a smaller one. */
static char *cut(int size)
{
    char *p;
    if (chunk_left < size) {
        if (chunk_left >= HEADER + 9) {
            *(int *)chunk = (chunk_left - HEADER) / 9;
            give_back((int *)(chunk + HEADER));
            chunk_left = 0;
        }
        p = (char *)__syscall(SYS_ALLOC, CHUNK, 0, 0, 0);
        if (p == NULL) {
            return NULL;
        }
        chunk = p;
        chunk_left = CHUNK;
    }
    p = chunk;
    chunk += size;
    chunk_left -= size;
    return p;
}

/* A small block goes on the list of its class. */
static void give_back(int *block)
{
    struct free_block *freed = (struct free_block *)block;
    int class = block[-1];
    freed->next = free_lists[class];
    free_lists[class] = freed;
}

/* A small block, from the list or a new one. Several threads may come here at once. */
static char *take(int class)
{
    char *p;
    __enter(&in_use);
    p = (char *)free_lists[class];
    if (p) {
        free_lists[class] = free_lists[class]->next;
    } else {
        p = cut(9 * class + HEADER);
        if (p) {
            *(int *)p = class;
            p += HEADER;
        }
    }
    __leave(&in_use);
    return p;
}

void *malloc(int size)
{
    char *p;
    int class;
    if (size <= 0) {
        size = 1;
    }
    if (size > 9 * CLASSES) {
        p = (char *)__syscall(SYS_ALLOC, size + HEADER, 0, 0, 0);
        if (p == NULL) {
            errno = E_NOMEM;
            return NULL;
        }
        *(int *)p = -size;
        return p + HEADER;
    }
    class = (size + 8) / 9;
    if (free_lists[class] && __lock == NULL) {
        struct free_block *block = free_lists[class];
        free_lists[class] = block->next;
        return block;
    }
    p = take(class);
    if (p == NULL) {
        errno = E_NOMEM;
    }
    return p;
}

void free(void *block)
{
    int kind;
    if (block == NULL) {
        return;
    }
    kind = ((int *)block)[-1];
    if (kind < 0) {
        __syscall(SYS_FREE, (int)((char *)block - HEADER), 0, 0, 0);
    } else {
        struct free_block *freed = block;
        if (__lock) {
            (*__lock)(&in_use);
            give_back(block);
            (*__unlock)(&in_use);
            return;
        }
        freed->next = free_lists[kind];
        free_lists[kind] = freed;
    }
}

void *calloc(int count, int size)
{
    void *p;
    if (size > 0 && count > INT_MAX / size) {
        errno = E_NOMEM;
        return NULL;
    }
    p = malloc(count * size);
    if (p) {
        memset(p, 0, count * size);
    }
    return p;
}

void *realloc(void *block, int size)
{
    void *moved;
    int kind;
    int room;
    if (block == NULL) {
        return malloc(size);
    }
    kind = ((int *)block)[-1];
    room = kind < 0 ? -kind : 9 * kind;
    if (size <= room) {
        return block;
    }
    moved = malloc(size);
    if (moved) {
        memcpy(moved, block, room);
        free(block);
    }
    return moved;
}
