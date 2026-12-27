/* disk.c - the disk controller, and a cache of sectors above it.
 *
 * The cache is write-back: a changed sector stays in memory, marked dirty, until it is pushed out by
 * others, somebody calls sync(), or the system process finds the disk quiet. Everything in the cache is
 * protected by the file system lock. The controller has its own lock, because large reads go straight
 * into program memory while the file system is free for others.
 */
#include "kernel.h"

int disk_dirty_count;           /* dirty sectors in the cache */
int disk_last_write;            /* tick of the last change */

static struct buf *bufs;
static char *where;             /* for every sector: 1 + index of its buffer, 0 when not cached */
static int sectors;
static int hand;                /* next candidate for eviction */

void disk_init(void)
{
    sectors = __in(PORT_DISKSIZE);
    bufs = (struct buf *)kalloc(NBUF * sizeof(struct buf));
    where = (char *)kalloc(sectors + 1);
    for (int i = 0; i < NBUF; i++) bufs[i].sector = -1;
}

void disk_interrupt(void)
{
    wakeup(&disk_lock->held);
}

/* Moves whole sectors between the disk and memory (1 reads, 2 writes), or copies them to the sector `address` (3). The process sleeps until the controller is done. */
int disk_transfer(int command, int sector, void *address, int count)
{
    lock(disk_lock);
    int f = irq_off();
    __out(PORT_DISKSEC, sector);
    __out(PORT_DISKADDR, (int)address);
    __out(PORT_DISKCNT, count);
    __out(PORT_DISKCMD, command);
    while (__in(PORT_DISKSTAT) == 1) sleep_on(&disk_lock->held, 0);
    irq_restore(f);
    int status = __in(PORT_DISKSTAT);
    unlock(disk_lock);
    return status == 0 ? 0 : E_FAILED;
}

static int write_back(struct buf *b)
{
    b->dirty = 0;
    disk_dirty_count--;
    int result = disk_transfer(2, b->sector, b->data, 1);
    if (result < 0) klog("disk: a sector could not be written\n");
    return result;
}

int buf_save(struct buf *b)
{
    return b->dirty ? write_back(b) : 0;
}

/* The clock algorithm: the hand goes round and takes the first buffer that was not used since the hand
   came by last time. A cheap stand-in for "least recently used". */
static struct buf *evict(void)
{
    for (;;) {
        struct buf *b = &bufs[hand];
        hand = (hand + 1) % NBUF;
        if (b->used) {
            b->used = 0;
            continue;
        }
        if (b->dirty && b->late) tfs_settle();          /* what it leads to must be on the disk before it */
        else buf_save(b);
        if (b->sector >= 0) where[b->sector] = 0;
        b->sector = -1;
        return b;
    }
}

struct buf *buf_cached(int sector)
{
    int i = where[sector];
    return i ? &bufs[i - 1] : NULL;
}

static struct buf *claim(int sector)
{
    struct buf *b = evict();
    b->sector = sector;
    b->used = 1;
    b->late = 0;
    where[sector] = 1 + (b - bufs);
    return b;
}

struct buf *buf_get(int sector)
{
    if (sector < 0 || sector >= sectors) panic("Disk structure points outside the disk:", sector);
    struct buf *b = buf_cached(sector);
    if (b == NULL) {
        b = claim(sector);
        if (disk_transfer(1, sector, b->data, 1) < 0) {
            klog("disk: a sector could not be read\n");
            kfill(b->data, 0, (SECTOR + 1) / 2);        /* looks empty, and is not kept */
            where[sector] = 0;
            b->sector = -1;
        }
    }
    b->used = 1;
    return b;
}

/* Did buf_get() really find this sector? */
int buf_failed(struct buf *b)
{
    return b->sector < 0;
}

/* For a sector whose old contents do not matter. */
struct buf *buf_new(int sector)
{
    struct buf *b = buf_cached(sector);
    if (b == NULL) b = claim(sector);
    b->used = 1;
    kfill(b->data, 0, (SECTOR + 1) / 2);
    return b;
}

void buf_dirty(struct buf *b)
{
    if (!b->dirty) {
        b->dirty = 1;
        disk_dirty_count++;
    }
    disk_last_write = ticks;
}

void buf_drop(int sector)
{
    struct buf *b = buf_cached(sector);
    if (b == NULL) return;
    if (b->dirty) {
        b->dirty = 0;
        disk_dirty_count--;
    }
    b->used = 0;
    b->sector = -1;
    where[sector] = 0;
}

/* The disk is about to copy sectors by itself. What the cache holds of the source must be there, and what it holds of the target is old. */
int buf_aside(int from, int to, int count)
{
    char *a = where + from;
    char *b = where + to;
    for (int i = 0; i < count; i++) {
        /* Two sectors at a time, because mostly there is nothing. */
        while (i < count && *(int *)(a + i) == 0 && *(int *)(b + i) == 0) i += 2;
        if (i >= count) break;
        if (a[i] && buf_save(&bufs[a[i] - 1]) < 0) return E_FAILED;
        if (b[i]) buf_drop(to + i);
    }
    return 0;
}

/* First the content of files, then the directories that tell where it is and how long. */
int buf_flush(void)
{
    int result = 0;
    for (int late = 0; late < 2; late++) {
        for (int i = 0; i < NBUF; i++) {
            if (bufs[i].late == late && buf_save(&bufs[i]) < 0) result = E_FAILED;
        }
    }
    return result;
}
