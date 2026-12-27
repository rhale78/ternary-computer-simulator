# Tern C 3: files, programs, pipes and threads

**Level:** College (first year of programming), with the first two sections readable from age 13.
**You need:** [Tern C 1](c-1-first-programs.md) and [2](c-2-ternary-c.md). The shell commands of [Part 2, chapter 4](../2-using/04-the-prompt.md).

A real program talks to its surroundings: it reads files, starts other programs, and sometimes does several things at once. On TernDOS all of this goes through **system calls** ([reference](../../os/system-calls.md)), but you rarely call them yourself. The C library (`stdio.h`, `stdlib.h`, `dos.h`, `thread.h`) wraps them. Everything below was compiled and run on the real system.

## 1. Arguments, files and exit codes

```c
/* FILES1.C - arguments, a file read line by line, a file written */
#include <stdio.h>
#include <string.h>

int main(int argc, char **argv)
{
    FILE *in;
    FILE *out;
    char line[100];
    int lines = 0;
    int longest = 0;

    if (argc < 2) {
        fprintf(stderr, "usage: FILES1 file\n");
        return 1;
    }
    in = fopen(argv[1], "r");
    if (in == NULL) {
        fprintf(stderr, "cannot open %s\n", argv[1]);
        return 2;
    }
    while (fgets(line, sizeof(line), in) != NULL) {
        lines++;
        if ((int)strlen(line) > longest) {
            longest = strlen(line);
        }
    }
    fclose(in);
    printf("%s: %d lines, the longest has %d characters\n", argv[1], lines, longest);
    out = fopen("REPORT.TXT", "w");
    fprintf(out, "%d lines\n", lines);
    fclose(out);
    return 0;
}
```

`T3.TXT` is a file of three lines (`one`, `two lines here`, `three`). The session:

```text
H:\>FILES1 T3.TXT
T3.TXT: 3 lines, the longest has 15 characters
H:\>TYPE REPORT.TXT
3 lines
H:\>FILES1 NOPE.TXT
cannot open NOPE.TXT
H:\>ECHO %ERRORLEVEL%
2
H:\>FILES1
usage: FILES1 file
```

What to see:

- `argc` is the number of words on the command line (the program's name counts as one), `argv` the words. `FILES1 T3.TXT` has `argc` of 2.
- `fgets` reads one line, **with** its newline. That is why the longest line, `two lines here`, counts 15, not 14.
- `fprintf(stderr, ...)` writes to the *error* channel. The shell can redirect the normal output into a file and still show the errors ([chapter 5](../2-using/05-batch-and-redirection.md)).
- The number a program returns from `main` is the **exit code**. Batch files read it as `%ERRORLEVEL%`. Zero means success; here 1 means a missing argument and 2 a file that cannot be opened.

## 2. Starting another program

```c
/* CHILD.C - says hello and ends with the exit code 7 */
#include <stdio.h>

int main(int argc, char **argv)
{
    int i;

    printf("child started with %d argument(s):", argc - 1);
    for (i = 1; i < argc; i++) {
        printf(" [%s]", argv[i]);
    }
    printf("\n");
    return 7;
}
```

```c
/* PARENT.C - starts CHILD and waits for it */
#include <stdio.h>
#include <stdlib.h>
#include <dos.h>

int main(void)
{
    int code;

    code = spawnl(P_WAIT, "H:\\CHILD.EXE", "CHILD", "one", "two words", NULL);
    printf("CHILD ended with exit code %d\n", code);
    printf("PATH starts with: %.12s\n", getenv("PATH"));
    return 0;
}
```

```text
H:\>PARENT
child started with 2 argument(s): [one] [two words]
CHILD ended with exit code 7
PATH starts with: C:\BIN;C:\SA
```

`spawnl` starts a program. `P_WAIT` means "wait until it ends and give me its exit code". With `P_NOWAIT` the call returns at once with the **process number**, and the two programs run side by side. The path has to be complete, including the drive and `.EXE`. Arguments come one by one, the program's own name first, and `NULL` ends the list. `"two words"` stays one argument because it is one string.

The child gets a copy of the parent's environment variables (`getenv("PATH")` works in both). You can watch both programs in the list that `PS` prints ([Part 2](../2-using/programs/system-tools.md#ps-and-kill)).

## 3. Pipes: programs in a chain

A **pipe** is a channel with a writing end and a reading end. What one program writes, the next reads. The sample `PIPES.C` starts two copies of itself: one makes numbers, one keeps the primes, and the parent prints them. The workers are plain programs that use `printf` and `fgets` and know nothing about pipes; the parent hooks the pipes to their input and output with `spawn_with`.

```text
C:\>PIPES
     2     3     5     7    11    13    17    19    23    29    31    37
    41    43    47    53    59    61    67    71    73    79    83    89
    97   101   103   107   109   113   127   131   137   139   149   151
   157   163   167   173   179   181   191   193   197   199   211   223
   227   229   233   239   241   251   257   263   269   271   277   281
   283   293   307   311   313   317   331   337   347   349   353   359
   367   373   379   383   389   397
78 primes came through two pipes.
```

78 is correct: there are 78 primes below 400. A pipe ends when nobody holds its writing end any more, so the parent has to let go of its own copies (`dos_close`) before reading to the end; the sample explains this in its comments. The source is in `C:\SAMPLES\PIPES.C` and in [the samples tour](samples.md).

At the prompt the same idea is written with the bar: `DIR | SORT`. See [Part 2, chapter 5](../2-using/05-batch-and-redirection.md).

## 4. Threads

A **thread** is a second line of work inside one program. All threads of a program **share its memory**. TernDOS has one processor, so the threads take turns; together they are not faster than one thread. They make it easier to do several things at once (wait for a key while counting).

Sharing is also the danger. Here two threads each add 1 to the same counter 300,000 times, once with nothing to protect it and once with a **mutex**, a lock that only one thread can hold at a time:

```c
/* THREAD1.C - two threads add to one counter, with and without a lock */
#include <stdio.h>
#include <thread.h>

#define ROUNDS 300000
volatile int plain;
volatile int locked;
mutex_t guard;

int work(void *arg)
{
    int i;

    for (i = 0; i < ROUNDS; i++) {
        plain = plain + 1;
        mutex_lock(&guard);
        locked = locked + 1;
        mutex_unlock(&guard);
    }
    return 0;
}

int main(void)
{
    int a = thread_start(work, NULL);
    int b = thread_start(work, NULL);

    thread_join(a);
    thread_join(b);
    printf("expected %d, without lock %d, with lock %d\n", 2 * ROUNDS, plain, locked);
    return 0;
}
```

```text
H:\>THREAD1
expected 600000, without lock 587998, with lock 600000
```

About 12,000 additions were lost without the lock. Why? `plain = plain + 1` is three steps for the processor: load, add, store. A timer interrupt can come between two steps. Thread A has loaded 100 and is interrupted; thread B adds up to 100,000 more; A is given the processor back, adds 1 to its old 100, and stores 101, wiping out all of B's work. With the mutex only one thread at a time can be between load and store.

The number of lost additions is **different on every run**. It depends on where the clock's interrupts happen to fall. Runs of this program on the machine lost from none to 18,000. An earlier run of the same program with 20,000 rounds (40,000 additions in all) lost none by luck: the work was too short to be interrupted at the wrong moment. The bug exists in both runs, but only one shows it. That is what makes this sort of bug hard.

The sample `C:\SAMPLES\RACE.C` runs the same race with a nicer display. A run of it:

```text
C:\>RACE
Two threads add 1 to the same counter.

without a mutex 1000000 additions, counter  889027, 3258 ms: 110973 lost
with a mutex     100000 additions, counter  100000, 5097 ms: correct
```

Look at the times. The locked version did a tenth of the additions in more than one and a half times the time: each lock and unlock takes time of its own, and the exact reason is in [Part 5](../5-inside/README.md). Safe is slower.

The functions of `thread.h` ([reference](../../os/c-library.md)): `thread_start`, `thread_join`, `mutex_lock`, `mutex_unlock`, `mutex_open` (a mutex with a name that **other programs** can open too), semaphores (`sem_*`) and condition variables (`cond_*`). The sample `C:\SAMPLES\PHILO.C` is the dining philosophers, and `LOCKS.C` shows deadlock and how to see it.

## 5. What can stop a program

| What happened | What you see |
|---|---|
| Program touches memory that is not its own | `X was stopped: memory that is not its own at offset N`; exit code -1 |
| Program uses an instruction for the system (`IN`, `OUT`, `EI`...) without being trusted | `X was stopped: forbidden instruction at offset N`, and the hint to add `asm(".equ __trusted, 1");` |
| You press Ctrl+C | the program is stopped |

## Exercises

1. In `FILES1.C`, what does the program print when the file is empty?
2. `PARENT` starts `CHILD` with `P_NOWAIT` instead of `P_WAIT`. What does `spawnl` return then, and what is lost?
3. Why was the first run of `THREAD1` (20,000 rounds) correct, and the second (300,000) not?
4. `RACE` does 1,000,000 unprotected additions in 3,258 ms. How many additions is that per second?
5. In `PIPES.C` the parent calls `dos_close` on `numbers[1]` and `primes[1]` before it reads. What would happen if it did not?

**Answers**

1. `NAME: 0 lines, the longest has 0 characters`, because the `while` loop never runs. The file `REPORT.TXT` still says `0 lines`.
2. The process number of the child, not its exit code. The parent no longer sees the code 7 unless it waits with `dos_wait` later.
3. The run was too short for the clock interrupt to hit between load and store of the shared counter. The length of the run makes no difference to the bug, only to the chance of seeing it.
4. 1,000,000 additions in 3.258 seconds is about 307,000 additions per second.
5. The reading end would never see the end of the data. A pipe ends only when nobody holds the writing end, and the parent itself would still hold it. The program would wait for ever at the last `fgets`.

Next: [Tern C 4: hardware](c-4-hardware.md).
