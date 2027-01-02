/* SPEED.C - what makes a processor fast?

   Five small jobs run six times. Each time one more feature of the processor is switched on. The table shows
   how many clock cycles one round of a job takes, measured with the cycle counter of the T18.

   The features are the ones in the Hardware panel. A program can switch them too, through register CFG. */

#include <stdio.h>
#include <dos.h>

#define ROUNDS 243                      /* the numbers fit the data cache, even the small one of 729 trytes */
#define SETS   6

int cycles;                             /* the last value of the cycle counter */
int features;                           /* what goes into CFG, or came out of it */
int data[ROUNDS];
int sink;                               /* results go here, so that the compiler keeps the work */

void read_cycles(void)   { asm("MFS A, CYC\n ST [cycles], A"); }
void read_features(void) { asm("MFS A, CFG\n ST [features], A"); }
void use_features(void)  { asm("LD A, [features]\n MTS CFG, A"); }

void empty_loop(void)
{
    int i;
    for (i = ROUNDS; i > 0; i--) {
    }
}

/* Every step needs the result of the step before. Forwarding hands it over without waiting. */
void chain(void)
{
    int i;
    int x = 1;
    for (i = ROUNDS; i > 0; i--) {
        x = x + 5;
        x = x ^ 40;
        x = x - 7;
        x = x + 11;
    }
    sink = x;
}

/* Reads memory all the time. This is what the data cache is for. */
void add_up(void)
{
    int *p = data;
    int sum = 0;
    int i;
    for (i = ROUNDS; i > 0; i--) {
        sum += *p++;
    }
    sink = sum;
}

/* An if that always goes the same way is easy to predict ... */
void steady_if(void)
{
    int i;
    int count = 0;
    for (i = 0; i < ROUNDS; i++) {
        if (i >= 0) {
            count++;
        }
    }
    sink = count;
}

/* ... and one that depends on chance is not. */
void random_if(void)
{
    int i;
    int count = 0;
    for (i = 0; i < ROUNDS; i++) {
        if (data[i] > 0) {
            count++;
        }
    }
    sink = count;
}

void (*jobs[5])(void) = { empty_loop, chain, add_up, steady_if, random_if };

char *names[5] = {
    "an empty loop", "a chain of sums", "adding up memory", "an if, always true", "an if, by chance"
};

/* CFG has one trit per feature: pipeline 1, forwarding 3, prediction 9, instruction cache 27, data cache 81.
   The caches come first, because without them every instruction waits for memory and nothing else matters. */
char *headings[SETS] = { "nothing", "I-cache", "D-cache", "pipeline", "forward", "predict" };
int   sets[SETS]     = { 0, 27, 27 + 81, 27 + 81 + 1, 27 + 81 + 1 + 3, 27 + 81 + 1 + 3 + 9 };

int main(void)
{
    int before;
    int start;
    int job;
    int set;
    int spent;
    asm(".equ __trusted, 1");           /* only a trusted program may write CFG */

    read_features();
    before = features;
    for (set = 0; set < ROUNDS; set++) {
        data[set] = dos_random() % 100;
    }

    printf("Clock cycles for one round. Each column switches one more feature on.\n\n%-20s", "");
    for (set = 0; set < SETS; set++) {
        printf("%9s", headings[set]);
    }
    printf("\n");
    for (job = 0; job < 5; job++) {
        printf("%-20s", names[job]);
        for (set = 0; set < SETS; set++) {
            features = sets[set];
            asm("DI");                  /* nobody may interrupt the measurement */
            use_features();
            jobs[job]();                /* once to warm up the caches and the predictor */
            read_cycles();
            start = cycles;
            jobs[job]();
            read_cycles();
            spent = cycles - start;
            features = before;
            use_features();
            asm("EI");
            printf("%7d.%d", spent / ROUNDS, spent % ROUNDS * 10 / ROUNDS);
        }
        printf("\n");
    }
    printf("\nLook at Performance in the web page to see where the cycles go.\n");
    return 0;
}
