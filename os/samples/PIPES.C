/* PIPES.C - three processes that work hand in hand.

   The first one makes numbers, the second one keeps the primes, the third one (this one) prints them. A pipe
   connects each with the next. The first two do not know about pipes at all: they use printf and fgets as
   always. Writing to a full pipe waits, reading from an empty one waits too, so nobody has to
   take care of the pace.

   In COMMAND you would write the same as   PIPES MAKE 200 | PIPES PRIME */

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>

void make(int last)
{
    int i;
    for (i = 2; i <= last; i++) {
        printf("%d\n", i);
    }
}

void keep_primes(void)
{
    char line[20];
    int number;
    int divisor;

    while (fgets(line, sizeof line, stdin)) {
        number = atoi(line);
        for (divisor = 2; divisor * divisor <= number && number % divisor; divisor++) {
        }
        if (divisor * divisor > number) {
            printf("%d\n", number);
        }
    }
}

/* Starts this program again as another process with other handles for input and output. */
int start(char *self, char *job, char *option, int in, int out)
{
    char *args[4];
    int handles[3];

    args[0] = self;
    args[1] = job;
    args[2] = option;
    args[3] = NULL;
    handles[0] = in;
    handles[1] = out;
    handles[2] = -1;                    /* errors go where ours go */
    return spawn_with(self, args, SPAWN_BACKGROUND, handles);
}

int main(int argc, char **argv)
{
    int numbers[2];                     /* [0] is the end to read from, [1] the end to write to */
    int primes[2];
    char self[PATH_MAX];                /* where this program lies on the disk */
    char line[20];
    int count = 0;
    FILE *in;

    if (argc > 1 && stricmp(argv[1], "MAKE") == 0) {
        make(argc > 2 ? atoi(argv[2]) : 200);
        return 0;
    }
    if (argc > 1 && stricmp(argv[1], "PRIME") == 0) {
        keep_primes();
        return 0;
    }

    path_program(argv[0], self);
    dos_pipe(numbers);
    dos_pipe(primes);
    start(self, "MAKE", "400", -1, numbers[1]);
    start(self, "PRIME", NULL, numbers[0], primes[1]);

    /* A pipe ends when nobody holds its writing end any more. So we have to let go of ours. */
    dos_close(numbers[0]);
    dos_close(numbers[1]);
    dos_close(primes[1]);

    in = fdopen(primes[0], "r");
    while (fgets(line, sizeof line, in)) {
        printf("%6d", atoi(line));
        if (++count % 12 == 0) {
            printf("\n");
        }
    }
    fclose(in);
    printf("\n%d primes came through two pipes.\n", count);
    return 0;
}
