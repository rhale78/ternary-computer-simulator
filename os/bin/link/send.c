/* send.c - LINK SEND: one file, in blocks, each of them answered. */
#include "link.h"

#define TRIES 10

/* In one piece, so that it goes out without a gap. */
static void send_block(int number, const char *data, int length)
{
    static char all[BLOCK + 5];
    int check = check_step(check_step(0, number), length);
    all[0] = SAY_BLOCK;
    all[1] = number;
    all[2] = length;
    for (int i = 0; i < length; i++) {
        all[3 + i] = data[i];
        check = check_step(check, data[i]);
    }
    all[3 + length] = check;               /* lowest nine trits first */
    all[4 + length] = check >> 9;
    line_send(all, length + 5);
}

/* The answer to block number; answers to older ones, which came twice, are skipped. */
static int answer(int number, int ticks)
{
    int about;
    int word;
    do {
        word = line_hear(&about, ticks);
    } while (word > 0 && word != SAY_STOP && about != number);
    return word;
}

/* Brings one block across. Returns SAY_OK, or why not. */
static int deliver(int number, const char *data, int length, int *repeats)
{
    int asked = number > 0;                /* the OK for the last block also asked for this one */
    int word = SILENT;
    for (int tries = 0; tries < TRIES; tries++) {
        if (asked) {
            send_block(number % NUMBERS, data, length);
            word = answer(number % NUMBERS, 300);
        } else {
            line_say(SAY_ASK, number % NUMBERS);
            word = answer(number % NUMBERS, 100);
        }
        if (word == SAY_OK || word == SAY_STOP || word == CANCELLED || word == SAY_ASK) {
            return word;
        }
        *repeats += asked;
        if (word == SAY_GO && !asked) {
            tries = -1;                    /* somebody is there: a full number of attempts for the block */
        }
        asked = word == SAY_GO || word == SAY_AGAIN;
    }
    return word;
}

static int explain(int word, int number, const char *name)
{
    printf("\n");
    if (word == CANCELLED) {
        line_say(SAY_STOP, 0);
        fprintf(stderr, "Stopped. %s was not sent.\n", name);
    } else if (word == SAY_STOP) {
        fprintf(stderr, "The other side has stopped.\n");
    } else if (word == SAY_ASK) {
        fprintf(stderr, "The other side is sending as well. One of you has to type LINK RECEIVE.\n");
    } else if (line_cable() != CONNECTED) {
        fprintf(stderr, "The connection is gone.\n");
    } else if (number == 0) {
        fprintf(stderr, "Nobody answers. Type LINK RECEIVE on the other computer, then try again.\n");
    } else {
        fprintf(stderr, "The other side does not answer any more.\n");
    }
    return 1;
}

/* Counts what there is to read. For a text on drive H the directory only knows the size it has in Windows. */
static int measure(FILE *f, char *data)
{
    int size = 0;
    int count;
    while ((count = fread(data, 1, BLOCK, f)) > 0) {
        size += count;
    }
    rewind(f);
    return size;
}

/* A word ends at 193 million, so long transfers are divided before they are multiplied. */
static int per_second(int trytes, int milliseconds)
{
    while (trytes > 100000) {
        trytes /= 3;
        milliseconds /= 3;
    }
    return trytes * 1000 / (milliseconds + 1);
}

int link_send(const char *path)
{
    static char data[BLOCK];
    struct dirent entry;
    char name[17];
    int length;
    int size;
    int sent = 0;
    int number = 0;
    int repeats = 0;
    int word;
    int start;
    FILE *f;
    if (path_isdir(path)) {
        fprintf(stderr, "%s is a directory. LINK SEND takes one file\n", path);
        return 1;
    }
    f = fopen(path, "r");
    if (f == NULL || dos_stat(path, &entry) < 0) {
        perror(path);
        return 1;
    }
    if (!line_ready("SEND") || !line_open(0)) {
        return 1;
    }
    entry_name(&entry, name);
    size = measure(f, data);
    printf("Waiting for LINK RECEIVE on the other computer. Esc stops.");
    fflush(stdout);
    length = snprintf(data, BLOCK, "%d %s", size, name);
    word = deliver(number, data, length, &repeats);
    printf("\r\e[K");
    start = dos_millis();
    while (word == SAY_OK) {
        if (number > 0) {
            sent += length;
        }
        printf("\r%s  %d of %d trytes", name, sent, size);
        fflush(stdout);
        if (number > 0 && length == 0) {
            break;                         /* the empty block that ends the file has arrived */
        }
        if (cancelled()) {
            word = CANCELLED;
            break;
        }
        length = fread(data, 1, BLOCK, f);
        if (ferror(f)) {
            printf("\n");
            perror(path);
            line_say(SAY_STOP, 0);
            return 1;
        }
        number++;
        word = deliver(number, data, length, &repeats);
    }
    if (word != SAY_OK) {
        return explain(word, number, name);
    }
    line_say(SAY_BYE, number % NUMBERS);
    printf("\nSent, %d trytes per second", per_second(sent, dos_millis() - start));
    if (repeats) {
        printf(", %d blocks repeated", repeats);
    }
    printf("\n");
    return 0;
}
