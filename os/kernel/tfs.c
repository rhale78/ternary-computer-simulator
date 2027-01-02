/* tfs.c - the file system of drive C:.
 *
 * On the disk: a boot sector, the FAT (one word per cluster: where the file goes on), the kernel, the
 * root directory, and then clusters of data. A cluster is one sector of 729 trytes, and a directory is
 * a file whose content is entries of 27 trytes, 27 of them to a sector.
 *
 * In memory: the whole FAT, a cache of sectors (disk.c), and one `node` for each file that is open, so
 * that two programs with the same file open agree about its size.
 *
 * The power can fail between any two sectors. So everything is written in an order: first the FAT, then what is
 * in the files, then the directories (tfs_settle). A directory on the disk therefore never leads to something that is
 * not there yet. And nothing it still leads to is overwritten: the clusters of a deleted file, or of the old content of a
 * file that is replaced, are given to others only when no directory on the disk knows them any more (release_chain).
 *
 * What is deleted is only negated. The first letter of its name and all pointers of its chain change their sign, so
 * they count as free, and tfs_undelete() can turn them back as long as nothing else has taken a place or a cluster.
 * To make sure of that, a deletion has a number. It is in the entry and at the end of the chain.
 *
 * One lock covers all of it. Every public function takes it at the start and gives it back at the end.
 */
#include "kernel.h"

struct node {
    int refs;
    int sector, slot;       /* where its directory entry is */
    int start, size;
    int straight;           /* so many clusters from `start` on are known to follow each other. 0 whenever start changes */
    int changed;            /* the date in the entry must be brought up to date */

    /* A file opened with O_CREATE gets new clusters. Its entry leads to the old ones until the last one closes it. */
    int undo;               /* 1: there was a file before, 2: there was none */
    int old, old_size;      /* what the entry still says, old = 0 when nothing is kept */
    int wanted;             /* its size if all had fitted that was written */
    int why;                /* the error of the last write that did not fit */
    int dropped;            /* the old content is to stay */
};

/* What a search for a path found. */
struct place {
    int dir;                /* first cluster of the directory it is in, 0 when that does not exist */
    int sector, slot;       /* its entry; sector 0 for the root directory */
    int free_sector, free_slot;     /* a place for a new entry, sector 0 if the directory is full */
    char name[NAMELEN + 1];
    struct dirent entry;
};

/* A word of the FAT: > 0 the file goes on there, -1 it ends, -3 reserved. All others are free: 0 was never used, or
   not by a file that was deleted, and below -3 it is the negated pointer or, at the end, the negated number. */
static int *fat;
static char *fat_dirty;     /* one flag for each sector of the FAT */
static int fat_first, fat_count, total, root, first_data;
static int free_clusters;
static int next_free;       /* where the search for a free cluster goes on */

/* Chains that belong to nobody any more, except on the disk. */
static int released[NBUF], released_count;
static int released_number[NBUF];   /* of the deletion, 0 if nobody will want it back */
static int last_number;
static int released_clusters;       /* counted in free_clusters already */
static struct node nodes[NNODE];

/* Programs list a directory by number: 0, 1, 2 ... Remembering where the last answer was found turns
   the walk from the start into a single step. */
static struct { int dir, index, cluster, slot; } last_read;

/* ---------------------------------------------------------------- the FAT */

static void fat_set(int cluster, int value)
{
    fat[cluster] = value;
    fat_dirty[2 * cluster / SECTOR] = 1;            /* a word can lie across two sectors */
    fat_dirty[(2 * cluster + 1) / SECTOR] = 1;
    disk_last_write = ticks;
}

#define IS_FREE(cluster) (fat[cluster] == 0 || fat[cluster] < -3)

static void let_go(void);

/* Takes a free cluster and appends it to the chain that ends in prev (0 for none). Returns 0 when the
   disk is full. The cluster right after prev is best, then the file can be read in one go. */
static int take_cluster(int prev)
{
    if (free_clusters == released_clusters) {
        if (free_clusters == 0) return 0;
        tfs_settle();
        let_go();
    }
    int c = prev + 1;
    if (prev == 0 || c >= total || !IS_FREE(c)) {
        c = next_free;
        while (!IS_FREE(c)) {
            c++;
            if (c >= total) c = first_data;
        }
        next_free = c;
    }
    free_clusters--;
    fat_set(c, -1);
    if (prev) fat_set(prev, c);
    return c;
}

/* For clusters that no directory on the disk knows. Returns how many there were. A long file has thousands of them, so
   others get a turn in between. The lock keeps them out of here. */
static int free_chain(int cluster, int number)
{
    int count = 0;
    while (cluster > 0) {
        if (need_resched) yield();
        int next = fat[cluster];
        fat_set(cluster, number == 0 ? 0 : next > 0 ? -next : -number);
        buf_drop(cluster);
        count++;
        cluster = next;
    }
    return count;
}

/* Frees the released chains. The directories must be on the disk. */
static void let_go(void)
{
    while (released_count) {
        released_count--;
        free_chain(released[released_count], released_number[released_count]);
    }
    released_clusters = 0;
}

/* For clusters that a directory on the disk may still lead to. */
static void release_chain(int cluster, int number)
{
    int count = 0;
    if (cluster <= 0) return;
    if (released_count == NBUF) {
        tfs_settle();
        let_go();
    }
    released_number[released_count] = number;
    released[released_count++] = cluster;
    for (; cluster > 0; cluster = fat[cluster]) {
        if (need_resched) yield();
        count++;
    }
    released_clusters += count;
    free_clusters += count;
}

static int flush_fat(void)
{
    int result = 0;
    for (int i = 0; i < fat_count; i++) {
        if (!fat_dirty[i]) continue;
        int run = 0;
        while (i + run < fat_count && fat_dirty[i + run]) fat_dirty[i + run++] = 0;
        if (disk_transfer(2, fat_first + i, (char *)fat + i * SECTOR, run) < 0) result = E_FAILED;
        i += run;
    }
    return result;
}

/* Brings the disk up to date, in the order that a power cut cannot hurt. */
int tfs_settle(void)
{
    int result = flush_fat();
    return buf_flush() < 0 ? E_FAILED : result;
}

/* ---------------------------------------------------------------- mounting */

static int boot_word(char *sector, int offset)
{
    return *(int *)(sector + offset);
}

static char volume_label[17];       /* one more than on the disk, so it always ends with 0 */

int tfs_mount(void)
{
    char *b = (char *)kalloc(SECTOR);
    if (disk_transfer(1, 0, b, 1) < 0) return E_FAILED;
    if (b[9] != 'T' || b[10] != 'F' || boot_word(b, 11) != 1) return E_FORMAT;
    total = boot_word(b, 13);
    fat_first = boot_word(b, 15);
    fat_count = boot_word(b, 17);
    root = boot_word(b, 19);
    first_data = boot_word(b, 21);
    kcopy(volume_label, b + 31, 16);
    mem_free(&kernel_heap, (int)b, 1);
    fat = (int *)kalloc(fat_count * SECTOR);
    fat_dirty = (char *)kalloc(fat_count);
    if (disk_transfer(1, fat_first, fat, fat_count) < 0) return E_FAILED;
    free_clusters = 0;
    next_free = first_data;
    last_number = total;                            /* so a number is never the number of a cluster */
    for (int i = root; i < total; i++) {
        /* The power failed while a file grew over two sectors of the FAT. Whoever took that cluster next would share it. */
        if (fat[i] > 0 && fat[i] < total && IS_FREE(fat[i])) fat_set(i, -1);
        if (IS_FREE(i)) free_clusters++;
        if (fat[i]) next_free = i + 1;              /* deleted files last longest when we go on behind all others */
        if (fat[i] < -last_number) last_number = -fat[i];
    }
    if (next_free >= total) next_free = first_data;
    return 0;
}

/* ---------------------------------------------------------------- directories */

static struct dirent *entries(int cluster)
{
    return (struct dirent *)buf_get(cluster)->data;
}

static void mark(int cluster)
{
    struct buf *b = buf_get(cluster);
    b->late = 1;
    buf_dirty(b);
}

/* A cluster for a directory. It is empty on the disk, too, before anything leads to it. */
static int take_directory_cluster(void)
{
    int c = take_cluster(0);
    if (2 * c % SECTOR == SECTOR - 1) {         /* its word lies across two sectors: no good when the directory grows */
        int other = take_cluster(0);
        if (other) {
            free_clusters += free_chain(c, 0);
            c = other;
        }
    }
    if (c) {
        struct buf *b = buf_new(c);
        buf_dirty(b);
        buf_save(b);
        flush_fat();
    }
    return c;
}

/* Looks for a name in one directory. Also notes the first place where a new entry could go. */
static int search(int dir, char *name, struct place *p)
{
    int wanted = upper(*name);              /* nearly every other name is out with its first letter */
    p->dir = dir;
    p->free_sector = 0;
    for (int cluster = dir; cluster > 0; cluster = fat[cluster]) {
        struct dirent *e = entries(cluster);
        for (int slot = 0; slot < DIRENTS; slot++, e++) {
            int first = e->name[0];
            if (first <= 0) {
                if (p->free_sector == 0) {
                    p->free_sector = cluster;
                    p->free_slot = slot;
                }
                if (first == 0) return E_NOTFOUND;          /* nothing comes after this */
            }
            else if ((first == wanted || first >= 'a' && first - 32 == wanted) && same_name(e->name, name)) {
                p->sector = cluster;
                p->slot = slot;
                p->entry = *e;
                return 0;
            }
        }
    }
    return E_NOTFOUND;
}

/* Follows an absolute path. E_NOTFOUND with p->dir set means: only the last part is missing. */
static int find(char *path, struct place *p)
{
    path += 3;                                              /* "C:\" */
    kfill(&p->entry, 0, sizeof(struct dirent) / 2);
    p->dir = 0;
    p->sector = 0;
    p->name[0] = 0;
    p->entry.name[0] = '\\';
    p->entry.name[1] = 0;
    p->entry.attr = ATTR_DIR;
    p->entry.cluster = root;
    p->entry.size = 0;
    while (*path) {
        int n = 0;
        while (*path && *path != '\\') {
            if (n == NAMELEN) {
                p->dir = 0;
                return E_NOTFOUND;                          /* longer than any name on the disk */
            }
            p->name[n++] = *path++;
        }
        p->name[n] = 0;
        if (__trit(p->entry.attr, 0) != 1) return E_NOTDIR;
        int result = search(p->entry.cluster, p->name, p);
        if (*path) path++;
        if (result < 0) {
            if (*path) p->dir = 0;
            return result;
        }
    }
    return 0;
}

static int is_dir(struct place *p) { return __trit(p->entry.attr, 0) == 1; }
static int is_readonly(struct place *p) { return __trit(p->entry.attr, 1) == 1; }

static int good_name(char *s)
{
    if (*s == 0 || device_name(s)) return 0;
    for (; *s; s++) {
        int c = upper(*s);
        if (c >= 'A' && c <= 'Z' || c >= '0' && c <= '9') continue;
        char *ok = "_-.~!#$%&()@^{}";
        while (*ok && *ok != c) ok++;
        if (*ok == 0) return 0;
    }
    return 1;
}

static void stamp(struct dirent *e)
{
    struct datetime now;
    wall_time(&now);
    e->date = (now.year * 100 + now.month) * 100 + now.day;
    e->time = (now.hour * 100 + now.minute) * 100 + now.second;
}

/* Writes a new entry where search() found room, adding a cluster to a directory that is full.
   Fills p->sector and p->slot. */
static int add_entry(struct place *p, struct dirent *entry)
{
    if (p->free_sector == 0) {
        int last = p->dir;
        while (fat[last] > 0) last = fat[last];
        int more = take_directory_cluster();
        if (more == 0) return E_DISKFULL;
        fat_set(last, more);
        p->free_sector = more;
        p->free_slot = 0;
    }
    p->sector = p->free_sector;
    p->slot = p->free_slot;
    entries(p->sector)[p->slot] = *entry;
    mark(p->sector);
    last_read.dir = 0;
    return 0;
}

static void remove_entry(int sector, int slot)
{
    entries(sector)[slot].name[0] = -1;
    mark(sector);
    last_read.dir = 0;
}

static int make_entry(struct place *p, int attr, int cluster)
{
    if (!good_name(p->name)) return E_INVALID;
    kfill(&p->entry, 0, sizeof(struct dirent) / 2);
    p->entry.reserved[0] = p->entry.reserved[1] = 0;
    for (int i = 0; p->name[i]; i++) p->entry.name[i] = p->name[i];
    p->entry.attr = attr;
    p->entry.cluster = cluster;
    stamp(&p->entry);
    return add_entry(p, &p->entry);
}

/* ---------------------------------------------------------------- open files */

static struct node *open_node(int sector, int slot)
{
    for (int i = 0; i < NNODE; i++) {
        if (nodes[i].refs && nodes[i].sector == sector && nodes[i].slot == slot) return &nodes[i];
    }
    return NULL;
}

static struct node *spare_node(void)
{
    for (int i = 0; i < NNODE; i++) {
        if (nodes[i].refs == 0) return &nodes[i];
    }
    return NULL;
}

static struct node *new_node(struct place *p)
{
    struct node *n = spare_node();
    if (n) {
        n->sector = p->sector;
        n->slot = p->slot;
        n->start = p->entry.cluster;
        n->straight = 0;
        n->size = p->entry.size;
        n->changed = n->undo = n->old = n->wanted = n->dropped = 0;
    }
    return n;
}

/* Copies start and size of a node into its directory entry. */
static void write_entry(struct node *n)
{
    struct dirent *e = entries(n->sector) + n->slot;
    e->cluster = n->start;
    e->size = n->size;
    if (n->changed) stamp(e);
    mark(n->sector);
}

static int open_locked(char *path, int mode, struct file *f)
{
    struct place p;
    int result = find(path, &p);
    int is_new = result == E_NOTFOUND;
    if (is_new && p.dir && (mode == O_CREATE || mode == O_APPEND)) {
        result = spare_node() ? make_entry(&p, 0, 0) : E_MANYOPEN;
    }
    if (result < 0) return result;
    if (is_dir(&p)) return E_ISDIR;
    if (mode != O_READ && is_readonly(&p)) return E_DENIED;
    struct node *n = open_node(p.sector, p.slot);
    if (n != NULL && mode == O_CREATE) return E_DENIED;     /* do not empty a file someone is using */
    if (n == NULL) n = new_node(&p);
    if (n == NULL) return E_MANYOPEN;
    n->refs++;
    if (mode == O_CREATE) {
        n->undo = 1 + is_new;
        n->old = n->start;
        n->changed = n->old != 0;
        n->start = n->straight = 0;
        n->size = 0;
    }
    f->node = n;
    f->pos = mode == O_APPEND ? n->size : 0;
    f->chain_cluster = 0;
    return 0;
}

int tfs_open(char *path, int mode, struct file *f)
{
    lock(tfs_lock);
    int result = open_locked(path, mode, f);
    unlock(tfs_lock);
    return result;
}

/* The next close() by the last one who has the file open brings the old content back. A file that was not there before
   goes away again, if also_new is set. Returns 0 when there is nothing to go back to. */
int tfs_undo(struct file *f, int also_new)
{
    struct node *n = f->node;
    if (n->undo == 0 || n->old == 0 && !also_new) return 0;
    n->dropped = 1;
    return 1;
}

/* The new content is thrown away. */
static void go_back(struct node *n)
{
    if (n->old) {                                           /* the entry was never changed */
        free_clusters += free_chain(n->start, 0);
        return;
    }
    release_chain(n->start, 0);
    n->start = n->straight = 0;
    n->size = 0;
    write_entry(n);
    if (n->undo == 2) remove_entry(n->sector, n->slot);
}

/* A file that did not fit keeps its old content, and the one who closes it is told. */
int tfs_close(struct file *f)
{
    struct node *n = f->node;
    int result = 0;
    lock(tfs_lock);
    if (n->refs == 1) {
        if (n->old && n->size < n->wanted) {
            n->dropped = 1;
            result = n->why;
        }
        if (n->dropped) go_back(n);
        else if (n->changed) {
            write_entry(n);
            release_chain(n->old, 0);
        }
    }
    n->refs--;
    unlock(tfs_lock);
    return result;
}

int tfs_size(struct file *f)
{
    return f->node->size;
}

/* The cluster that holds part number `index` of a file, or 0 past the end of its chain.
   Most files lie in one piece. How much of the beginning does is noted in the node as soon as somebody has gone along there,
   and then a seek needs no walk through the chain. (2027-01-01: CC and ASM jump about in LIBC.ASM, 500 clusters long, and spent
   4 to 12 % of their time here.) */
static int locate(struct file *f, int index)
{
    struct node *n = f->node;
    if (index < n->straight) {
        f->chain_index = index;
        return f->chain_cluster = n->start + index;
    }
    if (f->chain_cluster == 0 || index < f->chain_index || f->chain_index < n->straight) {
        if (n->start == 0) {
            f->chain_index = f->chain_cluster = 0;
            return 0;
        }
        if (n->straight == 0) n->straight = 1;
        f->chain_index = n->straight - 1;
        f->chain_cluster = n->start + n->straight - 1;
    }
    while (f->chain_index < index) {
        int next = fat[f->chain_cluster];
        if (next <= 0) return 0;
        if (next == f->chain_cluster + 1 && f->chain_index == n->straight - 1) n->straight++;
        f->chain_cluster = next;
        f->chain_index++;
    }
    return f->chain_cluster;
}

/* As locate(), but adds one cluster at the end if that is what is missing. */
static int locate_or_grow(struct file *f, int index)
{
    int cluster = locate(f, index);
    if (cluster) return cluster;
    int last = f->chain_cluster;                            /* locate() stopped at the end of the chain */
    cluster = take_cluster(last);
    if (cluster == 0) return 0;
    if (last == 0) f->node->start = cluster;
    f->chain_cluster = cluster;
    f->chain_index = index;
    return cluster;
}

/* How many clusters from here on lie side by side on the disk and are not in the cache. */
static int straight_run(int cluster, int most)
{
    int run = 1;
    while (run < most && fat[cluster + run - 1] == cluster + run && buf_cached(cluster + run) == NULL) run++;
    return run;
}

/* The disk controller reaches only RAM and upper RAM. A program may also read a picture straight into video memory. */
static int in_ram(char *buf, int n)
{
    return (int)buf + n - 1 <= USER_HIGH || (int)buf >= UPPER_LOW;
}

int tfs_read(struct file *f, char *buf, int n)
{
    int failed = 0;
    lock(tfs_lock);
    int left = f->node->size - f->pos;
    if (n > left) n = left;
    int done = 0;
    while (done < n) {
        int offset = f->pos % SECTOR;
        int part = SECTOR - offset;
        if (part > n - done) part = n - done;
        int cluster = locate(f, f->pos / SECTOR);
        if (cluster == 0) break;                            /* a damaged chain; CHKDSK will say so */
        if (part == SECTOR && buf_cached(cluster) == NULL && in_ram(buf, n)) {
            /* Whole sectors go straight to the program. The clusters of an open file cannot be given
               to another file, so the file system is free for others while the disk works. */
            int run = straight_run(cluster, (n - done) / SECTOR);
            unlock(tfs_lock);
            int result = disk_transfer(1, cluster, buf + done, run);
            lock(tfs_lock);
            failed = result < 0;
            part = run * SECTOR;
        } else {
            struct buf *b = buf_get(cluster);
            failed = buf_failed(b);
            if (!failed) kcopy(buf + done, b->data + offset, part);
        }
        if (failed) break;
        done += part;
        f->pos += part;
    }
    unlock(tfs_lock);
    return done == 0 && failed ? E_FAILED : done;
}

/* As straight_run(), for writing: adds clusters as long as the file grows in one piece. */
static int grow_run(struct file *f, int cluster, int most)
{
    int index = f->pos / SECTOR;
    int run = 1;
    while (run < most && locate_or_grow(f, index + run) == cluster + run && buf_cached(cluster + run) == NULL) run++;
    return run;
}

/* Writes at f->pos; buf NULL writes zeros. Returns how much fitted on the disk, or E_FAILED when the disk
   refused the first part already. */
static int write_some(struct file *f, char *buf, int n)
{
    struct node *node = f->node;
    int done = 0;
    while (done < n) {
        int offset = f->pos % SECTOR;
        int part = SECTOR - offset;
        if (part > n - done) part = n - done;
        int cluster = locate_or_grow(f, f->pos / SECTOR);
        if (cluster == 0) break;
        if (part == SECTOR && buf != NULL && buf_cached(cluster) == NULL && in_ram(buf, n)) {
            int run = grow_run(f, cluster, (n - done) / SECTOR);
            if (disk_transfer(2, cluster, buf + done, run) < 0) return done ? done : E_FAILED;
            disk_last_write = ticks;
            part = run * SECTOR;
        } else {
            int whole = offset == 0 && f->pos + part >= node->size;     /* nothing old to keep */
            struct buf *b = whole ? buf_new(cluster) : buf_get(cluster);
            if (buf_failed(b)) return done ? done : E_FAILED;
            if (buf != NULL) kcopy(b->data + offset, buf + done, part);
            else for (int i = 0; i < part; i++) b->data[offset + i] = 0;
            buf_dirty(b);
        }
        done += part;
        f->pos += part;
        if (f->pos > node->size) node->size = f->pos;
    }
    return done;
}

/* After a change of what is in a file. While its old content is kept, the entry stays as it is until the last close. */
static void content_changed(struct node *n, int size, int start)
{
    int first = n->changed == 0;
    n->changed = 1;
    if (n->old == 0 && (first || n->size != size || n->start != start)) write_entry(n);
}

int tfs_write(struct file *f, char *buf, int n)
{
    if (n <= 0) return 0;
    lock(tfs_lock);
    int size = f->node->size;
    int start = f->node->start;
    int done = 0;
    if (f->mode == O_APPEND) f->pos = size;
    if (f->pos + n > f->node->wanted) f->node->wanted = f->pos + n;
    f->node->why = E_DISKFULL;
    if (f->pos > size) {                                    /* fill the gap a seek has left */
        int gap = f->pos - size;
        if (gap / SECTOR > free_clusters) done = E_DISKFULL;    /* find out before it is filled up */
        else {
            f->pos = size;
            int filled = write_some(f, NULL, gap);
            if (filled < gap) done = filled < 0 ? filled : E_DISKFULL;
        }
    }
    if (done < 0 && f->node->size == size && f->node->start == start) {
        unlock(tfs_lock);
        return done;
    }
    if (done == 0) done = write_some(f, buf, n);
    if (done < 0) f->node->why = done;
    content_changed(f->node, size, start);
    unlock(tfs_lock);
    return done == 0 ? E_DISKFULL : done;
}

/* Sectors that the disk copies in one go: 24 milliseconds, less than a program that writes 60 KT keeps the others waiting.
   Each go costs the processor about 5,000 cycles, so short ones would slow down everybody. */
#define COPY_RUN 162

/* Copies as many sectors as lie side by side in both files, at most n trytes. Both places are the beginning of a sector. */
static int copy_run(struct file *from, struct file *to, int n)
{
    int most = (n + SECTOR - 1) / SECTOR;
    int source = locate(from, from->pos / SECTOR);
    int target = source ? locate_or_grow(to, to->pos / SECTOR) : 0;
    int run = 1;
    if (source == 0) return 0;                              /* a damaged chain; the one who reads finds the same */
    if (target == 0) return E_DISKFULL;
    int *a = &fat[source];
    int *b = &fat[target];
    if (*b != -1) while (run < most && a[run - 1] == source + run && b[run - 1] == target + run) run++;
    else {
        /* As grow_run(), but the chain grows right here: with a call for every cluster this took half as long as the disk. */
        int next = target;
        int last = target + most;
        int was;
        if (last > total) last = total;
        if (last > target + 1 + free_clusters - released_clusters) last = target + 1 + free_clusters - released_clusters;
        source -= target;
        while (++next < last && *a++ == source + next && (was = b[1]) <= 0 && (was == 0 || was < -3)) *b++ = next;
        *b = -1;
        source += target;
        run = b - &fat[target] + 1;
        free_clusters -= run - 1;
        for (int i = 2 * target / SECTOR; i <= (2 * (target + run) - 1) / SECTOR; i++) fat_dirty[i] = 1;
    }
    from->chain_cluster = source + run - 1;                 /* saves locate() the walk */
    from->chain_index += run - 1;
    to->chain_cluster = target + run - 1;
    to->chain_index += run - 1;
    if (buf_aside(source, target, run) < 0) return E_FAILED;
    if (disk_transfer(3, source, (void *)target, run) < 0) return E_FAILED;
    disk_last_write = ticks;
    return run * SECTOR < n ? run * SECTOR : n;
}

/* The disk copies up to n trytes from one file to the other, and nothing of it comes into memory. The answer is 0 when it cannot, or when
   `from` has come to its end. The order on the disk is the same as in tfs_write(): the content first, the entry later. A sector that is
   not full is copied as a whole, but only to the end of a file, where nothing is behind it. */
int tfs_copy(struct file *from, struct file *to, int n)
{
    struct node *node = to->node;
    int done = 0;
    int result = 1;
    if (from->node == node) return 0;
    while (result > 0 && done < n && !current->killed) {
        lock(tfs_lock);
        int size = node->size;
        int start = node->start;
        if (to->mode == O_APPEND) to->pos = size;
        int part = from->node->size - from->pos;
        if (part > n - done) part = n - done;
        if (part > COPY_RUN * SECTOR) part = COPY_RUN * SECTOR;
        if (to->pos + part < size) part -= part % SECTOR;
        if (part <= 0 || from->pos % SECTOR || to->pos % SECTOR || to->pos > size) result = 0;
        else {
            if (to->pos + part > node->wanted) node->wanted = to->pos + part;
            node->why = E_DISKFULL;
            result = copy_run(from, to, part);
            if (result > 0) {
                from->pos += result;
                to->pos += result;
                done += result;
                if (to->pos > node->size) node->size = to->pos;
            }
            else if (result < 0) node->why = result;
            content_changed(node, size, start);
        }
        unlock(tfs_lock);
        if (need_resched) yield();                          /* or the one who waits for the lock would find it taken again */
    }
    return done ? done : result > 0 ? 0 : result;
}

/* ---------------------------------------------------------------- whole files and directories */

/* A new number for a deletion. The clock is in it, because after the next start there may be entries whose number
   nothing in the FAT reminds of any more. That of the chip, which nobody can set back. */
static int next_number(void)
{
    int days = ((__in(PORT_YEAR) - 2020) * 12 + __in(PORT_MONTH)) * 31 + __in(PORT_DAY);
    int now = ((days * 24 + __in(PORT_HOUR)) * 60 + __in(PORT_MINUTE)) * 4;
    if (now > last_number) last_number = now;
    return ++last_number;
}

static int delete_locked(char *path)
{
    struct place p;
    int result = find(path, &p);
    if (result < 0) return result;
    if (is_dir(&p)) return E_ISDIR;
    if (is_readonly(&p) || open_node(p.sector, p.slot)) return E_DENIED;
    int number = p.entry.cluster ? next_number() : 0;
    release_chain(p.entry.cluster, number);
    struct dirent *e = entries(p.sector) + p.slot;
    e->name[0] = -e->name[0];
    *(int *)e->reserved = number;
    mark(p.sector);
    last_read.dir = 0;
    return 0;
}

int tfs_delete(char *path)
{
    lock(tfs_lock);
    int result = delete_locked(path);
    unlock(tfs_lock);
    return result;
}

/* Does the negated chain of a deleted file still have all of its clusters? */
static int is_whole(struct dirent *e)
{
    int cluster = e->cluster;
    int left = (e->size + SECTOR - 1) / SECTOR;
    if (left == 0) return cluster == 0;
    while (cluster >= first_data && cluster < total && IS_FREE(cluster)) {
        if (need_resched) yield();
        if (--left == 0) return fat[cluster] == -*(int *)e->reserved;
        cluster = -fat[cluster];
    }
    return 0;
}

/* The entry number `from` of a directory, or the first deleted one behind it. Returns its number + 1, 0 at the end. */
static int next_deleted(int dir, int from, struct dirent *entry)
{
    int number = 0;
    for (int cluster = dir; cluster > 0; cluster = fat[cluster]) {
        for (int slot = 0; slot < DIRENTS; slot++, number++) {
            struct dirent *e = entries(cluster) + slot;
            if (e->name[0] == 0) return 0;
            if (number < from || e->name[0] >= -1) continue;        /* -1: a directory, or it was renamed */
            *entry = *e;
            entry->name[0] = -entry->name[0];
            return number + 1;
        }
    }
    return 0;
}

/* Chains that wait to be given back are not negated yet. */
static void let_all_go(void)
{
    if (released_count == 0) return;
    tfs_settle();
    let_go();
}

int tfs_deleted(char *path, int from, struct dirent *entry)
{
    struct place p;
    struct dirent e;
    lock(tfs_lock);
    int result = find(path, &p);
    if (result == 0) {
        let_all_go();
        result = is_dir(&p) ? next_deleted(p.entry.cluster, from, &e) : E_NOTDIR;
    }
    if (result > 0) {
        int whole = is_whole(&e);
        e.reserved[0] = whole;
        e.reserved[1] = 0;
        *entry = e;
    }
    unlock(tfs_lock);
    return result;
}

static int undelete_locked(char *path, int number)
{
    struct place p;
    struct dirent e;
    int result = find(path, &p);
    if (result == 0) return E_EXISTS;
    if (result != E_NOTFOUND || p.dir == 0) return result;
    if (!good_name(p.name)) return E_INVALID;
    if (number <= 0 || next_deleted(p.dir, number - 1, &e) != number) return E_NOTFOUND;
    let_all_go();
    if (!is_whole(&e)) return E_FAILED;
    int next;
    for (int cluster = e.cluster; cluster > 0; cluster = next) {
        if (need_resched) yield();
        next = -fat[cluster];
        if (next == *(int *)e.reserved) next = -1;
        fat_set(cluster, next);
        free_clusters--;
    }
    for (int i = 0; i < NAMELEN; i++) e.name[i] = 0;
    for (int j = 0; p.name[j]; j++) e.name[j] = p.name[j];
    e.reserved[0] = e.reserved[1] = 0;
    int sector = p.dir;
    for (number--; number >= DIRENTS; number -= DIRENTS) sector = fat[sector];
    entries(sector)[number] = e;
    mark(sector);
    last_read.dir = 0;
    return 0;
}

int tfs_undelete(char *path, int number)
{
    lock(tfs_lock);
    int result = undelete_locked(path, number);
    unlock(tfs_lock);
    return result;
}

/* Is `path` inside the directory `dir`, or that directory itself? */
int inside(char *path, char *dir)
{
    while (*dir) {
        if (upper(*path) != upper(*dir)) return 0;
        path++;
        dir++;
    }
    return *path == 0 || *path == '\\';
}

static int rename_locked(char *from, char *to)
{
    struct place a;
    struct place b;
    int result = find(from, &a);
    if (result < 0) return result;
    if (a.sector == 0 || open_node(a.sector, a.slot)) return E_DENIED;
    result = find(to, &b);
    if (result == 0) {
        if (a.sector != b.sector || a.slot != b.slot) return E_EXISTS;      /* same entry: only the case changes */
    }
    else if (result != E_NOTFOUND || b.dir == 0) return result;
    if (!good_name(b.name)) return E_INVALID;
    if (is_dir(&a) && a.dir != b.dir && inside(to, from)) return E_DENIED;
    for (int i = 0; i < NAMELEN; i++) a.entry.name[i] = 0;
    for (int j = 0; b.name[j]; j++) a.entry.name[j] = b.name[j];
    if (a.dir == b.dir) {
        entries(a.sector)[a.slot] = a.entry;
        mark(a.sector);
        return 0;
    }
    result = add_entry(&b, &a.entry);
    if (result < 0) return result;
    tfs_settle();                                           /* better two names after a power cut than none */
    remove_entry(a.sector, a.slot);
    return 0;
}

int tfs_rename(char *from, char *to)
{
    lock(tfs_lock);
    int result = rename_locked(from, to);
    unlock(tfs_lock);
    return result;
}

/* The entry of `to` gets the content of `from` in one step, so whenever the power fails, there is a file of that name. */
static int replace_locked(char *from, char *to)
{
    struct place a;
    struct place b;
    int result = find(from, &a);
    if (result < 0) return result;
    if (is_dir(&a)) return E_ISDIR;
    result = find(to, &b);
    if (result == E_NOTFOUND || result == 0 && a.sector == b.sector && a.slot == b.slot) return rename_locked(from, to);
    if (result < 0) return result;
    if (is_dir(&b)) return E_ISDIR;
    if (is_readonly(&b) || open_node(a.sector, a.slot) || open_node(b.sector, b.slot)) return E_DENIED;
    for (int i = 0; i < NAMELEN; i++) a.entry.name[i] = b.entry.name[i];
    entries(b.sector)[b.slot] = a.entry;
    mark(b.sector);
    if (a.sector != b.sector) tfs_settle();                 /* two names for a moment, as when renaming */
    remove_entry(a.sector, a.slot);
    release_chain(b.entry.cluster, 0);
    return 0;
}

int tfs_replace(char *from, char *to)
{
    lock(tfs_lock);
    int result = replace_locked(from, to);
    unlock(tfs_lock);
    return result;
}

static int mkdir_locked(char *path)
{
    struct place p;
    int result = find(path, &p);
    if (result == 0) return E_EXISTS;
    if (result != E_NOTFOUND || p.dir == 0) return result;
    if (!good_name(p.name)) return E_INVALID;
    int cluster = take_directory_cluster();
    if (cluster == 0) return E_DISKFULL;
    result = make_entry(&p, ATTR_DIR, cluster);
    if (result < 0) free_clusters += free_chain(cluster, 0);
    return result;
}

int tfs_mkdir(char *path)
{
    lock(tfs_lock);
    int result = mkdir_locked(path);
    unlock(tfs_lock);
    return result;
}

static int is_empty(int dir)
{
    for (int cluster = dir; cluster > 0; cluster = fat[cluster]) {
        struct dirent *e = entries(cluster);
        for (int slot = 0; slot < DIRENTS; slot++) {
            if (e[slot].name[0] == 0) return 1;
            if (e[slot].name[0] > 0) return 0;
        }
    }
    return 1;
}

static int rmdir_locked(char *path)
{
    struct place p;
    int result = find(path, &p);
    if (result < 0) return result;
    if (!is_dir(&p)) return E_NOTDIR;
    if (p.sector == 0 || is_readonly(&p)) return E_DENIED;
    if (!is_empty(p.entry.cluster)) return E_NOTEMPTY;
    release_chain(p.entry.cluster, 0);
    remove_entry(p.sector, p.slot);
    return 0;
}

int tfs_rmdir(char *path)
{
    lock(tfs_lock);
    int result = rmdir_locked(path);
    unlock(tfs_lock);
    return result;
}

int tfs_stat(char *path, struct dirent *entry)
{
    struct place p;
    lock(tfs_lock);
    int result = find(path, &p);
    if (result == 0 && entry) *entry = p.entry;
    unlock(tfs_lock);
    return result;
}

/* Copies the entry number `index` (deleted ones do not count). */
static int nth_entry(int dir, int index, struct dirent *entry)
{
    int cluster = dir, slot = 0, i = 0;
    if (last_read.dir == dir && index > last_read.index) {
        cluster = last_read.cluster;
        slot = last_read.slot + 1;
        i = last_read.index + 1;
    }
    for (; cluster > 0; cluster = fat[cluster]) {
        struct dirent *e = entries(cluster);
        for (; slot < DIRENTS; slot++) {
            if (e[slot].name[0] == 0) return 0;
            if (e[slot].name[0] < 0) continue;
            if (i == index) {
                *entry = e[slot];
                last_read.dir = dir;
                last_read.index = index;
                last_read.cluster = cluster;
                last_read.slot = slot;
                return 1;
            }
            i++;
        }
        slot = 0;
    }
    return 0;
}

int tfs_readdir(char *path, int index, struct dirent *entry)
{
    struct place p;
    if (index < 0) return E_INVALID;
    lock(tfs_lock);
    int result = find(path, &p);
    if (result == 0) result = is_dir(&p) ? nth_entry(p.entry.cluster, index, entry) : E_NOTDIR;
    unlock(tfs_lock);
    return result;
}

int tfs_setattr(char *path, int attr)
{
    struct place p;
    lock(tfs_lock);
    int result = find(path, &p);
    if (result == 0 && p.sector == 0) result = E_DENIED;
    if (result == 0) {
        attr = (attr | 0) @ 39;                             /* no negative trits; 39 = 3 + 9 + 27: all but the directory trit */
        if (is_dir(&p)) attr += ATTR_DIR;
        entries(p.sector)[p.slot].attr = attr;
        mark(p.sector);
    }
    unlock(tfs_lock);
    return result;
}

int tfs_sync(void)
{
    lock(tfs_lock);
    int result = tfs_settle();
    if (released_count) {
        let_go();
        if (flush_fat() < 0) result = E_FAILED;
    }
    unlock(tfs_lock);
    return result;
}

int tfs_dirty(void)
{
    if (disk_dirty_count || released_count) return 1;
    for (int i = 0; i < fat_count; i++) {
        if (fat_dirty[i]) return 1;
    }
    return 0;
}

void tfs_info(struct diskinfo *info)
{
    info->total = total;
    info->free = free_clusters;
    info->sector = SECTOR;
    scopy(info->label, volume_label, 17);
}
