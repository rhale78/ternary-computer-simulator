/* BENCH - how fast is this machine?   BENCH [CPU] [MEMORY] [DISK] [SCREEN] */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <conio.h>
#include <tools.h>

/* jobs.asm */
extern int bench_data[243];
void job_none(void);
void job_sum(void);
void job_load(void);
void job_use(void);
void job_store(void);
void job_multiply(void);
void job_divide(void);
void job_steady(void);
void job_chance(void);
void job_call(void);
int  job_walk(const int *from, int words);
void job_copy(int *to, const int *from, int words);

static int counted;                        /* the last value of the cycle counter */
static int features;                       /* goes into CFG, or came out of it */

static void read_cycles(void)   { asm("MFS A, CYC\n ST [counted], A"); }
static void read_features(void) { asm("MFS A, CFG\n ST [features], A"); }
static void use_features(void)  { asm("LD A, [features]\n MTS CFG, A"); }

/* --- the processor --- */

struct job { char *name; void (*run)(void); int count; };      /* instructions, without those of the loop */

#define CHANCE 7                           /* its count depends on the data */
static struct job jobs[] = {
    { "sum, needs the last one",  job_sum,      27 * 27 },
    { "load a word",              job_load,     27 * 9 },
    { "load and use it at once",  job_use,      27 * 10 },
    { "store a word",             job_store,    27 * 9 },
    { "multiply",                 job_multiply, 27 * 9 },
    { "divide",                   job_divide,   27 * 9 },
    { "branch, always the same",  job_steady,   243 },
    { "branch, by chance",        job_chance,   0 },
    { "call and return",          job_call,     27 * 18 },
};

/* Cycles of one run. Nobody may interrupt it, and it runs once before, so that the caches and the predictor know it.
   The features are only different while the interrupts are off: whatever happens, no other program sees that. */
static int measure(void (*run)(void), int with)
{
    int before;
    int start;
    int spent;
    asm("DI");
    read_features();
    before = features;
    features = with;
    use_features();
    run();
    read_cycles();
    start = counted;
    run();
    read_cycles();
    spent = counted - start;
    features = before;
    use_features();
    asm("EI");
    return spent;
}

static int without(int all, int feature)   /* a trit of CFG becomes 0 */
{
    return all - __trit(all, feature) * (feature == 0 ? 1 : feature == 3 ? 27 : 81);
}

static void processor(void)
{
    static char *names[5] = { "pipeline", "forwarding", "prediction", "instruction cache", "data cache" };
    int sets[4];
    for (int i = 0; i < 243; i++) {
        bench_data[i] = dos_random() % 3 - 1;
        jobs[CHANCE].count += 4 + (bench_data[i] != 0);
    }
    read_features();
    sets[0] = features;
    sets[1] = without(without(features, 3), 4);
    sets[2] = without(features, 0);
    sets[3] = without(sets[1], 0);
    printf("Switched off: ");
    for (int i = 0, any = 0; i < 5 || !any; i++) {
        if (i == 5) {
            printf("nothing");
            break;
        }
        if (__trit(sets[0], i) != 1) {
            printf(any++ ? ", %s" : "%s", names[i]);
        }
    }
    printf("\n%-26s%12s%12s%12s%12s\n", "Cycles per instruction", "as it is", "no caches", "no pipeline", "neither");
    for (int i = 0; i < sizeof(jobs) / sizeof(jobs[0]); i++) {
        int count = jobs[i].count;
        printf("  %-24s", jobs[i].name);
        for (int s = 0; s < 4; s++) {
            int is_loop = jobs[i].run == job_steady || jobs[i].run == job_chance;
            int cycles = measure(jobs[i].run, sets[s]) - (is_loop ? 0 : measure(job_none, sets[s]));
            int hundredths = (cycles * 100 + count / 2) / count;
            printf("%9d.%02d", hundredths / 100, hundredths % 100);
        }
        printf("\n");
    }
}

/* --- memory --- */

#define LARGE 19683                        /* trytes, 27 times as much as the data cache holds */

static int speed;                          /* cycles in a millisecond */

static void measure_speed(void)
{
    int start = dos_millis();
    int from;
    int now;
    while ((now = dos_millis()) == start) {
    }
    read_cycles();
    from = counted;
    start = now;
    while ((now = dos_millis()) - start < 100) {
    }
    read_cycles();
    speed = (counted - from) / (now - start);
}

/* A number with commas: 1,234,567 */
static char *commas(int value, char *to)
{
    char digits[18];
    char *p = to;
    int length = sprintf(digits, "%d", value);
    for (int i = 0; i < length; i++) {
        if (i && (length - i) % 3 == 0) {
            *p++ = ',';
        }
        *p++ = digits[i];
    }
    *p = 0;
    return to;
}

static void show(const char *name, int cycles, int trytes)
{
    char text[27];
    int hundredths = cycles / (trytes / 27) * 100 / 27;
    printf("  %-33s%5d.%02d cycles a tryte%12s trytes/s\n", name, hundredths / 100, hundredths % 100,
           commas(speed * 1000 / (hundredths ? hundredths : 1) * 100, text));
}

enum { NEAR, FAR, LOOP, MOVER, FILL };

static int memory_job(int what, int *a, int *b)
{
    read_cycles();
    int start = counted;
    switch (what) {
    case NEAR:
        for (int i = 0; i < 81; i++) {
            job_walk(a, 243 / 2);
        }
        break;
    case FAR:   job_walk(a, LARGE / 2); break;
    case LOOP:  job_copy(b, a, LARGE / 2); break;
    case MOVER: memcpy(b, a, LARGE); break;
    default:    memset(b, 0, LARGE);
    }
    read_cycles();
    return counted - start;
}

static int memory(void)
{
    static char *names[] = { "read 243 trytes again and again", "read 19,683 trytes", "copy them with a loop",
                             "copy them with the block mover", "fill them with the block mover" };
    int *a = malloc(LARGE);
    int *b = malloc(LARGE);
    if (a == NULL || b == NULL) {
        fprintf(stderr, "BENCH: not enough memory\n");
        free(a);
        free(b);
        return 0;
    }
    memset(a, 0, LARGE);
    printf("Memory\n");
    for (int i = NEAR; i <= FILL; i++) {
        int best = 0;
        for (int k = 0; k < 5; k++) {      /* the quickest run is the one that nobody disturbed */
            int now = memory_job(i, a, b);
            best = k == 0 || now < best ? now : best;
        }
        show(names[i], best, LARGE);
    }
    free(a);
    free(b);
    return 1;
}

/* --- the disk --- */

#define PIECE 6561

static void show_disk(const char *name, int trytes, int milliseconds)
{
    char text[27];
    char size[27];
    printf("  %-23s%9s trytes in %4d ms%12s trytes/s\n", name, commas(trytes, size), milliseconds,
           commas(milliseconds ? trytes / milliseconds * 1000 : 0, text));
}

/* Reads every program in C:\BIN. That is more than the disk cache of the kernel holds. Returns trytes, or an error. */
static int read_programs(char *buffer)
{
    struct dirent entry;
    int total = 0;
    for (int i = 0; dos_readdir("C:\\BIN", i, &entry) > 0; i++) {
        char path[PATH_MAX];
        int handle;
        int count;
        path_join(path, "C:\\BIN", entry.name);
        handle = dos_open(path, O_READ);
        if (handle < 0) {
            continue;
        }
        while ((count = dos_read(handle, buffer, PIECE)) > 0) {
            total += count;
        }
        dos_close(handle);
        if (count < 0) {
            return count;
        }
    }
    return total;
}

static int disk(void)
{
    char path[PATH_MAX];
    char *buffer = calloc(PIECE, 1);
    int handle;
    int result = 0;
    int start;
    int total;
    if (buffer == NULL) {
        fprintf(stderr, "BENCH: not enough memory\n");
        return 0;
    }
    printf("Disk\n");
    result = tool_sparename("C:\\BENCH.TMP", path);
    start = dos_millis();
    handle = result < 0 ? result : dos_open(path, O_CREATE);
    result = handle;
    if (handle >= 0) {
        dos_temporary(path);               /* gone when BENCH is, also with Ctrl+C */
        for (int i = 0; i < 9 && result >= 0; i++) {
            result = dos_write(handle, buffer, PIECE);
            result = result >= 0 && result < PIECE ? E_DISKFULL : result;
        }
        total = dos_close(handle);
        result = result < 0 ? result : total;
        dos_sync();
    }
    if (result < 0) {
        tool_error("The test file on C:", result);
    } else {
        show_disk("write a file", 9 * PIECE, dos_millis() - start);
        start = dos_millis();
        total = read_programs(buffer);
        if (total < 0) {
            tool_error("C:\\BIN", result = total);
        } else {
            show_disk("read all of C:\\BIN", total, dos_millis() - start);
        }
    }
    dos_delete(path);
    free(buffer);
    return result >= 0;
}

/* --- the screen --- */

static int pages;
static int lines;

/* This one comes first, because it writes all over the screen. */
static void screen(void)
{
    int start;
    pages = lines = 0;
    con_open();
    start = dos_millis();
    while (dos_millis() - start < 300) {
        con_fill(0, 0, con.cols, con.rows, "T01"[pages++ % 3], ATTR(GREY, BLACK));
    }
    con_close();
    start = dos_millis();
    while (dos_millis() - start < 300) {
        printf("BENCH writes line %5d. It has sixty characters, and so on ...\n", lines++);
        fflush(stdout);
    }
    dos_clear();
}

static void show_screen(void)
{
    printf("Screen\n  %-33s%5d a second\n  %-33s%5d a second\n", "fill the whole page", pages * 10 / 3, "print a line and scroll",
           lines * 10 / 3);
}

/* --- */

enum { CPU, MEMORY, DISK, SCREEN, PARTS };

int main(int argc, char **argv)
{
    static char *names[PARTS] = { "CPU", "MEMORY", "DISK", "SCREEN" };
    int wanted[PARTS];
    int good = 1;
    asm(".equ __trusted, 1");              /* CFG, DI and EI are not for ordinary programs */
    if (help_wanted(argc, argv, "BENCH")) {
        return 0;
    }
    for (int i = 0; i < PARTS; i++) {
        wanted[i] = argc < 2;
    }
    for (int i = 1; i < argc; i++) {
        int k = 0;
        while (k < PARTS && stricmp(argv[i], names[k]) != 0) {
            k++;
        }
        if (k == PARTS) {
            fprintf(stderr, "BENCH does not know %s. Try HELP BENCH\n", argv[i]);
            return 2;
        }
        wanted[k] = 1;
    }
    if (wanted[SCREEN] && !isatty(1)) {
        fprintf(stderr, "The output is no screen: that part is left out\n");
        wanted[SCREEN] = 0;
    }
    if (wanted[SCREEN]) {
        screen();
    }
    measure_speed();
    printf("TERN-1 with %d.%02d MHz\n", speed / 1000, speed % 1000 / 10);
    if (wanted[CPU]) {
        processor();
    }
    if (wanted[MEMORY]) {
        good = memory() && good;
    }
    if (wanted[DISK]) {
        good = disk() && good;
    }
    if (wanted[SCREEN]) {
        show_screen();
    }
    return !good;
}
