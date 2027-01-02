/* library.c - shared libraries: code that is in memory once, for all programs that use it.
 *
 * A library has two parts. The shared part is code and constants; its pages belong to LIBRARY, which everybody may read and nobody
 * may change. The variables are in the block of each program, behind its own. The code finds them through the base word, the first
 * word of the shared part: schedule() writes it when another program gets the processor.
 *
 * C:\STORE has one file for each version and build. A program names the version and the checksum it was built with and gets exactly that one
 * or none at all. docs/spec/14-shared-libraries.md has the formats.
 *
 * A library stays in memory when nobody uses it any more, because the next program will want it. When memory runs short, mem.c calls
 * library_forget(), which gives back what is not in use. Everything else here runs under load_lock, see spawn().
 */
#include "kernel.h"

#define NLIBRARY 27                 /* in memory at the same time */

struct library {
    char id[12];                    /* name and version, as in the files */
    int checksum;
    int base;                       /* the shared part, and behind it what every new program needs: first values and lists. 0: free */
    int shared, values, variables;  /* sizes; `variables` has the values in it */
    int shared_addresses, own_addresses;    /* how many */
    int lists;                      /* where the first of these two lists begins */
    int uses, records, end;         /* how many libraries it needs itself, where the list of them is and where that ends */
    int users;                      /* programs, and the loader while it is at work */
};

struct library_file {               /* the head of a .LIB */
    char magic[2];
    int format;
    char id[12];
    int checksum, shared, values, zeros, relocations, shared_addresses, own_addresses, uses;
    int body;                       /* trytes behind the head */
    char reserved[2];
};

struct binding bindings[NPROC][NBINDING + 1];

static struct library libraries[NLIBRARY];
static struct library_file head;
static char path[PATHMAX];

static struct library *find(struct library_record *want)
{
    for (struct library *l = libraries; l < &libraries[NLIBRARY]; l++) {
        if (l->base == 0 || l->checksum != want->checksum) continue;
        int i = 0;
        while (i < 12 && l->id[i] == want->id[i]) i++;
        if (i == 12) return l;
    }
    return NULL;
}

int library_forget(void)
{
    int count = 0;
    for (struct library *l = libraries; l < &libraries[NLIBRARY]; l++) {
        if (l->base == 0 || l->users) continue;
        announce_library(2, l->base, l->shared, "");
        mem_free(&user_heap, l->base, LIBRARY);
        l->base = 0;
        count++;
    }
    return count;
}

static char *put_text(char *to, char *s)
{
    while (*s) *to++ = *s++;
    return to;
}

static char *put_number(char *to, int n)
{
    if (n > 9) to = put_number(to, n / 10);
    *to++ = '0' + n % 10;
    return to;
}

/* C:\STORE\STDC\1.0.0\12345678.LIB, the last number is the checksum. So even two builds of one version stand side by side, and an update never
   takes the place of a library that programs were built with. The name must not lead to another folder. */
static int make_store_path(char *id, int checksum)
{
    char *to = put_text(path, "C:\\STORE\\");
    int i;
    for (i = 0; i < 9 && id[i]; i++) {
        if (!(id[i] >= 'A' && id[i] <= 'Z' || id[i] >= '0' && id[i] <= '9')) return E_FORMAT;
        *to++ = id[i];
    }
    if (i == 0) return E_FORMAT;
    *to++ = '\\';
    for (i = 9; i < 12; i++) {
        if (id[i] < 0) return E_FORMAT;
        to = put_number(to, id[i]);
        *to++ = i < 11 ? '.' : '\\';
    }
    if (checksum < 0) {
        *to++ = '-';
        checksum = -checksum;
    }
    to = put_number(to, checksum);
    *put_text(to, ".LIB") = 0;
    return 0;
}

/* Adds to the words at these places, which count from `zero`. All of them must lie from low to high, both counted the same way. */
static int add_all(int list, int count, int zero, int low, int high, int distance)
{
    for (int *place = (int *)list; count > 0; count--, place++) {
        if (*place < low || *place > high - 2) return E_FORMAT;
        *(int *)(zero + *place) += distance;
    }
    return 0;
}

static int sum(int value, char *from, int count)
{
    while (count--) value = value * 31 + *from++;
    return value;
}

/* What a library wants from others. `own` 0: in the shared part, once. Otherwise in the variables of a program, which begin there. */
static int join(struct library *l, int own, struct binding *bound)
{
    int at = l->records;
    for (int i = 0; i < l->uses; i++) {
        struct library_record *r = (struct library_record *)at;
        if (at > l->end - sizeof(struct library_record) || r->calls < 0 || r->addresses < 0 || r->own < 0
            || r->calls > l->end || r->addresses > l->end || r->own > l->end) return E_FORMAT;
        int calls = at + sizeof(struct library_record), addresses = calls + 2 * r->calls, variables = addresses + 2 * r->addresses;
        at = variables + 2 * r->own;
        if (at > l->end) return E_FORMAT;
        struct library *other = find(r);
        if (other == NULL) return E_LIBRARY;        /* a program names the libraries that its libraries need first */
        /* Each list goes through both parts in order: the places in the shared part come first. */
        int shared = 0;
        while (shared < r->addresses && ((int *)addresses)[shared] < l->shared) shared++;
        if (own == 0) {
            if (add_all(calls, r->calls, l->base, 0, l->shared, other->base - l->base) < 0
                || add_all(addresses, shared, l->base, 0, l->shared, other->base) < 0) return E_FORMAT;
            continue;
        }
        struct binding *theirs = bound;
        while (theirs->library != other) {
            if (theirs->library == NULL) return E_FORMAT;
            theirs++;
        }
        if (add_all(addresses + 2 * shared, r->addresses - shared, own - l->shared, l->shared, l->shared + l->values, other->base) < 0
            || add_all(variables, r->own, own - l->shared, l->shared, l->shared + l->values, theirs->variables) < 0) return E_FORMAT;
    }
    return 0;
}

static int size_is_wrong(int size) { return size < 0 || size > UPPER_SIZE / 8; }

static int read_library(struct file *f, struct library_record *want, struct library *l)
{
    if (read_all(f, (char *)&head, sizeof(head)) < 0) return E_FORMAT;
    if (head.magic[0] != 'T' || head.magic[1] != 'L' || head.format != 1) return E_FORMAT;
    for (int i = 0; i < 12; i++) {
        if (head.id[i] != want->id[i]) return E_LIBRARY;
    }
    if (head.checksum != want->checksum) return E_LIBRARY;  /* the same name and version, but not the one it was built with */
    if (size_is_wrong(head.shared) || size_is_wrong(head.values) || size_is_wrong(head.zeros) || size_is_wrong(head.relocations)
        || size_is_wrong(head.shared_addresses) || size_is_wrong(head.own_addresses) || size_is_wrong(head.uses) || size_is_wrong(head.body)) return E_FORMAT;
    int lists = head.shared + head.values;
    int records = lists + 2 * (head.relocations + head.shared_addresses + head.own_addresses);
    if (head.shared < 2 || records > head.body) return E_FORMAT;
    int base = mem_alloc(&user_heap, head.body, BEING_LOADED);
    if (base == 0) return E_NOMEM;
    int result = read_all(f, (char *)base, head.body);
    if (result == 0) {
        int checksum = head.checksum;
        head.checksum = 0;
        if (sum(sum(0, (char *)&head, sizeof(head)), (char *)base, head.body) != checksum) result = E_FORMAT;
        head.checksum = checksum;
    }
    if (result == 0) result = add_all(base + lists, head.relocations, base, 0, head.shared, base);
    for (int i = 0; i < 12; i++) l->id[i] = head.id[i];
    l->checksum = head.checksum;
    l->users = 1;                       /* whoever loads it, from the moment it can be seen: closing its file may sleep, and library_forget() come by */
    l->base = base;
    l->shared = head.shared;
    l->values = head.values;
    l->variables = head.values + head.zeros;
    l->shared_addresses = head.shared_addresses;
    l->own_addresses = head.own_addresses;
    l->lists = base + lists + 2 * head.relocations;
    l->uses = head.uses;
    l->records = base + records;
    l->end = base + head.body;
    if (result == 0) result = join(l, 0, NULL);
    if (result < 0) {
        l->base = 0;
        l->users = 0;
        mem_free(&user_heap, base, BEING_LOADED);
        return result;
    }
    kfill((void *)(base + head.body), 0, (mem_size(base) - head.body) / 2);     /* everybody may read the whole block, and somebody has used it before */
    mem_give(base, LIBRARY);
    flush_caches();
    announce_library(1, base, l->shared, path);
    return 0;
}

/* The library that a program asks for, from memory or from the store. It counts as used until library_leave(). */
static int get(struct library_record *want, struct library **result)
{
    struct library *l = find(want);
    if (l) l->users++;
    else {
        struct file *f;
        int error = make_store_path(want->id, want->checksum);
        if (error < 0) return error;
        for (l = libraries; l < &libraries[NLIBRARY] && l->base; l++) { }
        if (l == &libraries[NLIBRARY]) {
            if (!library_forget()) return E_NOMEM;
            for (l = libraries; l->base; l++) { }
        }
        error = file_open(path, O_READ, &f);
        if (error < 0) return error == E_NOTFOUND ? E_LIBRARY : error;
        error = read_library(f, want, l);
        file_close(f);
        if (error == E_FORMAT) error = E_LIBRARY;           /* a damaged file is none, and STORE can put a good one in its place */
        if (error < 0) return error;
    }
    *result = l;
    return 0;
}

/* One more library for a program that is being loaded. Its variables begin at `at`, and `room` trytes are left for them. bound[] has the libraries
   before this one and ends with a NULL. Returns how many trytes it took. */
int library_bind(struct library_record *want, int at, int room, struct binding *bound)
{
    struct library *l;
    struct binding *mine = bound;
    int result = get(want, &l);
    if (result < 0) return result;
    while (mine->library) mine++;
    mine->library = l;
    mine->word = (int *)l->base;
    mine->variables = at;
    if (want->variables != l->variables || l->variables > room) return E_FORMAT;
    kcopy((void *)at, (void *)(l->base + l->shared), l->values);
    int own_list = l->lists + 2 * l->shared_addresses;
    if (add_all(l->lists, l->shared_addresses, at, 0, l->values, l->base) < 0
        || add_all(own_list, l->own_addresses, at, 0, l->values, at) < 0) return E_FORMAT;
    result = join(l, at, bound);
    return result < 0 ? result : l->variables;
}

/* Does this page belong to a library of the program? A library of others may be gone before a long call ends, and somebody else has its memory. */
int library_used(struct proc *p, int page)
{
    for (struct binding *b = BINDINGS(p); b->library; b++) {
        if (page >= PAGE_OF(b->library->base) && page <= PAGE_OF(b->library->end - 1)) return 1;
    }
    return 0;
}

int library_address(struct library *l) { return l->base; }

/* A program has ended, or did not get as far as running. The base word must not lead a debugger to variables that are gone. */
void library_leave(struct binding *bound)
{
    for (; bound->library; bound++) {
        if (*bound->word == bound->variables) *bound->word = 0;
        bound->library->users--;
        bound->library = NULL;
    }
}
