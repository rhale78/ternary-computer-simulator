/* memory.c - all of RAM, the upper RAM, the ROM and the video memory. */
#include "diag.h"

#define ROM        -1594323                /* the middle, and how far it reaches */
#define ROM_REACH  9841
#define VRAM       1594323
#define VRAM_REACH 88573
#define UPPER_CENTRE 4782969
#define UPPER_REACH  2391484
#define DATA_CACHE 81                      /* its trit in CFG */
#define EMPTY      6561                    /* written to CFG: both caches forget everything */

#define BATCH      243                     /* words with interrupts off: about two milliseconds */

typedef int (*sweeper)(int address, int words, int features);

/* The loop must not change the code it is made of, also not what the processor fetches ahead of it. */
#define CODE_FROM ((int)sweep_first - 60)
#define CODE_TO   ((int)sweep_end + 60)

static int swept(sweeper how, int address, int words)
{
    int features = read_features();
    int bad;
    alone();                               /* a disk transfer would write into words that are changed just now */
    bad = how(address, words, features - (features @ DATA_CACHE) + EMPTY);
    write_features(features + EMPTY);
    interrupts_on();
    if (bad) {
        fail("%d wrong word%s, the first at address %d", bad, bad == 1 ? "" : "s", sweep_bad);
    }
    return bad;
}

/* Every trit of the trytes from `first` to `last`, without the code of the loop itself. */
static int sweep_all(int first, int last)
{
    int bad = 0;
    int at = first;
    while (at <= last) {
        int words = (last - at + 1) / 2;
        if (words == 0) {
            at--;                          /* one tryte is left: together with the one before */
            words = 1;
        }
        if (words > BATCH) {
            words = BATCH;
        }
        if (at < CODE_TO && at + 2 * words > CODE_FROM) {
            if (at >= CODE_FROM) {
                at = CODE_TO;
                continue;
            }
            words = (CODE_FROM - at + 1) / 2;
        }
        bad += swept(sweep, at, words) > 0;
        at += 2 * words;
        progress(at - first, last - first + 1);
    }
    return bad;
}

void test_ram(void)
{
    /* What was left out is tested by a copy of the loop somewhere else. All its jumps are relative, so it runs there. */
    int size = CODE_TO - CODE_FROM + 240;
    char *copy = malloc(size);
    int from = (int)sweep;
    sweep_all(-RAM_END, RAM_END);
    if (copy == NULL) {
        fail("There is no memory for a copy of the test");
        return;
    }
    for (int i = 0; i < size; i++) {
        copy[i] = ((char *)from)[i];
    }
    swept((sweeper)copy, CODE_FROM - 1, (CODE_TO - CODE_FROM) / 2 + 2);
    free(copy);
    note("%d trytes", 2 * RAM_END + 1);
}

/* Most of the free RAM. What does not fit there would come from the upper RAM. */
static char *much_ram(int *words)
{
    struct meminfo m;
    dos_meminfo(&m);
    for (int size = m.free - m.upper_free - 50000; size > 10000; size -= size / 9) {    /* some is left for programs that start meanwhile */
        char *block = dos_alloc(size);
        if ((int)block > 0 && (int)block < RAM_END) {
            *words = quick && size > 20000 ? 10000 : size / 2;
            return block;
        }
        if ((int)block > 0) {
            dos_free(block);
        }
    }
    return NULL;
}

/* Every word gets its own address, then the opposite of it, then 0. So two addresses that lead to the same place are
   found, and a cell that forgets as well: a long time passes between writing and reading. */
void test_addresses(void)
{
    static const int masks[] = { MAX_WORD, -MAX_WORD, 0 };
    int words;
    char *block = much_ram(&words);
    if (block == NULL) {
        skip("too little memory is free");
        return;
    }
    for (int pass = 0; pass < 3; pass++) {
        for (int check = 0; check <= 1; check++) {
            for (int i = 0; i < words; i += 5000) {
                int count = words - i < 5000 ? words - i : 5000;
                int *at = (int *)block + i;
                if (!check) {
                    sweep_mark(at, count, masks[pass]);
                } else {
                    int bad = sweep_check(at, count, masks[pass]);
                    if (bad) {
                        fail("%d words were changed, the first at address %d", bad, sweep_bad);
                    }
                }
                progress((2 * pass + check) * (words / 100) + i / 100, 6 * (words / 100));
            }
            write_features(read_features() + EMPTY);
        }
    }
    dos_free(block);
    note("%d free trytes, three patterns", 2 * words);
}

/* The address lines: a tryte in the middle, and those that differ from it in one trit of the address, 27 or 29 different
   ones. All are written, and none may change another. Interrupts are off, so what lay there is back before anybody sees it. */
static void try_lines(int middle, int lines)
{
    char kept[29];
    int count = 2 * lines + 1;
    alone();
    for (int pass = 0; pass < 3; pass++) {
        int distance = 1;
        for (int i = 0; i < count; i++) {
            char *at = (char *)(i == 0 ? middle : i % 2 ? middle + distance : middle - distance);
            if (pass == 0) {
                kept[i] = *at;
            } else if (pass == 1) {
                int bad = *at != kept[i];  /* one that was written already under another address */
                *at = 1000 + i;
                if (bad) {
                    fail("Two addresses lead to the same place, one is %d", (int)at);
                }
            } else {
                if (*at != 1000 + i) {
                    fail("At address %d is %d, not %d", (int)at, *at, 1000 + i);
                }
                *at = kept[i];
            }
            if (i && i % 2 == 0) {
                distance *= 3;
            }
        }
    }
    interrupts_on();
}

/* None of the 27 places may be this code, its stack or a variable in use. The program has them all within one block. */
static int is_harmless(int middle)
{
    int distance = 1;
    int here = (int)&here;
    for (int line = 0; line < 13; line++) {
        for (int side = -1; side <= 1; side++) {
            int at = middle + side * distance;
            if (at > (int)try_lines - 200 && at < (int)is_harmless || abs(at - here) < 400
                || at > (int)sweep_first - 500 && at < (int)sweep_end + 1000
                || at > (int)interrupts_off - 9 && at < (int)interrupts_on + 9 || at > (int)alone - 9 && at < (int)takes) {
                return 0;
            }
        }
        distance *= 3;
    }
    return 1;
}

/* March C: every word is written, and the next walk over all of them wants to find that and leaves the opposite. Two of
   the walks go backwards. So a cell that is stuck, forgets, or changes with a neighbour is found from either side. */
void test_march(void)
{
    static const int before[] = { 0, MAX_WORD, -MAX_WORD, MAX_WORD, -MAX_WORD, 145282683 };
    static const int after[] = { MAX_WORD, -MAX_WORD, MAX_WORD, -MAX_WORD, 145282683, 0 };
    int words;
    int middle = 0;
    int features;
    char *block = much_ram(&words);
    if (block == NULL) {
        skip("too little memory is free");
        return;
    }
    memset(block, 0, 2 * words);
    for (int walk = 0; walk < 6; walk++) {
        int down = walk == 3 || walk == 4;
        for (int i = 0; i < words; i += BATCH) {
            int count = words - i < BATCH ? words - i : BATCH;
            int *at = (int *)block + (down ? words - 1 - i : i);
            int bad;
            interrupts_off();
            features = read_features();
            write_features(features - (features @ DATA_CACHE) + EMPTY);        /* the memory shall answer, not the cache */
            bad = sweep_march(at, count, before[walk], after[walk], down ? -2 : 2);
            write_features(features + EMPTY);
            interrupts_on();
            if (bad) {
                fail("Walk %d: %d wrong words, the first at address %d", walk + 1, bad, sweep_bad);
            }
            progress(walk * (words / 100) + i / 100, 6 * (words / 100));
        }
    }
    dos_free(block);
    while (!is_harmless(middle)) {
        middle += 7;
    }
    try_lines(middle, 13);
    note("%d free trytes, 13 address lines", 2 * words);
}

/* Every trit, and then the address lines. */
void test_upper(void)
{
    struct meminfo m;
    dos_meminfo(&m);
    if (m.upper == 0) {
        skip("this computer has none");
        return;
    }
    if (!quick) {
        sweep_all(UPPER_CENTRE - UPPER_REACH, UPPER_CENTRE + UPPER_REACH);
    }
    try_lines(UPPER_CENTRE, 14);
    note(quick ? "14 address lines" : "%d trytes, 14 address lines", m.upper);
}

/* The processor and the block mover must read the same, twice, and nothing can be written. */
void test_rom(void)
{
    char *rom = (char *)(ROM - ROM_REACH);
    int size = 2 * ROM_REACH + 1;
    char *copy = malloc(size);
    int sum = 0;
    int used = 0;
    int bad;
    if (copy == NULL) {
        skip("too little memory is free");
        return;
    }
    for (int i = 0; i < size; i++) {
        copy[i] = rom[i];
        sum = sum * 3 + rom[i] ^ sum >> 13;
        used += rom[i] != 0;
    }
    bad = same_block((int)rom, (int)copy, size);
    if (bad >= 0) {
        fail("Processor and block mover do not read the same near %d", bad);
    }
    if (used < 100) {
        fail("The ROM is empty");
    }
    alone();
    for (int i = 0; i < size; i += 1000) {
        rom[i] = copy[i] + 1;
        if (rom[i] != copy[i]) {
            fail("A tryte of the ROM was changed at address %d", (int)&rom[i]);
        }
    }
    interrupts_on();
    free(copy);
    note("%d trytes, %d used, sum %d", size, used, sum);
}

void test_vram(void)
{
    sweep_all(VRAM - VRAM_REACH, VRAM + VRAM_REACH);
    note("%d trytes", 2 * VRAM_REACH + 1);
}
